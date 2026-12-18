using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace VoxPad
{
    // One entry per usable ability, independent of rank and character level.
    // Keep the original identifiers for existing Mage and Druid profiles.
    internal sealed partial class WowSpell
    {
        internal readonly string Id, German, English, GermanGroup, EnglishGroup, Alternative;
        internal readonly BookTab Class;
        internal bool Druid {get {return Class==BookTab.Druid;}}
        internal string ClassId {get {return Class.ToString().ToUpperInvariant();}}
        readonly string voiceDe,voiceEn;
        internal string ShortPhrase {get {return L.English ? voiceEn : voiceDe;}}
        internal string Name { get {return L.T(German,English);} }
        internal string Group { get {return L.T(GermanGroup,EnglishGroup);} }
        readonly string deWord,enWord;
        internal string Word { get {return L.T(deWord,enWord);} }
        static string SpokenName(string title) { return Binding.Clean(Regex.Replace(title,@"[^\p{L} -]","")); }

        WowSpell(BookTab tab,string group,string groupEn,string de,string en,string alternative,string shortDe=null,string shortEn=null)
        {
            Class=tab; GermanGroup=group; EnglishGroup=groupEn;
            German=de; English=en; Alternative=alternative;
            Id=tab==BookTab.Mage || tab==BookTab.Druid ? en : ClassId+":"+en;
            voiceDe=shortDe; voiceEn=shortEn;
            deWord=SpokenName(de); enWord=SpokenName(en);
        }

        internal static readonly List<WowSpell> All=Build();
        static List<WowSpell> Build()
        {
            var list=new List<WowSpell>();
            // WoW Forever 1.60.1. Data references and scope are in README.md.
            Add(list,BookTab.Mage,"Feuer","Fire",
                "Feuerball|Fireball","Feuerschlag|Fire Blast","Flammenstoß|Flamestrike",
                "Feuerzauberschutz|Fire Ward","Versengen|Scorch","Pyroschlag|Pyroblast",
                "Druckwelle|Blast Wave","Frostfeuerblitz|Frostfire Bolt","Verbrennung|Combustion");
            Add(list,BookTab.Mage,"Frost","Frost",
                "Frostrüstung|Frost Armor","Frostblitz|Frostbolt","Frostnova|Frost Nova",
                "Blizzard|Blizzard|Schneesturm","Frostzauberschutz|Frost Ward","Kältekegel|Cone of Cold",
                "Eislanze|Ice Lance","Eisrüstung|Ice Armor","Eisbarriere|Ice Barrier",
                "Eisblock|Ice Block","Kälteeinbruch|Cold Snap");
            Add(list,BookTab.Mage,"Arkan","Arcane",
                "Arkane Intelligenz|Arcane Intellect","Arkane Geschosse|Arcane Missiles",
                "Verwandlung|Polymorph","Verwandlung (Schwein)|Polymorph (Pig)",
                "Verwandlung (Schildkröte)|Polymorph (Turtle)","Verwandlung: Kuh|Polymorph: Cow",
                "Magie dämpfen|Dampen Magic","Langsamer Fall|Slow Fall","Arkane Explosion|Arcane Explosion",
                "Magie verstärken|Amplify Magic","Geringen Fluch aufheben|Remove Lesser Curse",
                "Blinzeln|Blink","Hervorrufung|Evocation","Manaschild|Mana Shield","Gegenzauber|Counterspell",
                "Arkanschlag|Arcane Blast","Magische Rüstung|Mage Armor","Arkaner Zorn|Arcane Wrath",
                "Arkane Brillanz|Arcane Brilliance","Geistesgegenwart|Presence of Mind","Arkane Macht|Arcane Power");
            Add(list,BookTab.Mage,"Herbeizaubern","Conjuration",
                "Wasser herbeizaubern|Conjure Water","Essen herbeizaubern|Conjure Food",
                "Manaachat herbeizaubern|Conjure Mana Agate","Manajadestein herbeizaubern|Conjure Mana Jade",
                "Manacitrin herbeizaubern|Conjure Mana Citrine","Manarubin herbeizaubern|Conjure Mana Ruby");
            foreach(string city in new[]{"Darnassus","Ironforge","Orgrimmar","Stormwind","Thunder Bluff","Undercity","Dalaran"})
            {
                string local=city=="Ironforge"?"Eisenschmiede":city=="Stormwind"?"Sturmwind":
                    city=="Thunder Bluff"?"Donnerfels":city=="Undercity"?"Unterstadt":null;
                if(city!="Dalaran")
                    list.Add(new WowSpell(BookTab.Mage,"Portale","Portals","Portal: "+city,"Portal: "+city,local==null?null:"Portal "+local));
                list.Add(new WowSpell(BookTab.Mage,"Teleportation","Teleports","Teleportieren: "+city,"Teleport: "+city,local==null?null:"Teleportieren "+local));
            }
            Add(list,BookTab.Mage,"Allgemein","General","Schriftrolle verstehen|Comprehend Scroll","Studieren|Study","Schießen|Shoot");

            Add(list,BookTab.Druid,"Gleichgewicht","Balance",
                "Zorn|Wrath","Mondfeuer|Moonfire","Dornen|Thorns","Wucherwurzeln|Entangling Roots",
                "Griff der Natur|Nature's Grasp","Teleportieren: Moonglade|Teleport: Moonglade|Teleportieren Mondlichtung",
                "Feenfeuer|Faerie Fire","Winterschlaf|Hibernate","Sternenfeuer|Starfire|Sternfeuer",
                "Tier besänftigen|Soothe Animal","Insektenschwarm|Insect Swarm","Hurrikan|Hurricane",
                "Baumrinde|Barkskin");
            Add(list,BookTab.Druid,"Gestalten","Forms",
                "Bärengestalt|Bear Form","Terrorbärengestalt|Dire Bear Form","Katzengestalt|Cat Form",
                "Wassergestalt|Aquatic Form","Reisegestalt|Travel Form","Moonkingestalt|Moonkin Form|Mondkingestalt");
            Add(list,BookTab.Druid,"Bär","Bear",
                "Demoralisierendes Gebrüll|Demoralizing Roar","Knurren|Growl","Zermalmen|Maul",
                "Wutanfall|Enrage","Hieb|Bash","Prankenhieb|Swipe","Herausforderndes Gebrüll|Challenging Roar",
                "Aufschlitzen|Lacerate","Rasende Regeneration|Frenzied Regeneration",
                "Urtümlicher Biss|Primal Bite","Wilde Attacke|Feral Charge|Wilde Attacke Bär");
            Add(list,BookTab.Druid,"Katze","Cat",
                "Klaue|Claw","Schleichen|Prowl","Zerfetzen|Rip","Schreddern|Shred",
                "Wilder Biss|Ferocious Bite","Krallenhieb|Rake","Spurt|Dash","Ducken|Cower",
                "Verheeren|Ravage","Humanoide aufspüren|Track Humanoids","Anspringen|Pounce",
                "Wilde Attacke (Katze)|Feral Charge (Cat)","Machtverschiebung|Shifting Power");
            Add(list,BookTab.Druid,"Wiederherstellung","Restoration",
                "Heilende Berührung|Healing Touch","Mal der Wildnis|Mark of the Wild",
                "Verjüngung|Rejuvenation","Nachwachsen|Regrowth","Wiederbeleben|Revive",
                "Vergiftung heilen|Cure Poison","Wiedergeburt|Rebirth","Fluch aufheben|Remove Curse",
                "Vergiftung aufheben|Abolish Poison","Gelassenheit|Tranquility","Anregen|Innervate",
                "Gabe der Wildnis|Gift of the Wild","Wildwuchs|Wild Growth","Rasche Heilung|Swiftmend",
                "Schnelligkeit der Natur|Nature's Swiftness");
            AddClasses(list);
            return list;
        }

        static void Add(List<WowSpell> list,BookTab tab,string group,string groupEn,params string[] pairs)
        {
            foreach(var pair in pairs)
            {
                string[] s=pair.Split('|');
                list.Add(new WowSpell(tab,group,groupEn,s[0],s[1],s.Length>2?s[2]:null));
            }
        }

        // Match existing user commands by exact name or known spelling only. Never
        // change a profile, or interpret a number as a spell, just by opening the list.
        internal static WowSpell Match(Binding b)
        {
            if(b==null || b.KeyOnly) return null;
            if(b.Spell!=null) return b.Spell;
            // Older unlinked commands must keep their meaning after an upgrade.
            return All.FirstOrDefault(s=>(s.Druid || s.Class==BookTab.Mage) && s.Named(b.Word));
        }

        // The old German Druid binding and quick start use different names
        // for the same spell. Never infer an alias for a custom action.
        internal static bool IsStarfireName(string word)
        {
            return !L.English && (String.Equals(word,"Sternenfeuer",StringComparison.OrdinalIgnoreCase) ||
                                  String.Equals(word,"Sternfeuer",StringComparison.OrdinalIgnoreCase));
        }
        internal static bool IsStarfire(Binding b)
        {
            if(!IsStarfireName(b.Word)) return false;
            var spell=Match(b);
            return spell!=null && spell.Id=="Starfire";
        }
        internal static bool ExplicitStarfirePhrase(Binding b)
        {
            return b.Word.Equals("Stern Feuer",StringComparison.OrdinalIgnoreCase) ||
                   b.Word.Equals("Sternen Feuer",StringComparison.OrdinalIgnoreCase);
        }
        internal static string OtherStarfireName(Settings cfg,Binding b)
        {
            if(!IsStarfire(b) || !WowTransfer.ForWow(cfg) ||
               cfg.Commands.Any(x=>x!=b && (IsStarfireName(x.Word) || ExplicitStarfirePhrase(x)))) return null;
            return b.Word.Equals("Sternfeuer",StringComparison.OrdinalIgnoreCase) ? "Sternenfeuer" : "Sternfeuer";
        }
        internal bool Named(string word)
        {
            return Word.Equals(word,StringComparison.OrdinalIgnoreCase) ||
                (!L.English && String.Equals(Alternative,word,StringComparison.OrdinalIgnoreCase));
        }
        internal static WowSpell MatchNew(string word,BookTab? hint)
        {
            var matches=All.Where(s=>s.Named(word)).ToArray();
            return matches.Length==1 ? matches[0] : matches.FirstOrDefault(s=>s.Class==hint);
        }
    }
}
