-- VoxPad for WoW Forever. Only the user's own key presses can cast a spell.
-- No chat commands, macros or executable snippets are read from the export.
local _, vp = ...
local de = GetLocale() == "deDE"
local function L(a,b) if de then return a else return b end end
local function say(s) DEFAULT_CHAT_FRAME:AddMessage("|cff65e5bdVoxPad|r  "..s) end
local owner = CreateFrame("Frame")
local profiles, pool, myClass = {}, {}, nil
local db, active, selected, shown, panel, deferred
local function readable(v)
    return not issecretvalue or not issecretvalue(v)
end
local modes = {
    any=L("Alle","Any"), caster=L("Normal","Caster"), balance=L("Normal / Mondkin","Caster / Moonkin"),
    cat=L("Katze","Cat"), bear=L("Bär","Bear"), moon=L("Mondkin","Moonkin"),
    water=L("Wasser","Aquatic"), travel=L("Reise","Travel")
}
local keys = {SPACE=true, BACKSPACE=true, PAGEUP=true, PAGEDOWN=true, HOME=true, END=true,
              LEFT=true, RIGHT=true, UP=true, DOWN=true}
local function validKey(key)
    local k = key:gsub("^ALT%-",""):gsub("^CTRL%-",""):gsub("^SHIFT%-","")
    return keys[k] or k:match("^[A-Z0-9]$") or k:match("^NUMPAD%d$") or
        (k:match("^F%d%d?$") and tonumber(k:sub(2))>=1 and tonumber(k:sub(2))<=12 and k~="F8")
end

local classes={MAGE=true,DRUID=true,WARRIOR=true,PALADIN=true,HUNTER=true,ROGUE=true,
               PRIEST=true,SHAMAN=true,WARLOCK=true}
local function readProfiles(text, class)
    local found, list, reserved = {}, {}, {}
    for line in text:gmatch("[^\r\n]+") do
        local fields={}
        for value in line:gmatch("[^\t]+") do fields[#fields+1]=value end
        local id,name,kind,key,voice,mode,german,english,alt=unpack(fields)
        if #fields~=9 or #line>640 or not id:match("^%a%a%x+$") or #id~=34 or
           not modes[mode] or (key~="-" and not validKey(key)) or (voice~="-" and not validKey(voice)) or
           line:find("[%[%]|;]") then error("Bindings.lua") end
        if key=="-" and (alt=="KEY" or not (voice:match("^CTRL%-SHIFT%-") or voice:match("^ALT%-CTRL%-"))) then
            error("Voice shortcut")
        end
        local auto=kind:match("^(%u+)@auto$")
        if not classes[auto or kind] then error("Class") end
        local lang=id:sub(1,2)
        if auto then
            if not (voice:match("^CTRL%-SHIFT%-") or voice:match("^ALT%-CTRL%-"))
                or (alt=="KEY" and (not key:match("^%d$") or mode~="any" or german~="-" or english~="-")) then error("Auto") end
            kind=auto
            reserved[lang]=reserved[lang] or {}
            reserved[lang][voice]=true
        elseif alt=="KEY" then error("Key") end
        if kind==class then
            local p=found[id]
            if not p then
                p={id=id,name=name,rows={},revision="",auto=auto,lang=lang}
                found[id]=p
                list[#list+1]=p
            end
            if name~=p.name or auto~=p.auto or #p.rows>=200 then error("Profile") end
            p.revision=p.revision..line.."\n"
            p.rows[#p.rows+1]={key=key,voice=voice,mode=mode,de=german,en=english,alt=alt}
        end
    end
    for _,p in ipairs(list) do
        if p.auto then
            p.reserved={}
            for key in pairs(reserved[p.lang]) do p.reserved[#p.reserved+1]=key end
            table.sort(p.reserved)
            p.revision=p.revision..table.concat(p.reserved," ")
        end
    end
    table.sort(list,function(a,b) return a.name<b.name end)
    return list
end

local function book()
    local names,learned={},{}
    local bank=Enum.SpellBookSpellBank.Player
    for i=1,C_SpellBook.GetNumSpellBookSkillLines() do
        local line=C_SpellBook.GetSpellBookSkillLineInfo(i)
        if line then
            for j=line.itemIndexOffset+1,line.itemIndexOffset+line.numSpellBookItems do
                local kind,baseID,spellID=C_SpellBook.GetSpellBookItemType(j,bank)
                if kind==Enum.SpellBookItemType.Spell then
                    local n=C_SpellBook.GetSpellBookItemName(j,bank)
                    if n and n~="" and not n:find("[%[%];|]") then
                        names[n]=n
                        names[n:gsub(": "," ")]=n
                        -- Accept every known rank and its current override.
                        if readable(spellID) and spellID then learned[spellID]=n end
                        if readable(baseID) and baseID then learned[baseID]=n end
                    end
                end
            end
        end
    end
    return names,learned
end

-- Form numbers used by [form:N] are positions, not spell IDs or form IDs.
local formIDs={[768]="cat",[5487]="bear",[9634]="bear",[24858]="moon",[783]="travel",[1066]="water"}
local function formList()
    local forms={}
    if myClass=="DRUID" and GetNumShapeshiftForms and GetShapeshiftFormInfo then
        for i=1,GetNumShapeshiftForms() do
            local _,_,_,id=GetShapeshiftFormInfo(i)
            local form=formIDs[id]
            if form then forms[form]=i end
        end
    end
    return forms
end

local function condition(mode,forms)
    if mode=="any" then return "" end
    if mode=="caster" then return "[noform]" end
    if mode=="balance" then return "[noform]"..(forms.moon and "[form:"..forms.moon.."]" or "") end
    return forms[mode] and ("[form:"..forms[mode].."]") or nil
end

-- Keep the physical, form-dependent key and the individual voice keys separate.
-- A voice key has just one spell, even when the main key is reused across forms.
local function plan(profile)
    local spells,learned=book()
    local spellKeys={}
    local forms=formList()
    local groups, order, review={}, {}, {}
    local known,conflicts=0,0
    local function add(key, row, private)
        local g=groups[key]
        if not g then
            g={key=key,private=private,actions={},used={}}
            groups[key]=g
            order[#order+1]=g
        elseif private or g.private then error("Voice key conflict: "..key) end
        local m=row.mode
        local tags=m=="balance" and {"caster","moon"} or {m}
        for _,tag in ipairs(tags) do
            if g.used.any or g.used[tag] or (tag=="any" and next(g.used)) then error("Key conflict: "..key) end
            g.used[tag]=true
        end
        if row.spell and row.cond then g.actions[#g.actions+1]=row end
    end
    for _,r in ipairs(profile.rows) do
        local original=r.key~="-" and (GetBindingAction(r.key,false) or "") or ""
        local extra=r.voice~="-" and (GetBindingAction(r.voice,false) or "") or ""
        if r.alt=="KEY" then
            -- The export supplies a digit, never an action name or macro.
            -- Only a real action bar slot may be linked to the voice shortcut.
            if groups[r.voice] then error("Duplicate shortcut") end
            local ok=original:match("^ACTIONBUTTON%d+$") or original:match("^MULTIACTIONBAR%d+BUTTON%d+$")
            local g={key=r.voice,private=true,actions={},native=ok and original or nil}
            groups[g.key]=g
            order[#order+1]=g
            if ok then known=known+1 end
            if extra~="" then conflicts=conflicts+1 end
            review[#review+1]={key=r.key,name=L("Aktionsleiste","Action bar").."  "..original,ok=ok,mode=r.voice,
                info=(ok and "" or L("  ·  gesperrt","  ·  blocked"))..(extra~="" and ("  ·  "..extra) or "")}
        else
        local spell=spells[r.de] or spells[r.en] or spells[r.alt]
        local cond=condition(r.mode,forms)
        local row={mode=r.mode,spell=spell,cond=cond}
        if r.key~="-" then
            if spell and cond and not spellKeys[spell] then spellKeys[spell]=r.key end
            add(r.key,row,false)
        end
        if r.voice~="-" then add(r.voice,row,true) end
        local ok=spell and cond
        if ok then known=known+1 end
        if original~="" or extra~="" then conflicts=conflicts+1 end
        local suffix=""
        if not ok then suffix=suffix..L("  ·  gesperrt","  ·  blocked") end
        if r.voice~="-" and r.key~="-" then suffix=suffix..L("  ·  Sprache ","  ·  Voice ")..r.voice end
        if original~="" then suffix=suffix.."  ·  "..original end
        if extra~="" then suffix=suffix.."  ·  "..extra end
        review[#review+1]={key=r.key=="-" and r.voice or r.key,name=spell or L(r.de,r.en),ok=ok,mode=modes[r.mode],info=suffix}
        end
    end
    -- Reserve all inactive shortcuts too. They must never fall through to an
    -- unrelated spell or to a normal binding while auto mode is enabled.
    for _,key in ipairs(profile.reserved or {}) do
        if not groups[key] then
            order[#order+1]={key=key,private=true,actions={}}
            local original=GetBindingAction(key,false) or ""
            if original~="" then
                conflicts=conflicts+1
                review[#review+1]={key=key,name=L("Für anderes Profil reserviert","Reserved for another profile"),
                    ok=false,mode=L("Gesperrt","Blocked"),info="  ·  "..original}
            end
        elseif not groups[key].private then error("Reserved shortcut") end
    end
    return {profile=profile,groups=order,review=review,known=known,conflicts=conflicts,
        names=spells,learned=learned,keys=spellKeys}
end

local safeVisual,render,currentLayout,lastCast,hideHud
local function clear()
    ClearOverrideBindings(owner)
    for _,b in pairs(pool) do
        if b.driven then
            UnregisterAttributeDriver(b,"spell")
            b.driven=false
        end
        b:SetAttribute("type",nil)
        b:SetAttribute("spell",nil)
    end
    active=nil
    currentLayout=nil
    lastCast=nil
    if safeVisual then safeVisual(hideHud) end
end

local function install(layout)
    if InCombatLockdown() then error("Combat") end
    clear()
    for i,g in ipairs(layout.groups) do
        if g.native then
            SetOverrideBinding(owner,false,g.key,g.native)
        elseif #g.actions==1 and g.actions[1].cond=="" then
            SetOverrideBinding(owner,false,g.key,"SPELL "..g.actions[1].spell)
        else
            local b=pool[i]
            if not b then
                b=CreateFrame("Button","VoxPadSpellButton"..i,UIParent,"SecureActionButtonTemplate")
                pool[i]=b
                b:EnableMouse(false)
                b:RegisterForClicks("AnyDown","AnyUp")
                b:SetAttribute("useOnKeyDown",true)
            end
            if #g.actions>0 then
                local clauses={}
                for _,a in ipairs(g.actions) do clauses[#clauses+1]=a.cond.." "..a.spell end
                -- With no matching form the override consumes this key and
                -- cannot fall through to an unrelated action bar button.
                local rule=table.concat(clauses,"; ").."; 0"
                b:SetAttribute("spell",0)
                b:SetAttribute("type","spell")
                b.driven=true
                RegisterAttributeDriver(b,"spell",rule)
            end
            SetOverrideBindingClick(owner,false,g.key,b:GetName(),"LeftButton")
        end
    end
    active=layout.profile
end

local function enable(layout)
    if InCombatLockdown() then say(L("Erst nach dem Kampf möglich.","Wait until combat ends.")); return false end
    local ok,err=pcall(install,layout)
    if not ok then
        pcall(clear)
        say(L("Übernahme abgebrochen. ","Could not apply. ")..tostring(err))
        return false
    end
    db.selected=active.id
    db.approved[active.id]=active.revision
    db.disabled=false
    currentLayout=layout
    safeVisual(render)
    say(active.name..L(" aktiv. /voxpad öffnet die Belegung."," enabled. /voxpad shows your bindings."))
    return true
end

local function text(parent,x,y,w,font)
    local f=parent:CreateFontString(nil,"OVERLAY",font or "GameFontHighlight")
    f:SetPoint("TOPLEFT",x,-y)
    f:SetWidth(w)
    f:SetJustifyH("LEFT")
    return f
end
local function button(parent,title,x,y,w,click)
    local b=CreateFrame("Button",nil,parent,"UIPanelButtonTemplate")
    b:SetSize(w,26)
    b:SetPoint("TOPLEFT",x,-y)
    b:SetText(title)
    b:SetScript("OnClick",click)
    return b
end
local function fill(parent,r,g,b)
    local t=parent:CreateTexture(nil,"BACKGROUND")
    t:SetAllPoints()
    t:SetColorTexture(r,g,b,0.98)
end
-- One optional, read-only indicator. Spell identity comes only from the
-- player's successful cast event, never from a guessed key or speech result.
local hud,refreshQueued
local sizes={48,64,80,96}
local function sizeIndex()
    for i,side in ipairs(sizes) do if side==db.iconSize then return i end end
    return 2
end
local function place(h)
    h:ClearAllPoints()
    local x,y=db.iconX,db.iconY
    if type(x)~="number" or type(y)~="number" or math.abs(x)>10000 or math.abs(y)>10000 then
        x,y=0,-185
    end
    h:SetPoint("CENTER",UIParent,"CENTER",x,y)
end
local function dragStop(h)
    if not h.dragging then return end
    h.dragging=false
    h:StopMovingOrSizing()
    local x,y=h:GetCenter()
    local a,b=UIParent:GetCenter()
    if x and a then db.iconX=x-a;db.iconY=y-b end
    place(h)
end
local function tooltip(h)
    if not GameTooltip or not h.spellID or InCombatLockdown() then return end
    GameTooltip:SetOwner(h,"ANCHOR_TOP")
    GameTooltip:SetSpellByID(h.spellID)
    if h.key then
        local key=h.key:gsub("ALT%-","Alt+"):gsub("CTRL%-",L("Strg+","Ctrl+")):gsub("SHIFT%-","Shift+")
        GameTooltip:AddLine(L("Taste  ","Key  ")..key,.39,.9,.74)
    end
    GameTooltip:Show()
end
local function dismiss(h)
    if GameTooltip and GameTooltip:IsOwned(h) then GameTooltip:Hide() end
end
local function makeHud()
    local h=CreateFrame("Frame","VoxPadLastSpell",UIParent)
    h:Hide()
    h:SetFrameStrata("MEDIUM")
    h:SetMovable(true)
    h:SetClampedToScreen(true)
    h:EnableMouse(not InCombatLockdown())
    h:RegisterForDrag("LeftButton")
    h:SetScript("OnDragStart",function(self)
        if InCombatLockdown() then return end
        dismiss(self)
        self.dragging=true
        self:StartMoving()
    end)
    h:SetScript("OnDragStop",dragStop)
    h:SetScript("OnEnter",tooltip)
    h:SetScript("OnLeave",dismiss)
    h:SetScript("OnHide",function(self) dragStop(self);dismiss(self) end)
    if h.SetDontSavePosition then h:SetDontSavePosition(true) end
    fill(h,.045,.066,.094)
    h.icon=h:CreateTexture(nil,"ARTWORK")
    h.icon:SetPoint("TOPLEFT",2,-2)
    h.icon:SetPoint("BOTTOMRIGHT",-2,2)
    h.icon:SetTexCoord(.065,.935,.065,.935)
    local cd=CreateFrame("Cooldown",nil,h,"CooldownFrameTemplate")
    cd:SetAllPoints(h.icon)
    cd:EnableMouse(false)
    cd:SetDrawBling(false)
    cd:SetDrawEdge(true)
    cd:SetHideCountdownNumbers(false)
    if cd.SetMinimumCountdownDuration then cd:SetMinimumCountdownDuration(0) end
    h.timer=cd
    -- Keep the number above the swipe. The native countdown is the fallback
    -- on clients without an independent duration text binding.
    local top=CreateFrame("Frame",nil,cd)
    top:SetAllPoints()
    top:EnableMouse(false)
    h.number=top:CreateFontString(nil,"OVERLAY","GameFontHighlightLarge")
    h.number:SetPoint("CENTER")
    h.number:SetShadowOffset(1,-2)
    h.number:SetShadowColor(0,0,0,1)
    return h
end
local function bindNumber(h,duration)
    if not h.binding then
        local fmt=C_StringUtil.CreateSecondsFormatter()
        fmt:SetDefaultAbbreviation(Enum.SecondsFormatterAbbreviation.OneLetter)
        fmt:SetStripIntervalWhitespace(Enum.SecondsFormatterIntervalWhitespace.Strip)
        local binding=C_DurationUtil.CreateDurationTextBinding()
        binding:SetFontString(h.number)
        binding:SetFormatter(fmt)
        binding:SetExpiredText("")
        binding:SetZeroDurationText("")
        binding:SetUpdateInterval(.1)
        h.binding=binding
    end
    h.binding:SetDuration(duration)
    h.binding:SetEnabled(true)
    h.binding:UpdateFontString()
    h.timer:SetHideCountdownNumbers(true)
end
local function clearTimer(h)
    if h.binding then h.binding:SetEnabled(false) end
    h.number:SetText("")
    h.timer:Clear()
end
local function updateTimer()
    if not hud or not hud.spellID or not hud:IsShown() then return end
    local h,id=hud,hud.spellID
    -- Let the client render its own (possibly restricted) timers. Never
    -- inspect timestamps, infer spell readiness or substitute a guessed timer.
    local charges=C_Spell.GetSpellCharges and C_Spell.GetSpellCharges(id)
    local duration
    if charges and readable(charges.isActive) and charges.isActive and C_Spell.GetSpellChargeDuration then
        duration=C_Spell.GetSpellChargeDuration(id)
    end
    if not duration then duration=C_Spell.GetSpellCooldownDuration(id,true) end
    if not duration then clearTimer(h);return end
    h.timer:SetCooldownFromDurationObject(duration,true)
    if not h.nativeOnly and not pcall(bindNumber,h,duration) then
        h.nativeOnly=true
        if h.binding then h.binding:SetEnabled(false) end
        h.number:SetText("")
        h.timer:SetHideCountdownNumbers(false)
    end
end
hideHud=function()
    if not hud then return end
    hud:Hide()
    hud.spellID=nil
    hud.key=nil
    clearTimer(hud)
end
render=function()
    if not currentLayout or not active or db.display~="last" or not lastCast then hideHud();return end
    if not hud then hud=makeHud() end
    local h=hud
    local side=sizes[sizeIndex()]
    h:SetSize(side,side)
    if h.number.SetFontObject then h.number:SetFontObject(side>64 and "GameFontNormalHuge" or "GameFontHighlightLarge") end
    h.number:SetWidth(side-4)
    if not h.dragging then place(h) end
    if h.spellID~=lastCast.id then clearTimer(h) end
    h.spellID=lastCast.id
    h.key=lastCast.key
    h.icon:SetTexture(C_Spell.GetSpellTexture(h.spellID) or 134400)
    h:EnableMouse(not InCombatLockdown())
    h:Show()
    if GameTooltip and GameTooltip:IsOwned(h) then tooltip(h) end
    updateTimer()
end
local displayFault=false
safeVisual=function(callback,...)
    if displayFault then return end
    local ok=pcall(callback,...)
    if not ok then
        displayFault=true
        if hud then hud:Hide() end
        say(L("Die Anzeige ist nicht verfügbar. /voxpad öffnet die Einstellungen.","Display unavailable. Use /voxpad to open settings."))
    end
end
local function requestRefresh()
    if refreshQueued or not hud or not hud:IsShown() then return end
    refreshQueued=true
    C_Timer.After(0,function()
        refreshQueued=false
        safeVisual(updateTimer)
    end)
end
local function visualEvent(event,unit,cast,spellID)
    if not currentLayout or db.display~="last" then return end
    if event=="UNIT_SPELLCAST_SUCCEEDED" then
        if not readable(unit) or unit~="player" or not readable(spellID) or not spellID then return end
        local name=currentLayout.learned[spellID]
        if not name and C_Spell.GetSpellName then
            local n=C_Spell.GetSpellName(spellID)
            if readable(n) and currentLayout.names[n] then name=n end
        end
        if not name then return end
        lastCast={id=spellID,key=currentLayout.keys[name]}
        render()
        -- Some cooldowns begin one frame after UNIT_SPELLCAST_SUCCEEDED.
        requestRefresh()
    elseif event=="PLAYER_REGEN_DISABLED" or event=="PLAYER_REGEN_ENABLED" then
        if hud then
            if event=="PLAYER_REGEN_DISABLED" then dragStop(hud);dismiss(hud) end
            hud:EnableMouse(event=="PLAYER_REGEN_ENABLED")
        end
    elseif event=="UI_SCALE_CHANGED" or event=="DISPLAY_SIZE_CHANGED" then
        if hud then place(hud) end
    else requestRefresh() end
end
local function updateChoices()
    if not panel then return end
    local on=db.display=="last"
    panel.iconButton:SetText(on and L("|cff65e5bdLetzter Zauber  ·  An|r","|cff65e5bdLast spell  ·  On|r") or L("Letzter Zauber  ·  Aus","Last spell  ·  Off"))
    panel.sizeButton:SetText(L("Größe  ","Size  ")..sizes[sizeIndex()].." px")
end
local function choose(mode)
    if mode=="reset" then db.iconX=nil;db.iconY=nil;db.iconSize=nil
    elseif mode=="size" then db.iconSize=sizes[sizeIndex()%#sizes+1]
    else db.display=mode end
    displayFault=false
    if mode=="off" then lastCast=nil end
    updateChoices()
    safeVisual(render)
    if mode=="last" then
        if not active then say(L("Anzeige gespeichert. Aktiviere zuerst ein Profil.","Display saved. Enable a profile first."))
        elseif not lastCast then say(L("Das Symbol erscheint nach dem ersten erfolgreichen Zauber.","The icon will appear after your first successful spell.")) end
    elseif mode=="off" then say(L("Zaubersymbol ausgeblendet.","Spell icon hidden.")) end
end
local function visualControls(f)
    text(f,22,374,88,"GameFontNormal"):SetText(L("Anzeige","Display"))
    f.iconButton=button(f,"",104,366,218,function() choose(db.display=="last" and "off" or "last") end)
    f.sizeButton=button(f,"",330,366,146,function() choose("size") end)
    button(f,L("Zurücksetzen","Reset position and size"),484,366,202,function() choose("reset") end)
    text(f,22,401,666,"GameFontHighlightSmall"):SetText(L("Nach dem Zaubern erscheint das Symbol mit Restzeit. Außerhalb des Kampfes kannst du es verschieben.",
        "The icon shows your last cast and its remaining cooldown. Drag it to move it outside combat."))
end

local review
local function onDisable()
    if InCombatLockdown() then say(L("Erst nach dem Kampf möglich.","Wait until combat ends.")); return end
    clear()
    db.disabled=true
    db.selected=nil
    if panel then panel:Hide() end
    say(L("Aus. Deine bisherigen Tasten gelten wieder.","Off. Your previous key bindings are active again."))
end
local function createPanel()
    local f=CreateFrame("Frame","VoxPadProfileFrame",UIParent)
    f:Hide()
    f:SetFrameStrata("DIALOG")
    f:SetSize(710,548)
    f:SetPoint("CENTER")
    f:SetMovable(true)
    f:EnableMouse(true)
    f:RegisterForDrag("LeftButton")
    f:SetClampedToScreen(true)
    f:SetScript("OnDragStart",f.StartMoving)
    f:SetScript("OnDragStop",f.StopMovingOrSizing)
    fill(f,.052,.075,.105)
    UISpecialFrames[#UISpecialFrames+1]=f:GetName()
    text(f,22,18,640,"GameFontNormalLarge"):SetText("|cff65e5bdVoxPad|r   ·   "..L("Zauber für diesen Charakter","Spells for this character"))
    f.title=text(f,22,58,545,"GameFontHighlightLarge")
    f.prev=button(f,"<",585,49,42,function() review((selected-2)%#profiles+1) end)
    f.next=button(f,">",638,49,42,function() review(selected%#profiles+1) end)
    f.summary=text(f,22,87,666)
    f.scroll=CreateFrame("ScrollFrame",nil,f,"UIPanelScrollFrameTemplate")
    f.scroll:SetPoint("TOPLEFT",20,-116)
    f.scroll:SetSize(642,245)
    f.body=CreateFrame("Frame",nil,f.scroll)
    f.body:SetSize(640,245)
    f.scroll:SetScrollChild(f.body)
    f.rows={}
    visualControls(f)
    f.notice=text(f,22,432,666,"GameFontHighlightSmall")
    f.notice:SetText(L("Die Belegungen gelten auch für die Tastatur und haben Vorrang vor den angezeigten WoW-Tasten. Ungelernte Zauber und unpassende Gestalten sind gesperrt. /voxpad weiter wechselt die Vorschau, /voxpad an bestätigt sie und /voxpad aus schaltet sie ab.",
        "Bindings also affect the keyboard and override the listed WoW actions. Missing spells and incompatible forms are blocked. Use /voxpad next to change the preview, /voxpad on to confirm it or /voxpad off to disable."))
    f.off=button(f,L("Deaktivieren","Disable"),18,501,145,onDisable)
    button(f,L("Schließen","Close"),376,501,120,function() f:Hide() end)
    f.enable=button(f,L("Profil aktivieren","Enable profile"),504,501,185,function()
        if not InCombatLockdown() and shown and enable(shown) then f:Hide() end
    end)
    return f
end

review=function(index)
    if not db then return end
    if InCombatLockdown() then say(L("Nach dem Kampf erneut öffnen.","Open this after combat."));return end
    if #profiles==0 then say(L("Kein passendes Profil. In VoxPad übertragen und /reload eingeben.",
        "No matching profile. Send one from VoxPad and use /reload."));return end
    selected=index or 1
    local ok,result=pcall(plan,profiles[selected])
    if not ok then say(L("Profil nicht lesbar. ","Cannot read profile. ")..tostring(result));return end
    shown=result
    if not panel then panel=createPanel() end
    local f=panel
    updateChoices()
    f.title:SetText((shown.profile.auto and "Auto  ·  " or "")..shown.profile.name.."   "..selected.."/"..#profiles..(active==shown.profile and L("   |cff65e5bdAktiv|r","   |cff65e5bdActive|r") or ""))
    f.prev:SetShown(#profiles>1)
    f.next:SetShown(#profiles>1)
    f.summary:SetText(shown.known.."/"..#shown.review..L(" verfügbar   ·   "," available   ·   ")..shown.conflicts..L(" mit bisheriger Belegung"," with existing bindings"))
    if shown.profile.auto then
        f.summary:SetText(shown.known.."/"..#shown.profile.rows..L(" verfügbar   ·   "," available   ·   ")..
            #shown.profile.reserved..L(" Sprachkombinationen reserviert   ·   "," reserved voice shortcuts   ·   ")..shown.conflicts..L(" mit Belegung"," existing bindings"))
    end
    for _,r in ipairs(f.rows) do r:Hide() end
    local y=0
    for i,entry in ipairs(shown.review) do
        local r=f.rows[i]
        if not r then
            r=CreateFrame("Frame",nil,f.body)
            r:SetWidth(639)
            fill(r,.092,.125,.17)
            r.key=text(r,12,10,170)
            r.label=text(r,182,10,448)
            r.detail=text(r,182,28,445,"GameFontHighlightSmall")
            f.rows[i]=r
        end
        r.key:SetText("|cff65e5bd"..entry.key.."|r")
        r.label:SetText(entry.name)
        r.detail:SetText((entry.ok and "|cffb4ccdc" or "|cffffad77")..entry.mode..entry.info.."|r")
        r:SetHeight(38+r.detail:GetStringHeight())
        r:SetPoint("TOPLEFT",0,-y)
        r:Show()
        y=y+r:GetHeight()+3
    end
    f.body:SetHeight(math.max(245,y))
    f.scroll:SetVerticalScroll(0)
    f.enable:SetEnabled(shown.known>0)
    f:Show()
end

local function preferred()
    for i,p in ipairs(profiles) do if p.id==db.selected then return i end end
    return 1
end
local function loadProfile()
    if InCombatLockdown() then deferred=true;return end
    deferred=false
    if not db or #profiles==0 or db.disabled then return end
    local index=preferred()
    local p=profiles[index]
    if p.id==db.selected and db.approved[p.id]==p.revision then
        local ok,layout=pcall(plan,p)
        if ok and layout.known>0 and enable(layout) then return end
    end
    review(index)
end
owner:RegisterEvent("PLAYER_LOGIN")
owner:RegisterEvent("PLAYER_ENTERING_WORLD")
owner:RegisterEvent("PLAYER_REGEN_ENABLED")
owner:RegisterEvent("PLAYER_REGEN_DISABLED")
owner:RegisterEvent("SPELL_UPDATE_COOLDOWN")
owner:RegisterEvent("SPELL_UPDATE_CHARGES")
owner:RegisterEvent("UI_SCALE_CHANGED")
owner:RegisterEvent("DISPLAY_SIZE_CHANGED")
owner:RegisterUnitEvent("UNIT_SPELLCAST_SUCCEEDED","player")
owner:SetScript("OnEvent",function(self,event,...)
    if event=="PLAYER_LOGIN" then
        local _,class=UnitClass("player")
        myClass=class
        if type(VoxPadCharacter)~="table" then VoxPadCharacter={} end
        db=VoxPadCharacter
        if type(db.approved)~="table" then db.approved={} end
        local ok,list=pcall(readProfiles,vp.data or "",class)
        if ok then profiles=list else say("Bindings.lua · "..tostring(list)) end
    elseif event=="PLAYER_ENTERING_WORLD" then
        self:UnregisterEvent("PLAYER_ENTERING_WORLD")
        C_Timer.After(0.7,loadProfile)
    elseif event=="PLAYER_REGEN_ENABLED" and deferred then
        loadProfile()
    elseif event=="PLAYER_REGEN_DISABLED" and panel then
        panel:Hide()
    end
    if currentLayout then safeVisual(visualEvent,event,...) end
end)
SLASH_VOXPAD1="/voxpad"
SlashCmdList["VOXPAD"]=function(msg)
    if not db then return end
    msg=msg:lower():match("^%s*(.-)%s*$")
    if msg=="off" or msg=="aus" then onDisable()
    elseif msg=="letzter" or msg=="last" then choose("last")
    elseif msg=="anzeige aus" or msg=="hide" then choose("off")
    elseif msg=="größe" or msg=="groesse" or msg=="size" then choose("size")
    elseif msg=="reset" then choose("reset")
    elseif (msg=="on" or msg=="an") and panel and panel:IsShown() and shown then
        if shown.known>0 and enable(shown) then panel:Hide() end
    elseif (msg=="next" or msg=="weiter") and panel and panel:IsShown() and #profiles>0 then
        review(selected%#profiles+1)
    else review(preferred()) end
end
