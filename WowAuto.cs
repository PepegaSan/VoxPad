using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace VoxPad
{
    // An automatic group has one temporary speech vocabulary, never saved as a user
    // profile. The add-on resolves each shortcut against the approved character.
    internal static class WowAuto
    {
        static string Phrase(Binding b) {return Binding.Spoken(b.Word).ToUpperInvariant();}
        internal static IEnumerable<string> Keys(IEnumerable<Binding> commands)
        {
            var taken=new HashSet<string>(commands.Select(b=>b.Key));
            var held=new HashSet<string>(commands.Where(b=>b.Duration!=0).Select(b=>Keyboard.MainKey(b.Key)));
            var keys=new[]{"F1","F2","F3","F4","F5","F6","F7","F9","F10","F11","F12"}
                .Concat("1234567890ABCDEFGHIJKLMNOPQRSTUVWXYZ".Select(c=>c.ToString()));
            foreach(string prefix in new[]{"Ctrl+Shift+","Ctrl+Shift+Alt+","Ctrl+Alt+"})
                foreach(string key in keys)
                {
                    string chord=prefix+key;
                    if(!taken.Contains(chord) && !held.Contains(key) && WowTransfer.WowKey(chord)!=null)
                        yield return chord;
                }
            foreach(string key in new[]{"Pos 1","Ende","Bild auf","Bild ab"})
                if(!taken.Contains("Ctrl+Shift+"+key) && !held.Contains(key)) yield return "Ctrl+Shift+"+key;
        }
        internal static WowTransfer Group(IEnumerable<GameProfile> profiles,Settings current,string file,bool automatic)
        {
            var all=new List<WowTransfer>();
            var plan=new WowTransfer {Automatic=automatic};
            var configs=new Dictionary<WowTransfer,Settings>();
            var combined=plan.Combined=GameProfile.From(current,"WoW","Wow",false);
            foreach(var p in profiles.Where(p=>p.ForProgram("Wow")).OrderBy(p=>Path.GetFileName(p.FileName),StringComparer.Ordinal))
            {
                var cfg=p.FileName==file ? current : Settings.Read(p.FileName);
                if(!WowTransfer.ForWow(cfg) || !cfg.IsGameProfile) throw new InvalidDataException(p.Name);
                if(!cfg.Commands.Any(b=>WowSpell.Match(b)!=null))
                {
                    plan.Skipped.Add(p.Name+L.T(" (ohne Zauber)"," (no spells)"));
                    continue;
                }
                var part=WowTransfer.Plan(cfg,p.FileName);
                part.Automatic=automatic;
                all.Add(part);
                configs.Add(part,cfg);
                foreach(var error in part.Errors) plan.Errors.Add(part.Name+" · "+error);
                foreach(var row in part.Rows) row.Profile=part.Name;
                if(!automatic)
                {
                    plan.Shared.UnionWith(part.Shared);
                    plan.Skipped.AddRange(part.Skipped.Select(w=>part.Name+" · "+w));
                }
            }
            plan.Parts=all.ToArray();
            if(all.Count<(automatic?2:1))
                plan.Errors.Add(automatic ? L.T("Die Automatik braucht zwei WoW-Profile mit Zaubern.","Automatic switching needs two WoW profiles with spells.") :
                    L.T("Verknüpfe einen WoW-Zauber.","Link a WoW spell."));
            plan.Rows.AddRange(all.SelectMany(p=>p.Rows));
            if(!automatic || plan.Errors.Count>0) return plan;

            var common=new HashSet<Binding>();
            var allCommands=configs.Values.SelectMany(c=>c.Commands).ToArray();
            foreach(var group in allCommands.GroupBy(Phrase))
            {
                var first=group.First();
                if(group.Count()!=all.Count || !group.All(b=>WowSpell.Match(b)==null && b.Duration==first.Duration && b.Key==first.Key)) continue;
                common.UnionWith(group);
                combined.Commands.Add(first);
            }
            // Only ordinary action bar numbers can be relayed as character-specific
            // key-only actions. The add-on checks their actual WoW binding as well.
            foreach(var part in all)
            {
                foreach(var b in configs[part].Commands.Where(b=>!common.Contains(b) && WowSpell.Match(b)==null))
                {
                    if(b.Duration==0 && b.Key.Length==1 && "0123456789".Contains(b.Key) && !part.Rows.Any(r=>r.Spell!=null && r.Key==b.Key))
                    {
                        var row=part.Rows.FirstOrDefault(r=>r.Spell==null && r.Key==b.Key);
                        if(row==null)
                        {
                            row=new WowEntry {Key=b.Key,Form="any",Profile=part.Name};
                            part.Rows.Add(row);
                        }
                        row.Commands.Add(b);
                    }
                    else plan.Skipped.Add(part.Name+" · "+b.Word);
                }
            }
            plan.Rows=all.SelectMany(p=>p.Rows).ToList();
            var shortcuts=new Queue<string>(Keys(allCommands.Where(b=>!b.VoiceOnly)));
            var assigned=new Dictionary<string,string>();
            foreach(var row in plan.Rows)
            {
                var words=row.Commands.Select(Phrase).OrderBy(w=>w,StringComparer.Ordinal).ToArray();
                var used=words.Where(assigned.ContainsKey).ToArray();
                // Aliases for the same action must agree in all profiles. Otherwise
                // an alias specific to one profile would leak into another one.
                if(used.Length>0)
                {
                    var voice=assigned[used[0]];
                    if(used.Length!=words.Length || used.Any(w=>assigned[w]!=voice) || assigned.Count(kv=>kv.Value==voice)!=words.Length)
                        plan.Errors.Add(row.Profile+L.T(" · Mehrdeutiges Kürzel für "," · Conflicting aliases for ")+row.Title);
                    row.Voice=voice;
                    continue;
                }
                if(shortcuts.Count==0)
                {
                    plan.Errors.Add(L.T("Für alle Profile zusammen reichen die Sprachkombinationen nicht aus. Wähle weniger Zauber oder deaktiviere „Automatisch je Charakter“ und wähle das Profil in VoxPad und WoW selbst.",
                        "There are too few voice shortcuts for all profiles together. Select fewer spells or clear Auto-switch by character and choose your profile in both VoxPad and WoW."));
                    break;
                }
                row.Voice=shortcuts.Dequeue();
                foreach(var b in row.Commands)
                {
                    assigned.Add(Phrase(b),row.Voice);
                    combined.Commands.Add(b);
                    plan.Routes.Add(b,new Binding(b.Word,row.Voice));
                }
            }
            if(plan.Errors.Count==0) ShareStarfire(plan,allCommands);
            if(combined.Commands.Count>Settings.MaxCount) plan.Errors.Add(L.T("Höchstens 200 gemeinsame Sprachbefehle.","Use up to 200 commands in total."));
            return plan;
        }

        // Merge only after normal allocation. This keeps all unrelated
        // shortcuts stable, including those following the older spelling.
        static void ShareStarfire(WowTransfer plan,Binding[] allCommands)
        {
            var names=allCommands.Where(b=>WowSpell.IsStarfireName(b.Word)).ToArray();
            if(names.Select(Phrase).Distinct().Count()!=2 || !names.All(WowSpell.IsStarfire) ||
               allCommands.Any(WowSpell.ExplicitStarfirePhrase)) return;
            var rows=plan.Rows.Where(r=>r.Commands.Any(WowSpell.IsStarfire)).ToArray();
            if(rows.Any(r=>r.Commands.Count!=1) ||
               plan.Parts.Any(p=>p.Rows.Count(r=>r.Commands.Any(WowSpell.IsStarfire))>1)) return;
            var canonical=rows.First(r=>Phrase(r.Commands[0])=="STERNENFEUER");
            var shorter=plan.Combined.Commands.Single(b=>Phrase(b)=="STERNFEUER");
            foreach(var row in rows) row.Voice=canonical.Voice;
            // Vosk should hear one intent. Two nearly identical grammar
            // paths split the confidence and can both fall below the cutoff.
            if(plan.Combined.WindowsEngine) plan.Routes[shorter]=new Binding(shorter.Word,canonical.Voice);
            else
            {
                plan.Combined.Commands.Remove(shorter);
                plan.Routes.Remove(shorter);
            }
        }
    }

    internal sealed partial class App
    {
        WowTransfer autoSession;
        string AutoFile {get {return Path.Combine(dataDir,"wow-auto-"+L.Code+".txt");}}
        bool AutoPreference
        {
            get
            {
                if(!File.Exists(AutoFile)) return false;
                try {return File.ReadAllText(AutoFile).Trim()!="off";}
                catch(Exception) {return true;}
            }
        }
        bool AutomaticWow {get {return WowTransfer.ForWow(Config) && AutoPreference;}}
        void ShowWowMode()
        {
            Show("WowBanner",AutomaticWow);
        }
        void SaveAutoMode(bool enabled)
        {
            if(enabled!=AutoPreference)
            {
                var temp=AutoFile+"."+Guid.NewGuid().ToString("N")+".tmp";
                try
                {
                    File.WriteAllText(temp,enabled?"on":"off");
                    if(File.Exists(AutoFile)) File.Replace(temp,AutoFile,null);
                    else File.Move(temp,AutoFile);
                }
                finally {if(File.Exists(temp)) File.Delete(temp);}
            }
            ShowWowMode();
        }
        Settings ListeningConfig {get {return autoSession==null ? Config : autoSession.Combined;}}
        internal Settings PrepareListening(bool play)
        {
            autoSession=null;
            if(play && !AutomaticWow && Config.Commands.Any(b=>b.VoiceOnly))
            {
                var manual=WowTransfer.Plan(Config,file);
                if(!manual.CanSend || !manual.Matches(FindAddon()))
                    throw new InvalidDataException(L.T("Übertrage das Schnellstartprofil und bestätige es in WoW.",
                        "Send the quick start profile and confirm it in WoW."));
            }
            if(play && AutomaticWow)
            {
                var plan=WowAuto.Group(profiles,Config,file,true);
                if(!plan.CanSend || !plan.Matches(FindAddon()))
                    throw new InvalidDataException(L.T("WoW-Automatik gesperrt. Übertrage alle Profile erneut und bestätige sie nach /reload.",
                        "WoW auto mode blocked. Send all profiles again and confirm them after /reload."));
                autoSession=plan;
            }
            return ListeningConfig;
        }
    }
}
