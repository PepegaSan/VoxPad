using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Speech.Synthesis;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace VoxPad
{
    internal static partial class Pruefung
    {
        static void TestPublicRelease()
        {
            using(var cancel=new CancellationTokenSource(TimeSpan.FromMinutes(4)))
            {
                var info=ReleaseInfo.Latest(new Version(1,2,0,0),cancel.Token);
                Assert(info!=null,"Production API returned a newer stable release");
                string dir=Path.Combine(Environment.CurrentDirectory,"download-"+Guid.NewGuid().ToString("N"));
                try
                {
                    info.Download(dir,cancel.Token,null);
                    string package=Path.Combine(dir,UpdateFiles.Payload);
                    Assert(UpdateFiles.Hash(package)==info.Digest,"Verified public download "+info.Version+" "+info.Digest);
                    Assert(File.Exists(Path.Combine(dir,UpdateFiles.Helper)),"Embedded update helper");
                }
                finally { UpdateFiles.Clean(dir); }
            }
        }

        static void TestUpdates()
        {
            string sha=new string('a',64);
            string json=@"{'tag_name':'v1.10.0','draft':false,'prerelease':false,'assets':[
                {'name':'VoxPad.exe','browser_download_url':'URL/VoxPad.exe','digest':'sha256:HASH','state':'uploaded','size':110000000},
                {'name':'VoxPad.exe.sha256','browser_download_url':'URL/VoxPad.exe.sha256','state':'uploaded','size':78}]}";
            json=json.Replace("'", "\"").Replace("HASH",sha).Replace("URL",ReleaseInfo.Releases+"/download/v1.10.0");
            var current=new Version(1,5,0,0);
            var info=ReleaseInfo.Parse(json,current);
            Assert(info.Version==new Version(1,10,0,0),"Numeric version comparison");
            Assert(ReleaseInfo.Parse(json,info.Version)==null && ReleaseInfo.Parse(json,new Version(2,0,0,0))==null,"No same-version install or downgrade");
            foreach(string bad in new[]{json.Replace("false","true"),json.Replace("v1.10.0","v1.10.0-beta"),
                json.Replace("github.com","example.org"),json.Replace(sha,"bad"),json.Replace("uploaded","empty"),
                json.Replace("110000000","1000000000"),json.Replace("VoxPad.exe.sha256","other")})
            {
                bool blocked=false;
                try {ReleaseInfo.Parse(bad,current);}catch(InvalidDataException){blocked=true;}
                Assert(blocked,"Invalid release blocked");
            }
            Assert(info.ChecksumMatches(sha+"  VoxPad.exe\r\n") && !info.ChecksumMatches(sha+"  Other.exe") && !info.ChecksumMatches(new string('f',64)+"  VoxPad.exe"),"Exact checksum and filename");
            foreach(string url in new[]{"http://github.com/download","https://github.com.example.com/x","https://example.com@github.com/y","https://github.com:9090/x","file:///c:/test"})
                Assert(!ReleaseInfo.Trusted(new Uri(url)),"Reject unsafe redirect");
            Assert(ReleaseInfo.Trusted(new Uri("https://release-assets.githubusercontent.com/github-production-release-asset/x")),"GitHub asset host");
            string dir=Path.Combine(Environment.CurrentDirectory,"profile-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string file=Path.Combine(dir,"VoxPad.exe");
            bool invalid=false;
            try {UpdateFiles.Stage(file,@"..\bad");}catch(InvalidDataException){invalid=true;}
            Assert(invalid,"Staging paths constrained to app folder");
            string binary=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"VoxPad.exe");
            UpdateFiles.Verify(binary,current,UpdateFiles.Hash(binary));
            foreach(string digest in new[]{sha,UpdateFiles.Hash(binary)})
            {
                invalid=false;
                try {UpdateFiles.Verify(binary,digest==sha?current:new Version(9,9,9,0),digest);}catch(InvalidDataException){invalid=true;}
                Assert(invalid,"Damaged or mismatched binary rejected");
            }
            var app=new Application();
            File.WriteAllText(Path.Combine(dir,"update-check.txt"),"off");
            var ui=new App(L.Profile(dir));
            Click(ui,"Updates");
            Assert(ui.Ui<CheckBox>("AutomaticUpdates").IsChecked==false && ui.Ui<Button>("UpdateNow").IsEnabled,"Opt out and manual check");
            Capture(ui,"Updates-de",1064,781); Click(ui,"UpdateBack");
            ui.Ui<ComboBox>("Locale").SelectedIndex=1;
            Click(ui,"Updates");Capture(ui,"Updates-en",1064,781);
            Assert((string)ui.Ui<Button>("UpdateNow").Content=="Check now","English update panel");
            Click(ui,"UpdateBack");app.Shutdown();
        }

        static void TestGames()
        {
            var app=new Application();
            string dir=Path.Combine(Environment.CurrentDirectory,"profile-"+Guid.NewGuid().ToString("N"));
            var path=L.Profile(dir);
            var standard=Settings.Default();
            standard.Commands.Add(new Binding("Inventar","I"));
            standard.Save(path);
            var original=File.ReadAllBytes(path);
            var ui=new App(path);
            Click(ui,"ProfileNew");
            ui.Ui<TextBox>("GameName").Text="Adventure";
            ui.Ui<TextBox>("GameProgram").Text="ExampleGame.exe";
            ui.Ui<CheckBox>("ProfileCopy").IsChecked=false;
            Capture(ui,"Game-profile",1064,781);
            Click(ui,"ProfileSave");
            Assert(ui.Config.IsGameProfile && ui.Config.Commands.Count==0 && ui.Config.Program=="ExampleGame","Empty profile scoped to executable");
            Click(ui,"New");
            ui.Ui<TextBox>("Input").Text="Verjüngung";
            ui.Ui<ComboBox>("KeyList").SelectedItem="4"; Click(ui,"Save");
            Assert(ui.Config.Phrases()["Verjüngung"].Key=="4" && ui.Config.Commands.Count==1,"Custom command for one game");
            var game=new TestTarget {Program="examplegame",Title="ExampleGame  ·  Adventure"};
            var other=new TestTarget {Program="ExampleGameTwo",Title="Other game"};
            Assert(ui.Config.Matches(game) && !ui.Config.Matches(other),"Only the exact executable matches");
            Click(ui,"ProfileNew");
            ui.Ui<TextBox>("GameName").Text="Second";
            ui.Ui<TextBox>("GameProgram").Text="exampleGAME.EXE"; Click(ui,"ProfileSave");
            Assert(ui.Ui<TextBlock>("ProfileError").Text.Length>0,"Duplicate game rejected");Click(ui,"ProfileCancel");
            Click(ui,"Game");
            var targets=ui.Ui<ComboBox>("Windows");
            targets.ItemsSource=new[]{game,other};targets.SelectedItem=other;
            Assert(!ui.Config.IsGameProfile && !ui.Config.Phrases().ContainsKey("Verjüngung"),"Unlinked window uses default profile");
            targets.SelectedItem=game;
            Assert(ui.Config.Phrases().ContainsKey("Verjüngung"),"Game selection automatically restores profile");
            OfflineFiles.Root=Path.Combine(Environment.CurrentDirectory,"Modell-Test");
            using(var synth=new SpeechSynthesizer())
            {
                synth.SelectVoiceByHints(VoiceGender.Female,VoiceAge.Adult,0,De);
                var trained=new WordPatterns();
                var pcm=Pcm(synth,"Verjüngung");
                using(var listener=new Listener(ui.Config,true))
                {
                    string key="";
                    listener.Recognized+=h=>key=h.Command==null ? "" : h.Command.Key;
                    Feed(listener,pcm,1.0);
                    Assert(listener.Missing=="" && key=="4","German example recognized before training");
                }
                for(int n=0;n<3;n++) trained.Add("verjüngung",WordSound.Extract(pcm));
                string patterns=WordPatterns.Filename(dir,false);
                trained.Save(patterns);
                Assert(WordPatterns.Load(patterns,standard)==null,"Unmapped voice patterns are inactive");
                var current=new Listener(ui.Config,true,WordPatterns.Load(patterns,ui.Config));
                Assert(current.Missing=="","Trained custom command available");
                bool blocked=false;
                try { ui.BeginListening(current,delegate{},other); } catch(InvalidOperationException) {blocked=true;}
                Assert(blocked && other.Log.Count==0,"Wrong game blocked at session start");
                ui.BeginListening(current,delegate{},game);
                Assert(!ui.Ui<Button>("Updates").IsEnabled && !ui.Ui<ComboBox>("ProfileList").IsEnabled,"Profiles and install locked while listening");
                Feed(current,pcm,1.0); Pump(400);
                Assert(String.Join(",",game.Log)=="+4,-4","Voice command to simulated target "+String.Join(",",game.Log));
                ui.Stop();
            }
            var reloaded=new App(path);
            var picker=reloaded.Ui<ComboBox>("ProfileList");
            Assert(picker.Items.Count==2 && !reloaded.Config.IsGameProfile,"Restart with default profile and saved game");
            picker.SelectedIndex=1;
            Assert(reloaded.Config.Phrases()["Verjüngung"].Key=="4","Independent bindings reload");
            Click(reloaded,"ProfileNew");
            reloaded.Ui<TextBox>("GameName").Text="Another";
            reloaded.Ui<TextBox>("GameProgram").Text="AnotherGame.exe";Click(reloaded,"ProfileSave");
            Assert(reloaded.Config.Commands.Count==1 && picker.Items.Count==3,"Copy profile commands");
            Click(reloaded,"ProfileEdit");
            reloaded.Ui<TextBox>("GameName").Text="Different profile";
            reloaded.Ui<TextBox>("GameProgram").Text="AnotherRenamed.exe";Click(reloaded,"ProfileSave");
            Assert(reloaded.Config.Program=="AnotherRenamed" && reloaded.Config.ProfileName=="Different profile","Edit profile and change executable");
            var editRow=(Button)reloaded.Ui<StackPanel>("Rows").Children[0];
            editRow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            reloaded.Ui<ComboBox>("KeyList").SelectedItem="7"; Click(reloaded,"Save");
            Assert(reloaded.Config.Phrases()["Verjüngung"].Key=="7","Same word, different game key");
            picker.SelectedIndex=1;
            Assert(reloaded.Config.Phrases()["Verjüngung"].Key=="4","Copied binding remains isolated");
            reloaded.Ui<ComboBox>("Locale").SelectedIndex=1;
            Assert(picker.Items.Count==1 && !reloaded.Config.IsGameProfile,"Language profiles are independent");
            var input=reloaded.Ui<ComboBox>("Device");
            input.ItemsSource=new[]{"USB Microphone"}; input.SelectedIndex=0;
            Click(reloaded,"ProfileNew");
            reloaded.Ui<TextBox>("GameName").Text="Adventure";
            reloaded.Ui<TextBox>("GameProgram").Text="ExampleGame.exe";
            Capture(reloaded,"Profile-en",1064,781);Click(reloaded,"ProfileCancel");
            reloaded.Ui<ComboBox>("Locale").SelectedIndex=0;
            picker.SelectedIndex=1; Click(reloaded,"ProfileEdit");Click(reloaded,"ProfileDelete");Click(reloaded,"ProfileDelete");
            Assert(picker.Items.Count==2 && File.ReadAllBytes(path).SequenceEqual(original),"Delete one profile only, default file unchanged");
            app.Shutdown();
        }
    }
}
