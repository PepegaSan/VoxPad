using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace VoxPad
{
    // The form labels belong to the game, never to the speech recognizer. The add-on
    // resolves them against the character's own form list when WoW loads the data.
    internal static class WowForms
    {
        internal static readonly string[] Codes={"auto","any","caster","balance","cat","bear","moon","travel","water"};
        internal static string Label(string code)
        {
            string[] names=L.English ?
                new[]{"Automatic","All forms","No form","No form or Moonkin","Cat","Bear / Dire Bear","Moonkin","Travel","Aquatic"} :
                new[]{"Automatisch","Alle Gestalten","Normalgestalt","Normal oder Mondkin","Katze","Bär / Terrorbär","Mondkin","Reisegestalt","Wassergestalt"};
            return names[Math.Max(0,Array.IndexOf(Codes,code))];
        }
        internal static string Default(WowSpell spell)
        {
            if(spell==null || !spell.Druid) return "any";
            switch(spell.EnglishGroup)
            {
                case "Cat": return "cat";
                case "Bear": return "bear";
                case "Restoration": return "caster";
                case "Balance":
                    if(spell.Id=="Barkskin" || spell.Id=="Faerie Fire") return "any";
                    return "balance";
                default: return "any";
            }
        }
        internal static string Resolve(Binding cmd,WowSpell spell)
        {
            if(!spell.Druid) return "any";
            return cmd.WowForm=="auto" ? Default(spell) : cmd.WowForm;
        }
        internal static int Mask(string code)
        {
            switch(code)
            {
                case "caster":return 1;
                case "balance":return 1|8;
                case "cat":return 2;
                case "bear":return 4;
                case "moon":return 8;
                case "travel":return 16;
                case "water":return 32;
                default:return 63;
            }
        }
    }

    internal sealed class WowEntry
    {
        internal WowSpell Spell;
        internal string Key,Voice,Form,Profile;
        internal bool VoiceOnly;
        internal string Title {get {return Spell==null ? L.T("Aktionsleiste","Action bar")+" · "+L.Key(Key) : Spell.Name;}}
        internal List<Binding> Commands=new List<Binding>();
    }

    internal sealed class WowTransfer
    {
        const string Head="-- VoxPad 1 | Generated spell bindings\nlocal _, vp = ...\nvp.data = [==[\n";
        const string Tail="]==]\n";
        internal const int Limit=1024*1024;
        internal string Id,Name,Class;
        internal List<WowEntry> Rows=new List<WowEntry>();
        internal List<string> Errors=new List<string>();
        internal List<string> Skipped=new List<string>();
        internal readonly HashSet<Binding> Shared=new HashSet<Binding>();
        internal bool Automatic;
        internal WowTransfer[] Parts;
        internal Settings Combined;
        internal readonly Dictionary<Binding,Binding> Routes=new Dictionary<Binding,Binding>();
        internal bool CanSend {get {return Rows.Count>0 && Errors.Count==0;}}
        internal static bool ForWow(Settings cfg)
        {
            return String.Equals(cfg.Program,"Wow",StringComparison.OrdinalIgnoreCase);
        }
        internal static string WowKey(string chord)
        {
            if(!Keyboard.Valid(chord) || Keyboard.Reserved(chord) || chord.Contains("Win+")) return null;
            string key=Keyboard.MainKey(chord);
            switch(key)
            {
                case "Leertaste": key="SPACE";break;
                case "Rücktaste": key="BACKSPACE";break;
                case "Bild auf": key="PAGEUP";break;
                case "Bild ab": key="PAGEDOWN";break;
                case "Pos 1": key="HOME";break;
                case "Ende": key="END";break;
                case "Links": key="LEFT";break;
                case "Rechts": key="RIGHT";break;
                case "Oben": key="UP";break;
                case "Unten": key="DOWN";break;
                case "Esc": case "Enter": case "Tab": return null;
                default: key=key.Replace("Num ","NUMPAD");break;
            }
            return (chord.Contains("Alt+")?"ALT-":"")+(chord.Contains("Ctrl+")?"CTRL-":"")+
                (chord.Contains("Shift+")?"SHIFT-":"")+key;
        }

        static string Clean(string s)
        {
            // Fields cannot close the Lua long string, start a new row or add
            // formatting codes to the confirmation window in the game.
            return Regex.Replace(s??"", @"[\p{C}\[\]\|]+"," ").Trim();
        }
        static IEnumerable<string> ExtraKeys(Settings cfg)
        {
            var taken=new HashSet<string>(cfg.Commands.Select(b=>b.Key));
            foreach(string k in new[]{"F1","F2","F3","F4","F5","F6","F7","F9","F10","F11","F12","1","2","3","4","5","6","7","8","9","0"})
            {
                string key="Ctrl+Shift+"+k;
                if(!taken.Contains(key)) yield return key;
            }
        }
        internal static WowTransfer Plan(Settings cfg,string profileFile)
        {
            string id=Path.GetFileNameWithoutExtension(profileFile);
            Guid guid;
            if(!Guid.TryParseExact(id,"N",out guid) || !ForWow(cfg)) throw new InvalidDataException(L.T("Wähle ein Spielprofil für Wow.exe.","Select a game profile for Wow.exe."));
            var plan=new WowTransfer {Id=L.Code+guid.ToString("N"),Name=Clean(cfg.ProfileName)};
            if(plan.Name.Length==0) plan.Name="VoxPad";
            foreach(var b in cfg.Commands)
            {
                var spell=WowSpell.Match(b);
                if(spell==null) { plan.Skipped.Add(b.Word); continue; }
                string playerClass=spell.ClassId;
                if(plan.Class!=null && plan.Class!=playerClass)
                {
                    if(!plan.Errors.Any()) plan.Errors.Add(L.T("Verwende für jede Klasse ein eigenes Profil.","Use a separate profile for each class."));
                    continue;
                }
                plan.Class=playerClass;
                if(WowKey(b.Key)==null || b.Duration!=0)
                {
                    plan.Errors.Add(spell.Name+L.T(" · Wähle „Tippen“ ohne Windows, Tab, Esc oder Enter."," · Select Tap without Windows, Tab, Esc or Enter."));
                    continue;
                }
                string mode=WowForms.Resolve(b,spell);
                var row=plan.Rows.FirstOrDefault(r=>r.Key==b.Key && r.Spell==spell && r.Form==mode);
                if(row==null)
                {
                    row=new WowEntry {Key=b.Key,Spell=spell,Form=mode,VoiceOnly=b.VoiceOnly};
                    plan.Rows.Add(row);
                }
                if(b.VoiceOnly)
                {
                    if(cfg.Commands.Any(x=>x!=b && x.Key==b.Key))
                        plan.Errors.Add(L.Key(b.Key)+L.T(" · Sprachkombination doppelt belegt."," · Duplicate voice shortcut."));
                    row.Voice=b.Key;
                }
                row.Commands.Add(b);
            }
            if(plan.Rows.Count==0 && plan.Errors.Count==0)
                plan.Errors.Add(L.T("Verknüpfe zuerst einen Befehl mit einem WoW-Zauber.","Link a command to a WoW spell first."));
            var extras=new Queue<string>(ExtraKeys(cfg));
            foreach(var group in plan.Rows.GroupBy(r=>r.Key).OrderBy(g=>g.Key,StringComparer.Ordinal))
            {
                if(cfg.Commands.Any(b=>b.Key==group.Key && b.Duration!=0))
                    plan.Errors.Add(L.Key(group.Key)+L.T(" · Auch zum Halten belegt."," · Also used for a held key."));
                if(group.Count()<2) continue;
                int mask=0;
                foreach(var row in group.OrderBy(r=>r.Spell.Id,StringComparer.Ordinal))
                {
                    foreach(var b in row.Commands) plan.Shared.Add(b);
                    int next=WowForms.Mask(row.Form);
                    if((mask&next)!=0) plan.Errors.Add(L.Key(group.Key)+L.T(" · Überschneidung bei "," · Overlapping forms for ")+row.Spell.Name);
                    mask|=next;
                    // Identical physical keys carry no spell identity. Each
                    // spoken intent gets ONE different, visible shortcut.
                    if(extras.Count>0) row.Voice=extras.Dequeue();
                    else plan.Errors.Add(L.T("Keine freie Zusatzkombination für ","No available voice shortcut for ")+row.Spell.Name);
                }
            }
            return plan;
        }

        internal string[] Lines()
        {
            if(!CanSend) throw new InvalidOperationException();
            if(Parts!=null) return Parts.SelectMany(p=>p.Lines()).ToArray();
            return Rows.Select(r=>String.Join("\t",Id,Name,Class+(Automatic?"@auto":""),r.VoiceOnly?"-":WowKey(r.Key),
                r.Voice==null?"-":WowKey(r.Voice),r.Form,r.Spell==null?"-":Clean(r.Spell.German),
                r.Spell==null?"-":Clean(r.Spell.English),
                r.Spell==null?"KEY":r.Spell.Alternative==null?"-":Clean(r.Spell.Alternative))).ToArray();
        }
        bool Covers(string line)
        {
            if(Parts==null) return line.StartsWith(Id+"\t",StringComparison.Ordinal);
            return Parts.Any(p=>p.Covers(line)) || (line.StartsWith(L.Code,StringComparison.Ordinal) && line.Split('\t')[2].EndsWith("@auto",StringComparison.Ordinal));
        }
        string ExportPath(string addon)
        {
            var path=DataPath(addon);
            if(Automatic && !File.ReadLines(Path.Combine(addon,"VoxPad.toc")).Contains("## X-VoxPad-Auto: 1"))
                throw new InvalidDataException(L.T("Aktualisiere zuerst das Add-on.","Update the add-on first."));
            if(Rows.Any(r=>r.VoiceOnly) && !File.ReadLines(Path.Combine(addon,"VoxPad.toc")).Contains("## X-VoxPad-Quick: 1"))
                throw new InvalidDataException(L.T("Wähle zuerst „Add-on aktualisieren“.","Choose Update add-on first."));
            if(Rows.Any(r=>r.Spell!=null && !r.Spell.Druid && r.Spell.Class!=BookTab.Mage) &&
                !File.ReadLines(Path.Combine(addon,"VoxPad.toc")).Contains("## X-VoxPad-Classes: 9"))
                throw new InvalidDataException(L.T("Wähle zuerst „Add-on aktualisieren“. Diese Klasse braucht Version 1.12 oder neuer.",
                    "Choose Update add-on first. This class requires version 1.12 or later."));
            return path;
        }

        static string DataPath(string addon)
        {
            string toc=Path.Combine(addon,"VoxPad.toc");
            if(!File.Exists(toc) || !File.ReadLines(toc).Contains("## X-VoxPad-Format: 1") ||
                !File.Exists(Path.Combine(addon,"VoxPad.lua"))) throw new InvalidDataException(L.T("VoxPad-Add-on fehlt oder ist veraltet.","VoxPad add-on missing or outdated."));
            if((new DirectoryInfo(addon).Attributes & FileAttributes.ReparsePoint)!=0) throw new IOException("VoxPad folder link");
            return Path.Combine(addon,"Bindings.lua");
        }
        internal static string[] Read(string path)
        {
            string problem=L.T("Bindings.lua wurde verändert. Die Datei bleibt erhalten.","Bindings.lua was modified. The file is unchanged.");
            var info=new FileInfo(path);
            if(!info.Exists || info.Length>Limit || (info.Attributes & FileAttributes.ReparsePoint)!=0) throw new InvalidDataException(problem);
            var data=File.ReadAllText(path,new UTF8Encoding(false,true)).Replace("\r\n","\n");
            if(!data.StartsWith(Head,StringComparison.Ordinal) || !data.EndsWith(Tail,StringComparison.Ordinal) || data.Length<Head.Length+Tail.Length)
                throw new InvalidDataException(problem);
            return ParseRows(data.Substring(Head.Length,data.Length-Head.Length-Tail.Length));
        }
        internal static string[] ParseRows(string rows)
        {
            var lines=rows.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
            foreach(string line in lines)
            {
                var fields=line.Split('\t');
                if(fields.Length!=9 || !Regex.IsMatch(fields[0],"^(de|en)[0-9a-f]{32}$") ||
                    fields.Any(s=>s.Length==0 || s.Length>100 || s!=Clean(s))) throw new InvalidDataException();
            }
            return lines;
        }
        internal static string FormatRows(IEnumerable<string> lines)
        {
            var body=String.Join("\n",lines);
            string content=Head+body+(body.Length==0 ? "" : "\n")+Tail;
            if(Encoding.UTF8.GetByteCount(content)>Limit) throw new IOException("Bindings.lua > 1 MB");
            return content;
        }

        internal bool Matches(string addon)
        {
            if(!CanSend || String.IsNullOrEmpty(addon)) return false;
            return Read(ExportPath(addon)).Where(Covers).SequenceEqual(Lines());
        }
        internal void Write(string addon)
        {
            string path=ExportPath(addon);
            var lines=Read(path).Where(l=>!Covers(l)).Concat(Lines());
            string content=FormatRows(lines);
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllText(temp,content,new UTF8Encoding(false));
                Read(temp);
                File.Replace(temp,path,null);
                if(!Matches(addon)) throw new IOException(L.T("Übertragung fehlgeschlagen.","Transfer failed."));
            }
            finally { if(File.Exists(temp)) File.Delete(temp); }
        }
    }

    internal sealed partial class App
    {
        internal string wowDirectory;
        WowTransfer pendingWow;
        readonly Dictionary<Binding,Binding> voiceRoutes=new Dictionary<Binding,Binding>();
        ComboBox SpellPick {get {return Ui<ComboBox>("SpellPick");}}
        ComboBox FormPick {get {return Ui<ComboBox>("FormPick");}}
        WowSpell[] spellOptions;
        bool updatingSpell;

        void SetupTransfer()
        {
            Click("BookSend",ReviewTransfer);
            Click("SendBack",BackToBook);
            Click("SendNow",SendToWow);
            Click("SendFolder",PickAddon);
            Click("InstallAddon",InstallWowAddon);
            Ui<CheckBox>("SendAuto").Click+=delegate {RenderTransfer();};
            SpellPick.SelectionChanged+=delegate
            {
                if(updatingSpell || SpellPick.SelectedIndex<0) return;
                editingSpell=SpellPick.SelectedIndex<2 ? null : spellOptions[SpellPick.SelectedIndex-2];
                Show("EditProfileName",editingSpell!=null);
                UpdateFormPicker("auto");
                Text("EditTitle").Text=editingSpell!=null ? editingSpell.Name : L.T("Sprachbefehl","Voice command");
                EditWordHint();
                Text("EditInfo").SetResourceReference(TextBlock.TextProperty,editingSpell!=null?"Ui.EditSpell":"Ui.EditInfo");
            };
        }
        void SpellEditor(Binding b)
        {
            bool wow=WowTransfer.ForWow(Config);
            Show("WowLink",wow);
            if(!wow) return;
            updatingSpell=true;
            try
            {
                var preferred=editingSpell==null ? KnownClass() : editingSpell.Class;
                spellOptions=WowSpell.All.OrderByDescending(s=>s.Class==preferred).ThenBy(s=>s.Name).ToArray();
                var shared=new HashSet<string>(spellOptions.GroupBy(s=>s.Name).Where(g=>g.Count()>1).Select(g=>g.Key));
                SpellPick.ItemsSource=new[]{L.T("Nach Name","Match by name"),L.T("Nur Taste","Key only")}.Concat(
                    spellOptions.Select(s=>shared.Contains(s.Name) ? s.Name+"  ·  "+WowClasses.Label(s.Class) : s.Name)).ToArray();
                SpellPick.SelectedIndex=editingSpell==null ? (b!=null && b.KeyOnly?1:0) : Array.IndexOf(spellOptions,editingSpell)+2;
                UpdateFormPicker(b==null?"auto":b.WowForm);
            }
            finally {updatingSpell=false;}
        }
        void UpdateFormPicker(string mode)
        {
            bool druid=editingSpell!=null && editingSpell.Druid;
            FormPick.IsEnabled=druid;
            FormPick.ItemsSource=WowForms.Codes.Select(c=>c=="auto" ? WowForms.Label(WowForms.Default(editingSpell))+L.T(" (auto)"," (auto)") : WowForms.Label(c)).ToArray();
            FormPick.SelectedIndex=druid ? Math.Max(0,Array.IndexOf(WowForms.Codes,mode)) : 0;
        }
        string WowFolderFile {get {return Path.Combine(dataDir,"wow-addon.txt");}}
        string FindAddon()
        {
            if(wowDirectory!=null) return wowDirectory;
            try
            {
                if(File.Exists(WowFolderFile))
                {
                    string stored=File.ReadAllText(WowFolderFile).Trim();
                    if(Path.IsPathRooted(stored) && !stored.StartsWith(@"\\") && File.Exists(Path.Combine(stored,"VoxPad.toc")))
                        return wowDirectory=stored;
                }
                var bases=new List<string> {Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)};
                bases.AddRange(DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed).Select(d=>d.RootDirectory.FullName));
                foreach(var folder in bases)
                {
                    var path=Path.Combine(folder,@"World of Warcraft\_forever_\Interface\AddOns\VoxPad");
                    if(File.Exists(Path.Combine(path,"VoxPad.toc"))) return wowDirectory=path;
                }
            }
            catch(Exception e) { System.Diagnostics.Debug.WriteLine(e.Message); }
            return null;
        }
        void PickAddon()
        {
            var dialog=new OpenFileDialog {Title=L.T("Wähle die Datei VoxPad.toc im WoW-Add-on.","Choose VoxPad.toc inside the WoW add-on."),Filter="VoxPad|VoxPad.toc",CheckFileExists=true};
            if(dialog.ShowDialog(View)!=true) return;
            wowDirectory=Path.GetDirectoryName(dialog.FileName);
            ShowDestination();
        }
        void ShowDestination()
        {
            string path=FindAddon();
            Text("SendPath").Text=path??L.T("Installiere das Add-on oder wähle VoxPad.toc.","Install the add-on or locate VoxPad.toc.");
            Btn("InstallAddon").Content=path==null ? L.T("Add-on installieren","Install add-on") : L.T("Add-on aktualisieren","Update add-on");
            Text("SendPath").ToolTip=path;
            Btn("SendNow").IsEnabled=pendingWow!=null && pendingWow.CanSend && path!=null;
        }

        void ReviewTransfer()
        {
            if(Running || !WowTransfer.ForWow(quickConfig??Config)) return;
            bookOffset=Ui<ScrollViewer>("BookScroll").VerticalOffset;
            Ui<CheckBox>("SendAuto").IsChecked=AutoPreference;
            Ui<CheckBox>("SendAuto").IsEnabled=true;
            Btn("SendBack").Content=L.T("Zurück","Back");
            Btn("SendFolder").IsEnabled=Btn("InstallAddon").IsEnabled=true;
            RenderTransfer();
            OpenPanel("SendPanel"); Btn("SendBack").Focus();
        }
        void RenderTransfer()
        {
            bool auto=Ui<CheckBox>("SendAuto").IsChecked==true;
            var cfg=quickConfig??Config;
            string path=quickFile??file;
            try
            {
                var candidates=profiles.AsEnumerable();
                if(quickConfig!=null) candidates=candidates.Concat(new[]{new GameProfile{FileName=path,Name=cfg.ProfileName,Program="Wow"}});
                pendingWow=(auto || AutoPreference) ? WowAuto.Group(candidates,cfg,path,auto) : WowTransfer.Plan(cfg,path);
            }
            catch(Exception e)
            {
                pendingWow=new WowTransfer();
                pendingWow.Errors.Add(L.T("Profile prüfen. ","Check your profiles. ")+e.Message);
            }
            bool group=pendingWow.Parts!=null;
            Text("SendProfile").Text=(group ? pendingWow.Parts.Length+L.T(" Profile"," profiles") : cfg.ProfileName)+
                "   ·   "+pendingWow.Rows.Count+(pendingWow.Rows.Count==1 ? L.T(" Belegung"," binding") : L.T(" Belegungen"," bindings"));
            Btn("SendNow").Content=quickConfig!=null ? L.T("Erstellen und übertragen","Create and send") :
                group ? L.T("Profile übertragen","Send profiles") : L.T("Profil übertragen","Send profile");
            var list=Ui<StackPanel>("SendRows");
            list.Children.Clear();
            string last=null;
            foreach(var r in pendingWow.Rows)
            {
                if(group && last!=r.Profile)
                {
                    last=r.Profile;
                    var title=BookLabel(last,green,true);
                    title.Margin=new Thickness(10,9,10,5);
                    list.Children.Add(title);
                }
                var g=new Grid {Margin=new Thickness(10,6,8,6)};
                Columns(g,new[]{135,0,165,155});
                Cell(g,0,BookLabel(r.VoiceOnly?"–":L.Key(r.Key),green,true));
                Cell(g,1,BookLabel(r.Title,pale,true));
                Cell(g,2,BookLabel(r.Spell!=null && r.Spell.Druid?WowForms.Label(r.Form):"–",soft));
                Cell(g,3,BookLabel(L.Key(r.Voice??r.Key),r.Voice!=null?warn:soft));
                list.Children.Add(g);
            }
            Text("SendSkipped").Text=pendingWow.Skipped.Count==0 ? "" : (auto?L.T("In der Automatik aus  ·  ","Off in auto mode  ·  "):L.T("Nur in VoxPad  ·  ","VoxPad only  ·  "))+String.Join(", ",pendingWow.Skipped);
            if(auto && pendingWow.CanSend)
                Text("SendSkipped").Text=L.T("Gemeinsame Tasten  ·  ","Shared keys  ·  ")+
                    String.Join(", ",pendingWow.Combined.Commands.Where(b=>!pendingWow.Routes.ContainsKey(b)).Select(b=>b.Word))+
                    (Text("SendSkipped").Text.Length>0?"\n"+Text("SendSkipped").Text:"");
            Text("SendSkipped").ToolTip=Text("SendSkipped").Text;
            Text("SendInfo").Foreground=pendingWow.CanSend ? soft : warn;
            Text("SendInfo").Text=!pendingWow.CanSend ? String.Join("\n",pendingWow.Errors.Take(2)) :
                auto ? L.T("VoxPad hört im Spiel auf alle gezeigten Profile. Die zusätzlichen Sprachkombinationen bitte freihalten. Bestätige nach /reload einmal pro Charakter das passende Profil.",
                    "VoxPad listens for all listed profiles in game. Reserve the voice shortcuts shown above. Confirm the matching profile once per character after /reload.") :
                group ? L.T("Die Übertragung schaltet die Automatik aus. Wähle danach das Profil in VoxPad und in WoW wieder selbst.",
                    "Sending these profiles turns off auto mode. Choose the active profile in both VoxPad and WoW.") :
                pendingWow.Rows.Any(r=>r.VoiceOnly) ? L.T("VoxPad vergibt die Sprachkombinationen automatisch. Halte sie für VoxPad frei. In WoW nach /reload das neue Profil bestätigen.",
                    "VoxPad assigns voice shortcuts automatically. Keep them free for VoxPad. Confirm the new profile in WoW after /reload.") :
                (pendingWow.Shared.Count==0 ? L.T("WoW verwendet die Tasten direkt für die gelernten Zauber. ","WoW binds keys directly to learned spells. ") :
                L.T("Bei geteilten Tasten nutzt die Stimme eigene Kombinationen. WoW prüft die Gestalt. ","Spells sharing a key use separate voice shortcuts. WoW checks the form. "))+
                L.T("Nach /reload im Spiel prüfen und bestätigen. /voxpad öffnet die Auswahl.","Review and confirm in game after /reload. Use /voxpad to reopen the list.");
            ShowDestination();
            Ui<ScrollViewer>("SendScroll").ScrollToTop();
        }
        void SendToWow()
        {
            if(Running || pendingWow==null || !pendingWow.CanSend || wowDirectory==null) return;
            try
            {
                bool quick=quickConfig!=null;
                if(quick) SaveQuickTransfer();
                else pendingWow.Write(wowDirectory);
                SaveAutoMode(pendingWow.Automatic);
                try { Directory.CreateDirectory(dataDir); File.WriteAllText(WowFolderFile,wowDirectory); }
                catch(IOException) {} catch(UnauthorizedAccessException) {}
                Btn("SendNow").IsEnabled=false;
                if(quick)
                {
                    pendingWow=null;
                    Btn("SendBack").Content=L.T("Fertig","Done");
                    Btn("SendNow").Content=L.T("Übertragen","Sent");
                    Ui<CheckBox>("SendAuto").IsEnabled=false;
                    Btn("SendFolder").IsEnabled=Btn("InstallAddon").IsEnabled=false;
                }
                Text("SendInfo").Foreground=green;
                Text("SendInfo").Text=quick ? L.T("Übertragen. Starte WoW beim ersten Mal neu, sonst genügt /reload. Öffne /voxpad, wähle mit den Pfeilen das neue Schnellstartprofil und klicke auf „Profil aktivieren“.",
                    "Sent. Restart WoW for the first install or use /reload. Open /voxpad, use the arrows to select the new quick start profile and click Enable profile.") :
                    L.T("Übertragen. Starte WoW nach der Erstinstallation neu, sonst reicht /reload. Bestätige dein Profil pro Charakter. Mit /voxpad öffnest du die Auswahl.",
                    "Sent. Restart WoW after the first install or use /reload for changes. Confirm your profile per character. Use /voxpad to reopen the list.");
            }
            catch(Exception e)
            {
                Text("SendInfo").Foreground=warn;
                Text("SendInfo").Text=L.T("Übertragung fehlgeschlagen. ","Transfer failed. ")+e.Message;
            }
        }
        void BackToBook()
        {
            if(pendingWow==null) {CloseDialog();return;}
            pendingWow=null;
            if(quickConfig!=null)
            {
                quickConfig=null;quickFile=null;
                OpenPanel("QuickPanel");Btn("QuickNext").Focus();return;
            }
            OpenPanel("BookPanel"); RenderBook(true);
        }

        // Re-evaluate the exact on-disk export when a game session starts.
        // Never send the shared physical key for a form-specific voice command.
        void PrepareVoiceRoutes()
        {
            voiceRoutes.Clear();
            if(!game || !WowTransfer.ForWow(Config) || !Config.IsGameProfile) return;
            if(autoSession!=null)
            {
                foreach(var b in autoSession.Combined.Commands)
                {
                    Binding route;
                    voiceRoutes[b]=autoSession.Routes.TryGetValue(b,out route)?route:b;
                }
                return;
            }
            var plan=WowTransfer.Plan(Config,file);
            if(plan.Shared.Count==0) return;
            foreach(var b in plan.Shared) voiceRoutes[b]=null;
            try
            {
                if(plan.Matches(FindAddon()))
                    foreach(var r in plan.Rows.Where(r=>r.Voice!=null))
                        foreach(var b in r.Commands) voiceRoutes[b]=new Binding(b.Word,r.Voice);
            }
            catch(Exception e) {System.Diagnostics.Debug.WriteLine(e.Message);}
        }
        Outcome SendCommand(Binding b)
        {
            Binding output;
            if(!voiceRoutes.TryGetValue(b,out output)) output=autoSession==null?b:null;
            if(output==null) return Outcome.TransferRequired;
            return keys.Apply(output,clock.ElapsedMilliseconds,target.SendDown);
        }
    }
}
