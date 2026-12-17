using System;
using System.IO;
using System.Linq;
using System.Speech.Synthesis;
using System.Windows;
using System.Windows.Controls;

namespace VoxPad
{
    internal static partial class Pruefung
    {
        static Button[] SpellButtons(App ui)
        {
            return ui.Ui<StackPanel>("BookRows").Children.Cast<Button>().ToArray();
        }

        static void ChooseRow(App ui,string name)
        {
            SpellButtons(ui).Single(b=>((BookRow)b.Tag).Name==name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        static void TestSpells()
        {
            var application=new Application();
            OfflineFiles.Root=Path.Combine(Environment.CurrentDirectory,"Modell-Test");
            string dir=Path.Combine(Environment.CurrentDirectory,"book-"+Guid.NewGuid().ToString("N"));
            string pd=Path.Combine(dir,"Profiles","de");
            string mage=Path.Combine(pd,Guid.NewGuid().ToString("N")+".xml");
            string druid=Path.Combine(pd,Guid.NewGuid().ToString("N")+".xml");
            foreach(bool en in new[]{true,false})
            {
                L.English=en;
                Assert(WowSpell.All.Select(s=>s.Id).Distinct().Count()==WowSpell.All.Count,"Stable unique spell identifiers "+L.Code);
                foreach(var tab in WowClasses.All)
                {
                    var all=new Settings();
                    foreach(var s in WowSpell.All.Where(s=>s.Class==tab))
                    {
                        var b=new Binding(s.Word,"1"){Spell=s};
                        var error=all.Check(b,null);
                        if(error!=null) throw new Exception(s.Word+" "+error);
                        all.Commands.Add(b);
                    }
                    Assert(all.Phrases().Count==all.Commands.Count,"Valid spell commands "+tab+" "+L.Code+", total "+all.Commands.Count);
                    string sample=Path.Combine(dir,tab+"-"+L.Code+".xml");
                    all.Save(sample);
                    Assert(Settings.Read(sample).Commands.All(b=>b.Spell!=null && b.Spell.Class==tab && b.Word==b.Spell.Word),"Round trip spell identifiers "+tab+" "+L.Code);
                }
            }

            var settings=Settings.Default();
            string path=L.Profile(dir);
            settings.Save(path);
            var original=File.ReadAllBytes(path);
            var m=GameProfile.From(settings,"Test Mage","Wow",true);
            m.Commands.Single(b=>b.Key=="4").Word="Frostblitz";
            m.Save(mage);
            var d=GameProfile.From(settings,"Test Druid","Wow",false);
            d.Commands.Add(new Binding("Sternfeuer","4"));
            d.Commands.Add(new Binding("Verjüngung","5"));
            d.Save(druid);
            var savedDruid=File.ReadAllBytes(druid);
            var ui=new App(path);
            PickProfile(ui.Ui<ComboBox>("ProfileList"),"Test Mage");
            Capture(ui,"Book-main",1064,781);
            Click(ui,"Book");
            var list=SpellButtons(ui).Select(b=>(BookRow)b.Tag).ToList();
            Assert(list.Count==63 && list.Single(r=>r.Name=="Frostblitz").Key=="4" &&
                list.Single(r=>r.Name=="Feuerschlag").Command==null,"Mage template shows existing and free keys");
            Assert(!ui.Config.Phrases().ContainsKey("Feuerschlag") && ui.Config.Commands.Count==12,
                "Viewing templates adds nothing to the grammar");
            Capture(ui,"Book-de",1064,781);
            ChooseRow(ui,"Teleportieren: Dalaran");
            Assert(ui.Ui<TextBlock>("EditHint").Text.Contains("Stimmtraining"),"Names outside the dictionary show training guidance");
            ui.Ui<TextBox>("Input").Text="Reise";
            Assert(!ui.Ui<TextBlock>("EditHint").Text.Contains("Stimmtraining"),"Known short name clears training hint");
            Click(ui,"Cancel");
            var search=ui.Ui<TextBox>("BookSearch");
            var filter=ui.Ui<ComboBox>("BookFilter");
            var group=ui.Ui<ComboBox>("BookGroup");
            group.SelectedItem="Feuer";filter.SelectedIndex=1;search.Text="Fire Blast";
            Assert(SpellButtons(ui).Length==1,"Search by English name and combine group and status");
            ChooseRow(ui,"Feuerschlag");
            var keys=ui.Ui<ComboBox>("KeyList");
            var word=ui.Ui<TextBox>("Input");
            Assert(word.Text=="Feuerschlag" && keys.SelectedIndex<0 && ui.Ui<TextBlock>("KeyEmpty").Visibility==Visibility.Visible,
                "No default hotkey on new template entries");
            Capture(ui,"Book-free",1064,781);
            Click(ui,"Save");
            Assert(ui.Ui<TextBlock>("Error").Text!="" && ui.Config.Commands.Count==12,"Saving requires an explicit key");
            Click(ui,"Cancel");
            Assert(search.Text=="Fire Blast" && SpellButtons(ui).Length==1 && File.ReadAllBytes(path).SequenceEqual(original),"Cancel returns to filtered list without changes");
            ChooseRow(ui,"Feuerschlag");
            keys.SelectedItem="4";
            Assert(ui.Ui<TextBlock>("KeyUsed").Text.Contains("Frostblitz"),"Shared key preview identifies existing command");
            ui.Ui<CheckBox>("ModShift").IsChecked=true;
            Assert(ui.Ui<TextBlock>("KeyUsed").Visibility==Visibility.Collapsed,"Different modifier clears warning");
            Click(ui,"Save");
            Assert(SpellButtons(ui).Length==0 && ui.Config.Phrases()["Feuerschlag"].Key=="Shift+4" &&
                Settings.Read(mage).Commands.Last().Spell.Id=="Fire Blast","Assign full chord and leave the unassigned filter");
            var only=new Settings();
            only.Commands.Add(ui.Config.Commands.Last());
            using(var rec=new Listener(only,true))
                Assert(rec.Missing.Length==0,"Feuerschlag is available in the offline dictionary or as a compound");
            var mixed=Settings.Read(mage);
            var fantasy=new Binding("Testzauberkristalldrache","Ctrl+3");
            mixed.Commands.Add(fantasy);
            using(var synth=new SpeechSynthesizer())
            using(var rec=new Listener(mixed,true))
            {
                Assert(rec.Missing==fantasy.Word && !rec.CanHear(fantasy) && mixed.Commands.Count(rec.CanHear)==13,
                    "Unknown spell is excluded without muting the rest of the profile");
                synth.SelectVoiceByHints(VoiceGender.Female,VoiceAge.Adult,0,De);
                string recognized="";
                rec.Recognized+=h=>{ if(h.Command!=null) recognized+=h.Command.Key+" "; };
                rec.Rejected+=s=>Console.WriteLine("Rejected: "+s);
                Feed(rec,Pcm(synth,"Feuerschlag"),.65);
                Assert(recognized=="Shift+4 ","Spoken Feuerschlag triggers exactly its configured shortcut in a mixed profile");
                Feed(rec,Pcm(synth,"Frostblitz"),.65);
                Assert(recognized=="Shift+4 4 ","Spoken Frostblitz remains distinct from Feuerschlag");
            }
            filter.SelectedIndex=2;
            ChooseRow(ui,"Feuerschlag"); word.Text="Flamme";Click(ui,"Save");
            Assert(SpellButtons(ui).Length==1 && ui.Config.Phrases()["Flamme"].Key=="Shift+4" &&
                !ui.Config.Phrases().ContainsKey("Feuerschlag"),"Custom phrase stays linked to spell");
            Click(ui,"BookKeys");
            Assert(SpellButtons(ui).Length==13 && ui.BookText.Contains("Shift + 4\tFeuerschlag\tFlamme\tTippen") &&
                ui.BookText.Contains("W\t\tvorwärts\tHalten"),"Overview includes all commands and action types");
            Capture(ui,"Book-keys",1064,781);
            search.Text="shift4";
            Assert(SpellButtons(ui).Length==1 && !ui.BookText.Contains("Frostblitz"),"Filtered copy data includes only visible rows");
            ChooseRow(ui,"Feuerschlag");ui.Ui<CheckBox>("ModShift").IsChecked=false; Click(ui,"Save");
            Click(ui,"BookClear");filter.SelectedIndex=2;
            Assert(SpellButtons(ui).Length==2 && SpellButtons(ui).All(b=>((BookRow)b.Tag).Uses==2),"Duplicate chords remain visible together");
            Click(ui,"BookClose");
            ui.BeginListening(new Listener(ui.Config,true),delegate {});
            Click(ui,"Hotkeys");
            Assert(!ui.Ui<ComboBox>("BookProfile").IsEnabled && !ui.Ui<ComboBox>("BookClass").IsEnabled && SpellButtons(ui).All(b=>!b.IsHitTestVisible),
                "The overview remains available read-only during a listening session");
            ui.Stop();
            Assert(ui.Ui<ComboBox>("BookProfile").IsEnabled && SpellButtons(ui).All(b=>b.IsHitTestVisible),"Stopping restores editing in an open overview");
            Click(ui,"BookClose");
            Click(ui,"Book");
            PickProfile(ui.Ui<ComboBox>("BookProfile"),"Test Druid");
            Assert(ui.Config.ProfileName=="Test Druid" && SpellButtons(ui).Length==58 &&
                SpellButtons(ui).Count(b=>((BookRow)b.Tag).Command!=null)==2,"Profile picker switches class and matches older spellings");
            filter.SelectedIndex=2;
            Capture(ui,"Book-druid",1064,781);
            ChooseRow(ui,"Verjüngung");
            Assert(keys.SelectedItem.ToString()=="5","Selecting a known spell edits its current key");
            Click(ui,"Cancel");Click(ui,"BookKeys");
            Assert(ui.BookText.Contains("Verjüngung") && !ui.BookText.Contains("Flamme") && File.ReadAllBytes(druid).SequenceEqual(savedDruid),
                "Separate game profiles and unchanged existing file");
            Click(ui,"BookClose");
            var reloaded=new App(path);
            Click(reloaded,"Hotkeys");
            PickProfile(reloaded.Ui<ComboBox>("BookProfile"),"Test Mage");
            Assert(reloaded.BookText.Contains("Feuerschlag\tFlamme"),"Binding survives app restart");
            var copy=GameProfile.From(reloaded.Config,"Example","Wow",true);
            Assert(copy.Commands.Last().Spell.Id=="Fire Blast","Copy profile keeps spell metadata");
            string archive=Path.Combine(dir,"data.zip");
            var backup=Backup.Capture(dir);backup.Defaults("de",false);backup.Save(archive);
            string restored=Path.Combine(dir,"restore");
            Backup.Load(archive).Restore(restored,false);
            var fromBackup=Settings.Read(Path.Combine(restored,"Profiles","de",Path.GetFileName(mage)));
            Assert(fromBackup.Commands.Last().Word=="Flamme" && fromBackup.Commands.Last().Spell.Id=="Fire Blast",
                "Full backup restores spell names and custom phrases");
            reloaded.Ui<ComboBox>("BookClass").SelectedItem="Magier";ChooseRow(reloaded,"Feuerschlag");Click(reloaded,"Remove");Click(reloaded,"Remove");
            Assert(!reloaded.Config.Phrases().ContainsKey("Flamme") &&
                SpellButtons(reloaded).Any(b=>((BookRow)b.Tag).Name=="Feuerschlag" && ((BookRow)b.Tag).Command==null),
                "Removing a binding frees its spell without removing the template");
            Click(reloaded,"BookClose");
            reloaded.Ui<ComboBox>("Locale").SelectedIndex=1;
            var input=reloaded.Ui<ComboBox>("Device");
            input.ItemsSource=new[]{"USB Microphone"}; input.SelectedIndex=0;
            Click(reloaded,"Book");reloaded.Ui<ComboBox>("BookClass").SelectedItem="Druid";
            reloaded.Ui<ComboBox>("BookGroup").SelectedItem="Restoration";
            Capture(reloaded,"Book-en",1064,781);
            ChooseRow(reloaded,"Nature's Swiftness");
            Assert(reloaded.Ui<TextBox>("Input").Text=="Natures Swiftness","Punctuation removed for English voice input");
            Click(reloaded,"Cancel");Click(reloaded,"BookClose");
            Assert(File.ReadAllBytes(path).SequenceEqual(original),"Default profile was never rewritten");
            application.Shutdown();
        }
    }
}
