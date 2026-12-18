using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace VoxPad
{
    internal static partial class Pruefung
    {
        static string BackupGame(string root)
        {
            string game=Path.Combine(root,"_forever_");
            Directory.CreateDirectory(game);
            File.WriteAllText(Path.Combine(game,"Wow.exe"),"Mock WoW installation");
            return game;
        }
        static void RejectWowData(string content,string label)
        {
            bool refused=false;
            try {using(var bytes=new MemoryStream(Encoding.UTF8.GetBytes(content))) WowBackup.Load(bytes);}
            catch(InvalidDataException){refused=true;}
            catch(System.Xml.XmlException){refused=true;}
            Assert(refused,label);
        }
        static void TestWowBackup(string temp)
        {
            string old=Path.Combine(temp,"source"), root=Path.Combine(old,"Windows");
            string game=BackupGame(old),addon=WowInstall.Install(game);
            L.Set(root,false);
            var german=Settings.Default();
            german.Save(L.Profile(root));
            File.WriteAllText(Path.Combine(root,"wow-addon.txt"),addon);
            File.WriteAllText(Path.Combine(root,"wow-auto-de.txt"),"on");
            string pd=Path.Combine(root,"Profiles","de");
            var ds=QuickStart.Create(german,"Druid",WowSpell.All.Where(s=>s.Id=="Wrath"),new Binding[0]);
            var ms=QuickStart.Create(german,"Mage",WowSpell.All.Where(s=>s.Id=="Frostbolt"),new Binding[0]);
            var druid=new string('a',32);var mage=new string('b',32);
            string df=Path.Combine(pd,druid+".xml"),mf=Path.Combine(pd,mage+".xml");
            ds.Save(df);ms.Save(mf);
            var ps=new[]{new GameProfile{FileName=df,Program="Wow"},new GameProfile{FileName=mf,Program="Wow"}};
            var transfer=WowAuto.Group(ps,ds,df,true);
            transfer.Write(addon);
            var rows=transfer.Lines();
            string stored="VoxPadCharacter = {\n[\"selected\"] = \"de"+druid+"\",\n"+
                "[\"disabled\"] = false,\n[\"iconX\"] = 130.375,\n[\"iconY\"] = -90,\n[\"iconSize\"] = 80,\n"+
                "[\"display\"] = \"last\",\n[\"approved\"] = {\n[\"de"+druid+"\"] = \""+rows[0]+"\\nCTRL-SHIFT-F1 CTRL-SHIFT-F2\",\n},\n}\n";
            var who=@"WTF\Account\Example#1\Realm\Aster-Realm\SavedVariables\VoxPad.lua";
            var another=who.Replace("Aster-Realm","Birch-Realm");
            var third=who.Replace("Aster-Realm","Cedar-Realm");
            foreach(string name in new[]{who,another})
            {
                string dest=Path.Combine(game,name);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.WriteAllText(dest,name==who ? stored : stored.Replace("CTRL-SHIFT-F2","CTRL-SHIFT-F3"));
            }
            File.WriteAllText(Path.Combine(game,who).Replace("VoxPad.lua","Other.lua"),"Private, unrelated data");
            var ui=new App(L.Profile(root));
            Click(ui,"BackupMenu");
            Assert(ui.Ui<TextBlock>("BackupSourcePath").Text.Contains(game),"Display source before saving");
            string zip=Path.Combine(temp,"transfer.zip");
            var hash=TreeHash(old);
            FinishBackup(ui.BackupOperation(zip,true));
            var snapshot=Backup.Load(zip);
            Assert(hash==TreeHash(old) && snapshot.Wow!=null && snapshot.Wow.CharacterCount==2 && snapshot.Wow.Reviews==1,"Capture last WoW state and flag stale approvals");
            string xml;
            using(var src=File.OpenRead(zip))
            using(var archive=new ZipArchive(src,ZipArchiveMode.Read))
            {
                using(var reader=new StreamReader(archive.GetEntry(WowBackup.Entry).Open()))xml=reader.ReadToEnd();
                Assert(archive.Entries.All(e=>!e.FullName.EndsWith(".lua") && !e.FullName.EndsWith(".toc") && e.FullName!="wow-addon.txt") &&
                    !xml.Contains(game) && !xml.Contains("Other.lua") && !xml.Contains("VoxPadCharacter") && !xml.Contains("Private, unrelated"),"Data-only archive excludes local paths, scripts and other add-ons");
            }
            foreach(string name in new[]{"..","A/B",@"A\B","CON","NUL.txt","C:","other.","A~1","dir "})
                RejectWowData(xml.Replace("Aster-Realm",name),"Reject unsafe character folder "+name);
            RejectWowData(xml.Replace("Birch-Realm","ASTER-realm"),"Refuse duplicate Windows destinations");
            RejectWowData(xml.Replace("130.375","0; extra()"),"Only numbers in icon coordinates");
            RejectWowData(xml.Replace("Frostbolt","Other"),"Only catalogued spells");
            RejectWowData(xml.Replace("Mage","test]==]"),"No Lua closing brackets in transfer data");
            RejectWowData(xml.Replace("Mage","test;"),"Reject delimiters refused by the add-on");
            RejectWowData(xml.Replace("<Bindings>","<Bindings><Script/>"),"No nested markup in rows");
            bool rejected=false;
            try{new WowCharacter("Example","Realm","Aster").Read(Encoding.UTF8.GetBytes(stored+"extra()"));}
            catch(InvalidDataException){rejected=true;}
            Assert(rejected,"Unknown Lua is never interpreted");
            var newRoot=Path.Combine(temp,"target");
            var fresh=Path.Combine(newRoot,"Windows");
            var newGame=BackupGame(newRoot);
            var newAddon=WowInstall.Destination(newGame);
            var destBindings=Path.Combine(newAddon,"Bindings.lua");
            var target=new App(L.Profile(fresh));
            Click(target,"BackupMenu");
            FinishBackup(target.BackupOperation(zip,false));
            Assert(target.Ui<StackPanel>("BackupWowPanel").Visibility==Visibility.Visible &&
                target.Ui<CheckBox>("BackupWowInclude").IsChecked==true && !target.Ui<Button>("BackupApply").IsEnabled,
                "No guessed destination when the new game folder is unknown");
            target.Ui<CheckBox>("BackupWowInclude").IsChecked=false;
            Assert(target.Ui<Button>("BackupApply").IsEnabled,"A PC without WoW can still restore desktop data");
            FinishBackup(target.BackupOperation(null,false));
            Assert(!File.Exists(destBindings) && File.Exists(Path.Combine(fresh,"Profiles","de",druid+".xml")),"Desktop-only opt-out leaves WoW untouched");
            var defaultZip=Path.Combine(temp,"previous.zip");
            var desktop=Backup.Capture(fresh);
            desktop.Defaults("de",true);desktop.Save(defaultZip);
            target.wowDirectory=newAddon;
            FinishBackup(target.BackupOperation(zip,false));
            Capture(target,"Backup-WoW-de",1064,781);
            Assert(!File.Exists(destBindings) && target.Ui<Button>("BackupApply").IsEnabled &&
                target.Ui<TextBlock>("BackupWowPath").Text==newGame,"Preview finds the new WoW folder without installing anything");
            FinishBackup(target.BackupOperation(null,false));
            Assert(File.ReadAllText(Path.Combine(fresh,"wow-addon.txt"))==newAddon && transfer.Matches(newAddon),
                "Install embedded add-on and restore automatic bindings on a different PC");
            Assert(new[]{"VoxPad.toc","VoxPad.lua"}.All(n=>File.ReadAllBytes(Path.Combine(newAddon,n)).SequenceEqual(WowInstall.Embedded(n))),
                "Use the bundled add-on code");
            var character=Path.Combine(newGame,who);
            var active=new WowCharacter("Example","Realm","Aster");
            active.Read(File.ReadAllBytes(character));
            Assert(active.Values["display"]=="last" && active.Values["iconSize"]=="80" && active.Values["iconX"]=="130.375" &&
                active.Values["iconY"]=="-90" && active.Values["selected"]=="de"+druid && active.Approved.Count==1,
                "Approved revision, profile, position and cooldown display round trip");
            var expired=new WowCharacter("Example","Realm","Birch");
            expired.Read(File.ReadAllBytes(Path.Combine(newGame,another)));
            Assert(expired.Approved.Count==0 && expired.Values["selected"]=="de"+druid,"Never grant approval to changed bindings");
            File.Copy(Path.Combine(newGame,another),Path.Combine(Environment.CurrentDirectory,"RestoredChanged.lua"),true);
            File.Copy(character,Path.Combine(Environment.CurrentDirectory,"RestoredCharacter.lua"),true);
            File.Copy(destBindings,Path.Combine(Environment.CurrentDirectory,"RestoredBindings.lua"),true);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(newGame,third)));
            File.WriteAllText(Path.Combine(newGame,third),"VoxPadCharacter = { [\"disabled\"] = true, }");
            string unrelated=character.Replace("VoxPad.lua","Other.lua");
            File.WriteAllText(unrelated,"Keep this");
            string unchanged=TreeHash(newGame);
            Backup.Load(defaultZip).Restore(fresh,false);
            Assert(TreeHash(newGame)==unchanged,"Older desktop-only ZIP leaves existing WoW state unchanged");
            File.WriteAllText(character,"VoxPadCharacter = { [\"disabled\"] = true, [\"display\"] = \"off\", }");
            File.WriteAllText(destBindings,WowTransfer.FormatRows(new string[0]));
            File.WriteAllText(Path.Combine(fresh,"update-check.txt"),"off");
            var changed=TreeHash(newRoot);
            bool failed=false;
            using(var locked=File.Open(character,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                try{snapshot.Restore(fresh,false);}
                catch(IOException){failed=true;}catch(UnauthorizedAccessException){failed=true;}
            }
            Assert(failed && TreeHash(newRoot)==changed,"Locked character file rolls back desktop and WoW files");
            string safety=snapshot.Restore(fresh,false);
            var previous=Backup.Load(safety);
            Assert(previous.Wow.CharacterCount==3 && transfer.Matches(newAddon) && File.ReadAllText(unrelated)=="Keep this" &&
                File.ReadAllText(Path.Combine(newGame,third)).Contains("true"),"Safety copy includes previous add-on data and keeps other characters");
            previous.Restore(fresh,true);
            Assert(WowTransfer.Read(destBindings).Length==0 && File.ReadAllText(character).Contains("disabled\"] = true") &&
                File.ReadAllText(character).Contains("\"off\""),"Safety ZIP restores previous disabled character and bindings");
            var custom=Path.Combine(newAddon,"VoxPad.lua");
            File.Delete(custom);
            snapshot.Restore(fresh,false);
            Assert(File.ReadAllBytes(custom).SequenceEqual(WowInstall.Embedded("VoxPad.lua")) && transfer.Matches(newAddon),
                "Restore a missing add-on script alongside existing bindings");
            File.AppendAllText(custom,"-- custom changes");
            string before=TreeHash(newRoot);
            rejected=false;
            try{snapshot.Restore(fresh,false);}catch(InvalidDataException){rejected=true;}
            Assert(rejected && TreeHash(newRoot)==before,"Custom add-on code is not overwritten");
            Click(target,"BackupBack");
            target.Ui<ComboBox>("Locale").SelectedIndex=1;
            Click(target,"BackupMenu");
            FinishBackup(target.BackupOperation(zip,false));
            Capture(target,"Backup-WoW-en",1064,781);
            Assert(target.Ui<TextBlock>("BackupStatus").Text.Contains("2 characters"),"English review includes character count");
            Click(target,"BackupBack");
            L.English=false;
        }
    }
}
