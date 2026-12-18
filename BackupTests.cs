using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace VoxPad
{
    internal static partial class Pruefung
    {
        static void FinishBackup(Task operation)
        {
            var limit=DateTime.UtcNow.AddSeconds(12);
            while(!operation.IsCompleted && DateTime.UtcNow<limit) Pump(20);
            if(!operation.IsCompleted) throw new TimeoutException();
            operation.GetAwaiter().GetResult();
        }

        static string TreeHash(string root)
        {
            return String.Join("|",Directory.GetFiles(root,"*",SearchOption.AllDirectories)
                .Where(f=>!f.EndsWith(".zip")).OrderBy(f=>f).Select(f=>f.Substring(root.Length)+UpdateFiles.Hash(f)));
        }

        static void TestBackup()
        {
            var application=new Application();
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            string temp=Path.Combine(Environment.CurrentDirectory,"profile-"+Guid.NewGuid().ToString("N"));
            string root=Path.Combine(temp,"data");
            string profiles=Path.Combine(root,"Profiles","de");
            string enProfiles=Path.Combine(root,"Profiles","en");
            string druid=Guid.NewGuid().ToString("N"), mage=Guid.NewGuid().ToString("N");
            string zip=Path.Combine(temp,"VoxPad.zip");
            L.Set(root,false);
            var german=Settings.Default();
            german.Threshold=35;
            german.Device="USB Microphone";
            german.Save(L.Profile(root));
            var first=GameProfile.From(german,"Druide","ExampleGame",false);
            first.Commands.Add(new Binding("Verjüngung","Shift+4"));
            first.Save(Path.Combine(profiles,druid+".xml"));
            var second=GameProfile.From(german,"Magier","ExampleGame",false);
            second.Commands.Add(new Binding("Feuerball","Win+Ctrl+5",-1));
            second.Save(Path.Combine(profiles,mage+".xml"));
            File.WriteAllText(Path.Combine(profiles,"selected.txt"),mage+"\r\n");
            L.English=true;
            var english=Settings.Default();
            english.Commands.Add(new Binding("Tee","Alt+5",500)); // Only a collision with T in German.
            english.Save(L.Profile(root));
            GameProfile.From(english,"Druid","ExampleGame",true).Save(Path.Combine(enProfiles,druid+".xml"));
            foreach(bool en in new[]{true,false})
            foreach(bool prefix in new[]{true,false})
            {
                L.English=en;
                var samples=new WordPatterns {Prefix=prefix};
                string word=WordPatterns.Id(Settings.Default().Commands[3],prefix);
                var path=WordPatterns.Filename(root,prefix);
                for(int s=0;s<3;s++)
                    samples.Add(word,Enumerable.Range(0,WordSound.Min).Select(i=>Enumerable.Range(0,WordSound.Bands).Select(k=>k==0?1f:0f).ToArray()).ToArray());
                samples.AppendTo(path);samples.AppendTo(path);
            }
            File.WriteAllText(Path.Combine(root,"update-check.txt"),"off");
            new MicHistory(root).Add(MicEvent.AudioLost);
            var unrelated=Path.Combine(root,"private.txt");
            File.WriteAllText(unrelated,"unrelated");
            var ui=new App(L.Profile(root));
            var input=ui.Ui<ComboBox>("Device");
            input.ItemsSource=new[]{"USB Microphone"}; input.SelectedIndex=0;
            ui.Ui<TextBlock>("Signal").Text="Mikrofon bereit";
            Click(ui,"BackupMenu");
            Capture(ui,"Backup-de",1064,781);
            string initial=TreeHash(root);
            FinishBackup(ui.BackupOperation(zip,true));
            Assert(File.Exists(zip) && ui.Ui<TextBlock>("BackupStatus").Text.Contains("geprüft"),"Save everything from UI");
            string original=TreeHash(root);
            Assert(initial==original,"Export keeps existing local files unchanged");
            var data=Backup.Load(zip);
            Assert(data.Commands==40 && data.Games==3 && data.Examples==24 && !L.English,"Both languages, three profiles, four sets of two training rounds");
            using(var src=File.OpenRead(zip))
            using(var archive=new ZipArchive(src,ZipArchiveMode.Read))
            {
                Assert(archive.Entries.Count==13 && archive.GetEntry("private.txt")==null && archive.GetEntry("mic-history.txt")==null &&
                    archive.GetEntry("Profiles/de/selected.txt")!=null,"Only known settings, profiles, voice features and checksums");
            }
            Click(ui,"BackupBack");
            ui.Ui<ComboBox>("Locale").SelectedIndex=1;
            var generic=ui.Ui<ComboBox>("Device");
            generic.ItemsSource=new[]{"USB Microphone"}; generic.SelectedIndex=0;
            ui.Ui<TextBlock>("Signal").Text="Microphone ready";
            Click(ui,"BackupMenu");
            Capture(ui,"Backup-en",1064,781);
            Click(ui,"BackupBack");
            var changed=Settings.Default();
            changed.Threshold=85;
            changed.Save(L.Profile(root));
            var extra=Path.Combine(enProfiles,Guid.NewGuid().ToString("N")+".xml");
            GameProfile.From(changed,"Newer","Other",false).Save(extra);
            File.WriteAllText(Path.Combine(root,"update-check.txt"),"on");
            File.Delete(Path.Combine(profiles,druid+".xml"));
            File.Delete(WordPatterns.Filename(root,true));
            string modified=TreeHash(root);
            Assert(modified!=original,"Test data changed independently");
            Click(ui,"BackupMenu");
            FinishBackup(ui.BackupOperation(zip,false));
            Assert(ui.Ui<Button>("BackupApply").Visibility==Visibility.Visible && TreeHash(root)==modified,"Review changes before restore");
            Click(ui,"BackupBack");
            Assert(TreeHash(root)==modified && L.English,"Cancel leaves data untouched");

            var bad=Path.Combine(temp,"bad.zip");
            foreach(string extraName in new[]{"../outside.txt","Profiles/de/../../outside.xml","VoxPad.exe","Befehle.xml","Profiles\\en\\bad.xml"})
            {
                File.Copy(zip,bad,true);
                using(var fs=File.Open(bad,FileMode.Open,FileAccess.ReadWrite))
                using(var edit=new ZipArchive(fs,ZipArchiveMode.Update)) edit.CreateEntry(extraName);
                bool rejected=false;
                try { Backup.Load(bad); } catch(InvalidDataException){rejected=true;}
                Assert(rejected,"Reject unexpected or duplicate entry "+extraName);
            }
            File.Copy(zip,bad,true);
            using(var fs=File.Open(bad,FileMode.Open,FileAccess.ReadWrite))
            using(var edit=new ZipArchive(fs,ZipArchiveMode.Update))
            using(var stream=edit.GetEntry("language.txt").Open()) stream.WriteByte(101);
            Click(ui,"BackupMenu");
            FinishBackup(ui.BackupOperation(bad,false));
            Assert(ui.Ui<Button>("BackupApply").Visibility==Visibility.Collapsed && ui.Ui<TextBlock>("BackupStatus").Text.Contains("rejected") &&
                TreeHash(root)==modified,"Damaged checksum rejected without edits");
            var broken=Path.Combine(temp,"broken");
            Directory.CreateDirectory(broken);
            File.WriteAllText(Path.Combine(broken,"Befehle.xml"),"<SprachTaste Vorsatz=\"false\" Schwelle=\"40\"><Befehl Wort=\"Tee\" Taste=\"Shift+F8\"/></SprachTaste>");
            var invalid=Backup.Capture(broken);
            invalid.Defaults("de",false);invalid.Save(bad,false);
            bool invalidKey=false;
            try { Backup.Load(bad); }catch(InvalidDataException){invalidKey=true;}
            Assert(invalidKey,"Valid checksum cannot bypass key validation");
            File.Delete(Path.Combine(broken,"Befehle.xml"));
            File.WriteAllBytes(Path.Combine(broken,"Patterns.de.dat"),new byte[16]);
            invalid=Backup.Capture(broken);
            invalid.Defaults("en",true);invalid.Save(bad,false);
            bool invalidTraining=false;
            try{Backup.Load(bad);}catch(InvalidDataException){invalidTraining=true;}
            Assert(invalidTraining,"Invalid training rejected before restore");

            bool failed=false;
            using(var locked=File.Open(Path.Combine(root,"update-check.txt"),FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                try { data.Restore(root,true); }
                catch(IOException) { failed=true; }
                catch(UnauthorizedAccessException) { failed=true; }
            }
            Assert(failed && TreeHash(root)==modified,"A late write failure rolls back all earlier writes");
            FinishBackup(ui.BackupOperation(zip,false));
            // Changing the file after preview cannot substitute different contents.
            File.Copy(bad,zip,true);
            FinishBackup(ui.BackupOperation(null,false));
            Assert(original==TreeHash(root) && File.ReadAllText(unrelated)=="unrelated","Restore exactly the reviewed data and keep unrelated files");
            Assert(!File.Exists(extra) && File.Exists(Path.Combine(profiles,druid+".xml")) &&
                File.ReadAllText(Path.Combine(profiles,"selected.txt")).Trim()==mage,"Restore all classes and last game choice");
            Assert(!L.English && ui.Config.Threshold==35 && ui.Ui<ComboBox>("ProfileList").Items.Count==3 &&
                ui.Ui<CheckBox>("AutomaticUpdates").IsChecked==false && ui.Ui<TextBlock>("State").Text=="Mikrofon aus" &&
                ui.Ui<TextBlock>("TestHint").Visibility==Visibility.Visible,"UI reloads language, preferences and profiles with microphone off");
            var safety=ui.Ui<TextBlock>("BackupPath").Text;
            Assert(File.Exists(safety) && Backup.Load(safety).Examples==18,"Automatic local safety copy is readable");
            Click(ui,"BackupBack");
            PickProfile(ui.Ui<ComboBox>("ProfileList"),"Magier");
            Assert(ui.Config.Commands.Single().Key=="Win+Ctrl+5" && ui.Config.Commands.Single().Duration==-1,
                "Windows shortcut restored from a profile backup");
            PickProfile(ui.Ui<ComboBox>("ProfileList"),"Druide");
            Assert(ui.Config.Commands.Single().Key=="Shift+4" && WordPatterns.ReadAll(WordPatterns.Filename(root,false),false).Count("vier")==6,
                "Shortcut and both original training rounds restored");
            Backup.Load(safety).Restore(root,false);
            Assert(TreeHash(root)==modified,"Safety copy can undo the restore");
            var clean=Path.Combine(temp,"fresh");
            var fresh=new App(L.Profile(clean));
            Click(fresh,"BackupMenu");
            FinishBackup(fresh.BackupOperation(zip,true));
            var defaults=Backup.Load(zip);
            Assert(defaults.Games==0 && defaults.Commands==12 && defaults.Examples==0,"First-run export includes effective defaults");
            defaults.Restore(root,true);
            Assert(Directory.GetFiles(profiles,"*.xml").Length==0 && !File.Exists(WordPatterns.Filename(root,false)) &&
                File.ReadAllText(unrelated)=="unrelated","Full restore replaces absent data without touching other files");
            TestWowBackup(temp);
            application.Shutdown();
        }
    }
}
