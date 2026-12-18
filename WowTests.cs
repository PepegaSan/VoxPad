using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace VoxPad
{
    internal static partial class Pruefung
    {
        static void TestWow()
        {
            L.English=false;
            var app=new Application();
            var root=Path.Combine(Environment.CurrentDirectory,"wow-"+Guid.NewGuid().ToString("N"));
            OfflineFiles.Root=Path.Combine(Environment.CurrentDirectory,"Modell-Test");
            string addon=Path.Combine(root,"VoxPad");
            Directory.CreateDirectory(addon);
            foreach(string name in new[]{"Bindings.lua","VoxPad.toc","VoxPad.lua"})
                File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"addon","VoxPad",name),Path.Combine(addon,name));
            string data=Path.Combine(addon,"Bindings.lua");
            var d=new Settings {ProfileName="Test Druide",Program="Wow"};
            d.Commands.AddRange(new[]{new Binding("Zorn","1"),new Binding("Klaue","1"),new Binding("Zermalmen","1"),
                new Binding("Verjüngung","Shift+5"),new Binding("Heilende","7"),new Binding("vorwärts","W",-1),
                new Binding("Karte","M"),new Binding("zwei","2"),new Binding("Bärengestalt","F5")});
            var m=new Settings {ProfileName="Test Mage",Program="Wow"};
            m.Commands.Add(new Binding("Frostblitz","4"));
            m.Commands.Add(new Binding("Feuer","Ctrl+Shift+Alt+T"){Spell=WowSpell.All.Single(s=>s.Id=="Fire Blast")});
            var pd=Path.Combine(root,"Profiles","de");
            var df=Path.Combine(pd,new string('d',32)+".xml");
            var mf=Path.Combine(pd,new string('a',32)+".xml");
            d.Save(df); m.Save(mf);
            var plan=WowTransfer.Plan(d,df);
            Assert(plan.CanSend && plan.Rows.Count==5 && plan.Skipped.Count==4,"Only linked spells exported");
            Assert(plan.Shared.Count==3 && plan.Rows.Take(3).Select(r=>r.Voice).Distinct().Count()==3 &&
                plan.Rows.Take(3).All(r=>Keyboard.Valid(r.Voice) && !d.Commands.Any(b=>b.Key==r.Voice)),"Different voice keys per form, no collisions");
            Assert(plan.Rows[0].Form=="balance" && plan.Rows[1].Form=="cat" && plan.Rows[2].Form=="bear","Automatic Druid form defaults");
            Assert(WowTransfer.WowKey("Ctrl+Shift+Alt+Num 1")=="ALT-CTRL-SHIFT-NUMPAD1" &&
                WowTransfer.WowKey("Bild auf")=="PAGEUP" && WowTransfer.WowKey("Win+T")==null,"WoW shortcut spelling");
            var bad=GameProfile.From(d,"Conflicts","Wow",true);
            bad.Commands.Add(new Binding("Mondfeuer","1"));
            Assert(!WowTransfer.Plan(bad,df).CanSend,"Overlapping form blocked");
            bad.Commands.RemoveAt(bad.Commands.Count-1);bad.Commands.Add(new Binding("Frostblitz","4"));
            Assert(!WowTransfer.Plan(bad,df).CanSend,"No mixed class exports");
            bad.Commands.RemoveAt(bad.Commands.Count-1);bad.Commands[0].Duration=-1;
            Assert(!WowTransfer.Plan(bad,df).CanSend,"Held spell cannot be exported");
            var mage=WowTransfer.Plan(m,mf);
            mage.Write(addon);
            Assert(mage.Matches(addon) && !plan.Matches(addon),"Independent profile identity");
            var ui=new App(L.Profile(root)) { wowDirectory=addon };
            PickProfile(ui.Ui<ComboBox>("ProfileList"),d.ProfileName);
            Click(ui,"Hotkeys");
            Assert(ui.Ui<Button>("BookSend").Visibility==Visibility.Visible,"Transfer available for Wow.exe");
            Click(ui,"BookSend");
            Assert(ui.Ui<Button>("SendNow").IsEnabled && ui.Ui<TextBlock>("SendSkipped").Text.Contains("Heilende"),"Unlinked spoken aliases shown separately");
            Capture(ui,"Transfer-de",1064,781);
            Click(ui,"SendBack");
            var alias=SpellButtons(ui).Single(b=>((BookRow)b.Tag).Command.Word=="Heilende");
            alias.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ui.Ui<ComboBox>("SpellPick").SelectedItem="Heilende Berührung";
            ui.Ui<ComboBox>("FormPick").SelectedIndex=Array.IndexOf(WowForms.Codes,"caster");
            Capture(ui,"Link-de",1064,781);
            Click(ui,"Save");
            var loaded=Settings.Read(df);
            var healing=loaded.Commands.Single(b=>b.Word=="Heilende");
            Assert(healing.Key=="7" && healing.Spell.Id=="Healing Touch" && healing.WowForm=="caster","Manual spell link preserves voice command and key");
            var clone=GameProfile.From(loaded,"Copy","Wow",true);
            Assert(clone.Commands[4].WowForm=="caster" && clone.Commands[4].Spell==healing.Spell,"Profile copies retain form settings");
            Click(ui,"BookSend");Click(ui,"SendNow");
            var fresh=WowTransfer.Plan(loaded,df);
            Assert(!ui.Ui<Button>("SendNow").IsEnabled && fresh.Matches(addon) && mage.Matches(addon),"One-click transfer preserves Mage and Druid");
            Assert(!File.ReadAllText(data).Contains("Heilende\t") && !File.ReadAllText(data).Contains("vorwärts") &&
                !File.ReadAllText(data).Contains("Mikrofon"),"No training, devices or voice aliases in the export");
            File.Copy(data,Path.Combine(Environment.CurrentDirectory,"TestWowData.lua"),true);
            Click(ui,"SendBack");Click(ui,"BookClose");
            var game=new TestTarget {Program="Wow",Title="WoW (simulation)"};
            var current=new Listener(ui.Config,true);
            ui.BeginListening(current,delegate{},game);
            foreach(var r in fresh.Rows.Take(3))
            {
                FeedTestCommand(ui,r.Commands.First().Word);
                Assert(game.Log.Count==6 && game.Log.Contains("+"+Keyboard.MainKey(r.Voice)) && !game.Log.Contains("+1") && game.Down.Count==0,
                    "One simultaneous voice chord only for "+r.Spell.Name+" "+String.Join(",",game.Log));
                game.Log.Clear();
            }
            FeedTestCommand(ui,"Verjüngung");
            Assert(String.Join(",",game.Log)=="+Shift,+5,-5,-Shift","Single binding keeps its own key");
            ui.Stop();game.Log.Clear();
            ui.Config.Commands.First(b=>b.Word=="Verjüngung").Key="Shift+6";
            ui.BeginListening(new Listener(ui.Config,true),delegate{},game);
            FeedTestCommand(ui,"Klaue");
            Assert(!game.Log.Any() && ui.Ui<TextBlock>("Result").Text.Contains("gesperrt"),"Stale shared assignment blocked");
            ui.Stop();
            ui.Config.Commands.First(b=>b.Word=="Verjüngung").Key="Shift+5";
            TestAutomatic(ui,root,df,mf,m,addon,game);
            var stronger=GameProfile.From(loaded,"Name ]==] |cffff1111\n bad","Wow",true);
            var safe=WowTransfer.Plan(stronger,df);safe.Write(addon);
            Assert(safe.Matches(addon) && !safe.Name.Contains("]") && !safe.Name.Contains("|"),"Cannot escape Lua data or inject chat formatting");
            File.WriteAllText(data,"unexpected user changes");
            bool rejected=false;
            try {mage.Write(addon);} catch(InvalidDataException){rejected=true;}
            Assert(rejected && File.ReadAllText(data)=="unexpected user changes","Unrecognized add-on file never overwritten");
            PickProfile(ui.Ui<ComboBox>("ProfileList"),"Standard");Click(ui,"Hotkeys");
            Assert(ui.Ui<Button>("BookSend").Visibility==Visibility.Collapsed,"No exports from default profile");
            TestStarfireRoutes(Path.Combine(root,"starfire"));
            app.Shutdown();
        }
        static void TestStarfireRoutes(string root)
        {
            string dir=Path.Combine(root,"Profiles","de");
            Directory.CreateDirectory(dir);
            var old=new Settings {ProfileName="Old",Program="Wow"};
            old.Commands.Add(new Binding("Sternfeuer","4"));
            old.Commands.Add(new Binding("Heilende","7"){Spell=WowSpell.All.Single(s=>s.Id=="Healing Touch")});
            var quick=QuickStart.Create(old,"Quick",WowSpell.All.Where(s=>s.Id=="Starfire" || s.Id=="Moonfire"),new Binding[0]);
            string first=Path.Combine(dir,new string('1',32)+".xml");
            string second=Path.Combine(dir,new string('2',32)+".xml");
            quick.Save(first);old.Save(second);
            var files=new[]{new GameProfile{FileName=first,Program="Wow"},new GameProfile{FileName=second,Program="Wow"}};
            var group=WowAuto.Group(files,quick,first,true);
            var stars=group.Rows.Where(r=>r.Spell.Id=="Starfire").ToArray();
            var match=group.Combined.Commands.Single(b=>WowSpell.IsStarfire(b));
            Assert(group.CanSend && stars.Length==2 && stars[0].Voice==stars[1].Voice &&
                stars[1].Key=="4" && stars.All(r=>r.Form=="balance"),"Starfire shares one voice shortcut, preserving the manual 4 and forms");
            Assert(match.Word=="Sternenfeuer" && group.Routes[match].Key==stars[0].Voice &&
                group.Combined.Commands.Count==3,"Only one Starfire path in the combined Vosk vocabulary");
            Assert(WowAuto.Group(files.Reverse(),old,second,true).Lines().SequenceEqual(group.Lines()),
                "Both Druid profile selections produce the same export");
            var windows=GameProfile.From(old,old.ProfileName,"Wow",true);
            windows.WindowsEngine=true;
            var windowsGroup=WowAuto.Group(files,windows,second,true);
            Assert(windowsGroup.Lines().SequenceEqual(group.Lines()) && windowsGroup.Combined.Commands.Count==4 &&
                windowsGroup.Routes[windows.Commands[0]].Key==stars[0].Voice,"Windows can use both spellings with the same transfer");
            var custom=GameProfile.From(old,old.ProfileName,"Wow",true);
            custom.Commands[0].Spell=WowSpell.All.Single(s=>s.Id=="Wrath");
            var distinct=WowAuto.Group(files,custom,second,true);
            Assert(distinct.CanSend && distinct.Rows.Select(r=>r.Voice).Distinct().Count()==4 &&
                group.Rows.Last().Voice==distinct.Rows.Last().Voice,"Respect a custom spell and keep following shortcuts stable");
            custom.Commands[0].Spell=null;
            custom.Commands.Add(new Binding("Sternenfeuer","5"));
            Assert(WowAuto.Group(files,custom,second,true).Rows.Select(r=>r.Voice).Distinct().Count()==4,
                "Keep two explicitly different commands in the same profile separate");
            Assert(Settings.Read(second).Commands[0].Word=="Sternfeuer" && old.Commands[0].Key=="4",
                "Grouping does not edit the saved profile or the caller");
            var data=WowInstall.Install(CreateStarfireGame(root));
            group.Write(data);
            Assert(group.Matches(data) && !distinct.Matches(data),"Starfire transfer checked before starting game mode");
            File.WriteAllText(Path.Combine(dir,"selected.txt"),Path.GetFileNameWithoutExtension(first));
            File.WriteAllText(Path.Combine(root,"wow-auto-de.txt"),"on");
            var ui=new App(L.Profile(root)){wowDirectory=data};
            ui.OpenPreferredWowTest();
            Assert(ui.Config.ProfileName=="Quick" && ui.PrepareListening(false)==ui.Config &&
                ui.Ui<Button>("Train").IsEnabled,"Local update can open the preferred WoW profile without listening");
            var live=ui.PrepareListening(true);
            var target=new TestTarget {Program="Wow",Title="WoW (simulation)"};
            ui.BeginListening(new Listener(live,true),delegate{},target);
            FeedTestCommand(ui,"Sternenfeuer",live);
            Assert(target.Log.Count==6 && target.Log.Contains("+"+Keyboard.MainKey(stars[0].Voice)) &&
                target.Down.Count==0,"One shared Starfire chord and no stuck keys");
            ui.Stop();
            ui.View.Close();
        }

        static string CreateStarfireGame(string root)
        {
            var game=Path.Combine(root,"_forever_");
            Directory.CreateDirectory(game);
            File.WriteAllText(Path.Combine(game,"Wow.exe"),"Test fixture only");
            return game;
        }

        static void TestAutomatic(App ui,string root,string df,string mf,Settings m,string addon,TestTarget game)
        {
            string gameDir=Path.Combine(root,"_forever_");
            Directory.CreateDirectory(gameDir);
            File.WriteAllText(Path.Combine(gameDir,"Wow.exe"),"Test fixture only");
            string clean=WowInstall.Install(gameDir);
            string content=Path.Combine(clean,"Bindings.lua");
            Assert(File.Exists(Path.Combine(clean,"VoxPad.toc")) && WowTransfer.Read(content).Length==0,"Embedded installer creates an empty add-on");
            File.Copy(Path.Combine(addon,"Bindings.lua"),content,true);
            var old=File.ReadAllText(content);
            WowInstall.Install(gameDir);
            Assert(File.ReadAllText(content)==old,"Reinstallation keeps all character assignments");
            File.AppendAllText(Path.Combine(clean,"VoxPad.lua"),"-- custom");
            bool conflict=false;
            try {WowInstall.Install(gameDir);} catch(InvalidDataException){conflict=true;}
            Assert(conflict && File.ReadAllText(content)==old,"Custom installations not overwritten");
            conflict=false;
            try {WowInstall.Install(root);} catch(InvalidDataException){conflict=true;}
            Assert(conflict,"Install restricted to WoW Forever");
            m.Commands.AddRange(new[]{new Binding("vorwärts","W",-1),new Binding("eins","1"),new Binding("acht","8")});
            m.Save(mf);
            var ps=new[]{new GameProfile{FileName=mf,Program="Wow"},new GameProfile{FileName=df,Program="Wow"}};
            var auto=WowAuto.Group(ps,ui.Config,df,true);
            Assert(auto.CanSend && auto.Parts.Length==2 && auto.Rows.Count==11,"Profiles merged only for the live vocabulary");
            Assert(auto.Combined.Commands.Count(b=>b.Word=="vorwärts")==1 && auto.Skipped.Any(w=>w.Contains("Karte")),"Only identical common shortcuts pass directly");
            Assert(auto.Rows.All(r=>r.Voice!=null) && auto.Rows.Select(r=>r.Voice).Distinct().Count()==11,"Dedicated shortcuts for spells and character-only digits");
            Assert(WowAuto.Group(ps.Reverse(),m,mf,true).Lines().SequenceEqual(auto.Lines()),"Same shortcuts regardless of application selection");
            var copy=GameProfile.From(ui.Config,"Other","Wow",true);
            copy.Commands.Add(new Binding("Frostblitz","2"){Spell=WowSpell.All.Single(s=>s.Id=="Moonfire")});
            var same=WowAuto.Group(ps,copy,df,true);
            Assert(same.CanSend && same.Rows.Where(r=>r.Commands.Any(b=>b.Word=="Frostblitz")).Select(r=>r.Voice).Distinct().Count()==1,"One shared word can mean two different spells");
            copy.Commands.Add(new Binding("Mond","2"){Spell=WowSpell.All.Single(s=>s.Id=="Moonfire")});
            Assert(!WowAuto.Group(ps,copy,df,true).CanSend,"No ambiguous alias can leak between characters");
            var toc=Path.Combine(addon,"VoxPad.toc");
            var saved=File.ReadAllText(toc);
            File.WriteAllText(toc,saved.Replace("## X-VoxPad-Auto: 1",""));
            conflict=false;
            try{auto.Write(addon);}catch(InvalidDataException){conflict=true;}
            Assert(conflict && File.ReadAllText(Path.Combine(addon,"Bindings.lua"))==old,"Old add-on blocked before export");
            File.WriteAllText(toc,saved);
            Click(ui,"Hotkeys");Click(ui,"BookSend");
            var box=ui.Ui<CheckBox>("SendAuto");
            box.IsChecked=true;box.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Assert(ui.Ui<Button>("SendNow").IsEnabled && ui.Ui<TextBlock>("SendProfile").Text.Contains("2 Profile"),"Auto transfer preview in UI");
            Capture(ui,"Auto-de",1064,781);
            Click(ui,"SendNow");
            Assert(auto.Matches(addon) && ui.Ui<Border>("WowBanner").Visibility==Visibility.Visible,"Auto mode only after sending");
            File.Copy(Path.Combine(addon,"Bindings.lua"),Path.Combine(Environment.CurrentDirectory,"TestWowAuto.lua"),true);
            Click(ui,"SendBack");Click(ui,"BookClose");
            Capture(ui,"Auto-main-de",1064,781);
            Assert(ui.PrepareListening(false)==ui.Config && !ui.Config.Commands.Any(b=>b.Word=="Frostblitz"),"Test mode and editor keep the selected profile");
            var live=ui.PrepareListening(true);
            Assert(live.Phrases().ContainsKey("Frostblitz") && live.Phrases().ContainsKey("Zorn") && live.Phrases().ContainsKey("vorwärts"),"Both vocabularies available without selecting another character");
            ui.BeginListening(new Listener(live,true),delegate{},game);
            foreach(var word in new[]{"Zorn","Frostblitz","eins"})
            {
                var match=auto.Rows.Single(r=>r.Commands.Any(b=>b.Word==word));
                FeedTestCommand(ui,word,live);
                Assert(game.Log.Count==6 && game.Log.Contains("+"+Keyboard.MainKey(match.Voice)) && !game.Log.Contains("+"+match.Key) && game.Down.Count==0,"One unique chord for "+word);
                game.Log.Clear();
            }
            FeedTestCommand(ui,"vorwärts",live);FeedTestCommand(ui,"vorwärts",live);
            Assert(String.Join(",",game.Log)=="+W,-W","Common held key still works");
            game.Log.Clear();ui.Stop();
            var changed=m.Commands[0];
            changed.Key="3";m.Save(mf);
            conflict=false;
            try{ui.PrepareListening(true);} catch(InvalidDataException){conflict=true;}
            Assert(conflict,"A stale profile blocks the combined game session");
            changed.Key="4";m.Save(mf);
            Click(ui,"Hotkeys");Click(ui,"BookSend");
            Assert(box.IsChecked==true,"Automatic selection remembered");
            box.IsChecked=false;box.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));Click(ui,"SendNow");
            Assert(WowTransfer.Plan(m,mf).Matches(addon) && WowTransfer.Plan(ui.Config,df).Matches(addon) && ui.PrepareListening(true)==ui.Config,
                "Switching back restores individual exports");
            Click(ui,"SendBack");Click(ui,"BookClose");
        }
        static void FeedTestCommand(App ui,string word,Settings config=null)
        {
            var field=typeof(App).GetField("canSend",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            field.SetValue(ui,true);
            ui.ProcessWord(new Heard {Command=(config??ui.Config).Phrases()[word],Confidence=1});
            Pump(165);
        }
    }
}
