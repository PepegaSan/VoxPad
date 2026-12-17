using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace VoxPad
{
    internal static partial class Pruefung
    {
        static RadioButton ClassTab(App ui,BookTab tab)
        {
            return ui.Ui<Grid>("QuickClasses").Children.Cast<RadioButton>().Single(b=>(BookTab)b.Tag==tab);
        }

        static void TestClassCatalog(string root,string addon)
        {
            var file=Path.Combine(addon,"Bindings.lua");
            var profiles=new System.Collections.Generic.List<GameProfile>();
            var samples=new[]{"Frostbolt","Wrath","Charge","Holy Light","Arcane Shot","Sinister Strike","Power Word: Shield","Lightning Bolt","Shadow Bolt"};
            var counts=new[]{63,58,46,50,64,40,56,54,56};
            var controls=Settings.Default().Commands.Where(b=>b.Duration==-1 || b.Key=="Leertaste" || b.Key=="M");
            var snapshot=new Settings();
            Assert(WowClasses.All.Length==9 && WowClasses.LocalOrder().Distinct().Count()==9,"Nine choices "+L.Code);
            bool mixed=false;
            try {QuickStart.Create(new Settings(),"Mixed",WowSpell.All.Where(s=>s.English=="Cure Poison"),controls);}
            catch(InvalidDataException){mixed=true;}
            Assert(mixed,"Duplicate spell names across classes cannot form a mixed profile "+L.Code);
            var poison=WowSpell.All.Single(s=>s.Class==BookTab.Shaman && s.English=="Cure Poison");
            Assert(WowSpell.MatchNew(poison.Word,BookTab.Shaman)==poison && WowSpell.MatchNew(poison.Word,null)==null &&
                WowSpell.Match(new Binding(poison.Word,"1")).Druid,"A shared name resolves by class while legacy names retain their mapping "+L.Code);
            foreach(var tab in WowClasses.All)
            {
                var name=WowClasses.Label(tab);
                var entries=WowSpell.All.Where(s=>s.Class==tab).ToArray();
                var cfg=QuickStart.Create(new Settings(),name,entries,controls);
                Assert(entries.Length==counts[(int)tab] && cfg.Commands.Count==entries.Length+6,"Complete "+name+" command list "+L.Code);
                var path=Path.Combine(root,Guid.NewGuid().ToString("N")+".xml");
                cfg.Save(path);
                profiles.Add(new GameProfile{Name=name,FileName=path,Program="Wow"});
                var saved=Settings.Read(path);
                var transfer=WowTransfer.Plan(saved,path);
                Assert(transfer.CanSend && transfer.Class==tab.ToString().ToUpperInvariant() && transfer.Rows.Count==entries.Length &&
                    transfer.Rows.All(r=>r.VoiceOnly && r.Spell.Class==tab) && transfer.Rows.Select(r=>r.Voice).Distinct().Count()==entries.Length,
                    "Single class transfer "+name+" "+L.Code);
                transfer.Write(addon);
                Assert(transfer.Matches(addon),"On-disk transfer matches "+name+" "+L.Code);
                foreach(bool prefix in new[]{false,true})
                {
                    saved.Prefix=prefix;
                    using(var rec=new Listener(saved,true))
                        Assert(rec.Missing.Length==0 && saved.Commands.All(rec.CanHear),"Offline words "+name+" "+L.Code+" "+prefix+" "+rec.Missing);
                }
                Assert(entries.All(s=>QuickStart.Phrase(s,true)==s.Word),"Windows speech keeps original words "+name);
                snapshot=cfg;
            }
            Assert(WowTransfer.Read(file).Length==WowSpell.All.Count,"All nine complete profiles coexist "+L.Code);
            File.Copy(file,Path.Combine(Environment.CurrentDirectory,"Classes-"+L.Code+".lua"),true);
            Assert(!WowAuto.Group(profiles,snapshot,profiles.Last().FileName,true).CanSend,"No shortcut reuse across an oversized auto group");
            var manual=WowAuto.Group(profiles,snapshot,profiles.Last().FileName,false);
            Assert(manual.CanSend && manual.Parts.Length==9 && manual.Rows.Count==WowSpell.All.Count,"All classes available with manual switching "+L.Code);
            foreach(var p in profiles)
            {
                var cfg=Settings.Read(p.FileName);
                cfg.Commands.RemoveAll(b=>b.Spell!=null && !samples.Contains(b.Spell.English));
                cfg.Save(p.FileName);
                snapshot=cfg;
            }
            var automatic=WowAuto.Group(profiles,snapshot,profiles.Last().FileName,true);
            Assert(automatic.CanSend && automatic.Parts.Length==9 && automatic.Rows.Count==9 &&
                automatic.Rows.Select(r=>r.Voice).Distinct().Count()==9 && automatic.Combined.Commands.Count==15,
                "Nine distinct active shortcuts in one group "+L.Code);
            automatic.Write(addon);
            Assert(automatic.Matches(addon),"Nine-class group round trip "+L.Code);
            File.Copy(file,Path.Combine(Environment.CurrentDirectory,"Nine-"+L.Code+".lua"),true);
            var manifest=Path.Combine(addon,"VoxPad.toc");
            File.WriteAllLines(manifest,File.ReadAllLines(manifest).Where(l=>!l.StartsWith("## X-VoxPad-Classes:")));
            bool blocked=false;
            try {automatic.Write(addon);} catch(InvalidDataException){blocked=true;}
            Assert(blocked && WowTransfer.Read(file).Length==9,"Previous add-on cannot accept new classes "+L.Code);
            File.WriteAllBytes(manifest,WowInstall.Embedded("VoxPad.toc"));
            File.WriteAllBytes(file,WowInstall.Embedded("Bindings.lua"));
        }

        static void TestQuick()
        {
            var application=new Application();
            OfflineFiles.Root=Path.Combine(Environment.CurrentDirectory,"Modell-Test");
            var root=Path.Combine(Environment.CurrentDirectory,"wow-quick-"+Guid.NewGuid().ToString("N"));
            var game=Path.Combine(root,"_forever_");
            Directory.CreateDirectory(game);
            File.WriteAllText(Path.Combine(game,"Wow.exe"),"Mock");
            string addon=WowInstall.Install(game);
            string data=Path.Combine(addon,"Bindings.lua");
            foreach(bool en in new[]{true,false})
            {
                L.English=en;
                TestClassCatalog(root,addon);
                var all=WowSpell.All.Where(s=>s.Druid || s.Class==BookTab.Mage).ToList();
                var candidate=new Settings();
                foreach(var s in all) candidate.Commands.Add(new Binding(QuickStart.Phrase(s,false),"1"){Spell=s});
                Assert(candidate.Phrases().Count==121,"Distinct quick start phrases "+L.Code);
                foreach(bool prefix in new[]{false,true})
                {
                    candidate.Prefix=prefix;
                    using(var rec=new Listener(candidate,true))
                        Assert(rec.Missing.Length==0,"All quick start phrases in the offline vocabulary "+L.Code+" "+prefix+" "+rec.Missing);
                }
                Assert(all.All(s=>QuickStart.Phrase(s,true)==s.Word),"Windows speech keeps original words "+L.Code);
                var cfg=new Settings();
                var controls=Settings.Default().Commands.Where(b=>b.Duration==-1 || b.Key=="Leertaste" || b.Key=="M");
                var m=QuickStart.Create(cfg,"Quick Mage",all.Where(s=>!s.Druid),controls);
                var d=QuickStart.Create(cfg,"Quick Druid",all.Where(s=>s.Druid),controls);
                var mf=Path.Combine(root,Guid.NewGuid().ToString("N")+".xml");
                var df=Path.Combine(root,Guid.NewGuid().ToString("N")+".xml");
                m.Save(mf);d.Save(df);
                var list=new[]{new GameProfile{Program="Wow",Name=m.ProfileName,FileName=mf},new GameProfile{Program="Wow",Name=d.ProfileName,FileName=df}};
                var both=WowAuto.Group(list,Settings.Read(df),df,true);
                Assert(both.CanSend && both.Rows.Count==121 && both.Rows.All(r=>r.VoiceOnly) && both.Rows.Select(r=>r.Voice).Distinct().Count()==121,"Both complete classes fit auto mode "+L.Code);
                Assert(both.Lines().All(l=>l.Split('\t')[3]=="-" && l.Split('\t')[4]!="-"),"No physical key or primary action assigned "+L.Code);
                Assert(both.Rows.All(r=>!Keyboard.Reserved(r.Voice) && Keyboard.Valid(r.Voice) && Keyboard.MainKey(r.Voice)!="F8" && !r.Voice.Contains("Win+")),"Avoid reserved keys "+L.Code);
                both.Write(addon);
                Assert(both.Matches(addon),"Automatic transfer roundtrip "+L.Code);
                File.Copy(data,Path.Combine(Environment.CurrentDirectory,"QuickAll-"+L.Code+".lua"),true);
                File.WriteAllBytes(data,WowInstall.Embedded("Bindings.lua"));
            }
            L.English=false;
            var rows=Path.Combine(root,"Profiles","de");
            var ui=new App(L.Profile(root)){wowDirectory=addon};
            Capture(ui,"Quick-main",1064,781);
            Click(ui,"Quick");
            var box=ui.Ui<StackPanel>("QuickRows");
            var next=ui.Ui<Button>("QuickNext");
            var search=ui.Ui<TextBox>("QuickSearch");
            Assert(box.Children.Count==63 && !next.IsEnabled,"Quick start opens directly on the class picker");
            foreach(var tab in WowClasses.LocalOrder())
            {
                var button=ClassTab(ui,tab);
                button.IsChecked=true;
                var count=WowSpell.All.Count(s=>s.Class==tab);
                Assert(box.Children.Count==count && box.Children.Cast<CheckBox>().All(b=>((WowSpell)b.Tag).Class==tab) &&
                    (string)button.Content==WowClasses.Label(tab),"Correct class picker "+tab);
                ((CheckBox)box.Children[0]).IsChecked=true;
                Click(ui,"QuickNext");
                Assert(ui.Ui<Button>("SendNow").IsEnabled && ui.Ui<TextBlock>("SendProfile").Text.Contains(WowClasses.Label(tab)) &&
                    ui.Ui<TextBlock>("SendProfile").Text.EndsWith("1 Belegung"),"Single spell review "+tab);
                Click(ui,"SendBack");
                Click(ui,"QuickAll");
                if(tab==BookTab.Shaman) Capture(ui,"Quick-shaman",1064,781);
                Click(ui,"QuickNext");
                Assert(ui.Ui<Button>("SendNow").IsEnabled && ui.Ui<TextBlock>("SendProfile").Text.EndsWith(count+" Belegungen"),"Full class review "+tab);
                Click(ui,"SendBack");
            }
            ClassTab(ui,BookTab.Mage).IsChecked=true;
            Assert(box.Children.Cast<CheckBox>().All(b=>b.IsChecked==true) && !Directory.Exists(rows),"Selection persists across classes without saving");
            Click(ui,"QuickNone");
            search.Text="Feuerschlag";
            Assert(box.Children.Count==1,"Quick search finds a single spell");
            var first=(CheckBox)box.Children[0];
            first.IsChecked=true;
            search.Clear();
            Assert(next.IsEnabled && box.Children.Cast<CheckBox>().Count(b=>b.IsChecked==true)==1,"Individual check survives search");
            Capture(ui,"Quick-de",1064,781);
            Click(ui,"QuickNext");
            Assert(ui.Ui<Button>("SendNow").IsEnabled && ui.Ui<TextBlock>("SendProfile").Text.Contains("1 Belegung"),"Direct transfer preview with a single spell");
            Click(ui,"SendBack");
            Assert(!Directory.Exists(rows) && WowTransfer.Read(data).Length==0 && next.IsEnabled,"Back preserves selection without writing");
            Click(ui,"QuickNone");
            Assert(!next.IsEnabled,"Clear selection disables transfer");
            Click(ui,"QuickAll");
            Assert(box.Children.Cast<CheckBox>().All(b=>b.IsChecked==true),"Select all 63 Mage spells");
            Click(ui,"QuickNext");
            Capture(ui,"Quick-transfer",1064,781);
            string toc=Path.Combine(addon,"VoxPad.toc");
            var manifest=File.ReadAllBytes(toc);
            File.WriteAllLines(toc,File.ReadAllLines(toc).Where(s=>!s.StartsWith("## X-VoxPad-Quick:")));
            Click(ui,"SendNow");
            Assert(Directory.GetFiles(rows,"*.xml").Length==0 && WowTransfer.Read(data).Length==0 && ui.Ui<Button>("SendNow").IsEnabled,
                "Failed transfer with an older add-on keeps the selection and leaves no new profile");
            File.WriteAllBytes(toc,manifest);
            Click(ui,"SendNow");
            var profile=Directory.GetFiles(rows,"*.xml").Single();
            var original=File.ReadAllText(profile);
            var saved=Settings.Read(profile);
            Assert(saved.Commands.Count(b=>b.VoiceOnly)==63 && saved.Commands.Count==69 && ui.Config.ProfileName==saved.ProfileName,"One new Mage profile with movement and jumping");
            Assert(WowTransfer.Read(data).Length==63 && WowTransfer.Plan(saved,profile).Matches(addon),"New profile sent and saved");
            Assert(ui.PrepareListening(true).Commands.Count==69,"Voice-only profile ready after transfer");
            File.Copy(data,Path.Combine(Environment.CurrentDirectory,"TestWowQuick.lua"),true);
            Click(ui,"SendBack");
            Assert(ui.Ui<Grid>("Page").IsEnabled,"Done returns to the main page");
            Capture(ui,"Quick-saved",1064,781);
            Click(ui,"Hotkeys");
            Assert(ui.Ui<TextBlock>("BookCount").Text.Contains("63 nur Sprache") && ui.Ui<TextBlock>("BookCount").Text.Contains("6 Tasten"),
                "Hotkey overview distinguishes physical controls from voice shortcuts");
            Click(ui,"BookClose");
            Click(ui,"Quick");ClassTab(ui,BookTab.Druid).IsChecked=true;
            Assert(box.Children.Count==58,"All Druid spells available");
            Click(ui,"QuickAll");Click(ui,"QuickNext");
            var automatic=ui.Ui<CheckBox>("SendAuto");
            automatic.IsChecked=true;automatic.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Click(ui,"SendNow");
            Assert(Directory.GetFiles(rows,"*.xml").Length==2 && File.ReadAllText(profile)==original,"Druid does not overwrite the Mage profile");
            var live=ui.PrepareListening(true);
            Assert(live.Commands.Count(b=>b.VoiceOnly)==121 && live.Commands.Count==127,"Both templates work in a combined session");
            Click(ui,"SendBack");Click(ui,"Quick");ClassTab(ui,BookTab.Druid).IsChecked=true;
            ((CheckBox)box.Children[0]).IsChecked=true;
            Click(ui,"QuickNext");Click(ui,"SendBack");Click(ui,"QuickCancel");
            Assert(Directory.GetFiles(rows,"*.xml").Length==2 && WowTransfer.Read(data).Length==121,"Cancellation leaves both saved profiles and active export intact");
            var transferred=File.ReadAllBytes(data);
            File.WriteAllBytes(data,WowInstall.Embedded("Bindings.lua"));
            bool blocked=false;
            try {ui.PrepareListening(true);} catch(InvalidDataException) {blocked=true;}
            Assert(blocked,"Missing group file prevents speech commands in game mode");
            File.WriteAllBytes(data,transferred);
            Click(ui,"Quick"); ClassTab(ui,BookTab.Hunter).IsChecked=true; Click(ui,"QuickAll"); Click(ui,"QuickNext");
            Assert(!ui.Ui<Button>("SendNow").IsEnabled && automatic.IsChecked==true && ui.Ui<TextBlock>("SendInfo").Text.Contains("Automatisch je Charakter"),
                "Full group blocks transfer with help on switching profiles");
            automatic.IsChecked=false;automatic.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Assert(ui.Ui<Button>("SendNow").IsEnabled,"Manual transfer can still add a full Hunter profile");
            Click(ui,"SendBack");Click(ui,"QuickCancel");
            ui.Ui<ComboBox>("Locale").SelectedIndex=1;
            Click(ui,"Quick");ClassTab(ui,BookTab.Druid).IsChecked=true;Click(ui,"QuickAll");
            Assert(((string)next.Content)=="Review transfer" && box.Children.Count==58,"English quick start ready");
            Capture(ui,"Quick-en",1064,781);
            Click(ui,"QuickNext");Click(ui,"SendNow");
            Assert(ui.Config.ProfileName=="Quick start · Druid" && WowTransfer.Read(data).Length==179,"English transfer preserves the German group");
            Click(ui,"SendBack");
            Click(ui,"Quick");ClassTab(ui,BookTab.Priest).IsChecked=true;
            search.Text="Power Word: Shield";
            Assert(box.Children.Count==1,"Search by English Priest spell name");
            ((CheckBox)box.Children[0]).IsChecked=true;
            Click(ui,"QuickNext");Click(ui,"SendNow");Click(ui,"SendBack");
            Assert(ui.Config.ProfileName=="Quick start · Priest" && ui.Config.Commands.Single(b=>b.VoiceOnly).Spell.Class==BookTab.Priest &&
                ui.PrepareListening(true).Commands.Any(b=>b.Word=="Power Word Shield"),"New class profile works immediately after transfer");
            Click(ui,"Book");
            var choice=ui.Ui<ComboBox>("BookClass");
            Assert(choice.Items.Count==9 && (string)choice.SelectedItem=="Priest","Templates open on the saved profile class");
            foreach(var tab in WowClasses.All)
            {
                choice.SelectedItem=WowClasses.Label(tab);
                Assert(SpellButtons(ui).Length==WowSpell.All.Count(s=>s.Class==tab),"English template class "+tab);
            }
            Click(ui,"BookClose");
            application.Shutdown();
        }
    }
}
