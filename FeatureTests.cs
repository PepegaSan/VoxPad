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
        static void TestInputLoss()
        {
            OfflineFiles.Root=Path.Combine(Environment.CurrentDirectory,"Modell-Test");
            string dir=Path.Combine(Environment.CurrentDirectory,"input-"+Guid.NewGuid().ToString("N"));
            var application=new Application();
            var ui=new App(L.Profile(dir));
            const string name="Test input";
            var source=new Microphone(8,name);
            var other=new Microphone(4,"Other");
            Assert(App.SameInput(new[]{other,source},name)==source,"Reconnect to same input name even if numeric ID changes");
            foreach(var available in new[]{new[]{other},new[]{source,new Microphone(1,name)}})
            {
                bool blocked=false;
                try { App.SameInput(available,name); } catch(InputLostException) { blocked=true; }
                Assert(blocked,"No fallback to a different or ambiguous microphone");
            }
            var lost=new InputLostException("Lost");
            int calls=0;
            var game=new TestTarget {Program="Test",Title="Test"};
            using(var synth=new SpeechSynthesizer())
            {
                synth.SelectVoiceByHints(VoiceGender.Female,VoiceAge.Adult,0,De);
                var speech=Pcm(synth,"vier");
                var first=new Listener(ui.Config,true);
                byte[] silence=new byte[640];
                int words=0;
                first.Recognized+=h=>words++;
                for(int n=0;n<60*60*50;n++) first.Feed(silence);
                Assert(words==0,"One hour of silent PCM causes no voice stops");
                Listener next=null;
                ui.BeginListening(first,delegate{},game,retry=>{calls++;next=retry;});
                Feed(first,speech,1);Pump(180);
                Assert(String.Join(",",game.Log)=="+4,-4","Voice still recognized following one hour of silent audio");
                Feed(first,Pcm(synth,"vorwärts"),1);Pump(120);
                Assert(game.Down.Count==1 && !ui.Ui<Button>("BackupMenu").IsEnabled,"Key held before input loss, backup locked");
                first.InputEnded(lost);Pump(90);
                Assert(game.Down.Count==0 && ui.Ui<TextBlock>("State").Text.Contains("Verbinde") &&
                    !ui.Ui<ComboBox>("ProfileList").IsEnabled && ui.Ui<TextBlock>("Held").Text=="–","Drop releases keys and keeps the session locked");
                Pump(1120);
                Assert(calls==1 && next!=null && ui.Ui<TextBlock>("State").Text=="Spielmodus aktiv","Automatic reconnect via timer");
                first.InputEnded(lost);Feed(first,speech,1);Pump(140);
                Assert(game.Log.Count==4 && calls==1,"Ignore stale callbacks and audio");
                Feed(next,speech,1);Pump(180);
                Assert(String.Join(",",game.Log)=="+4,-4,+W,-W,+4,-4","A fresh spoken command is needed after recovery");
                Feed(next,Pcm(synth,"Mikrofon aus"),1); next.InputEnded(lost); Pump(200);
                ui.RetryInput();
                Assert(ui.Ui<TextBlock>("State").Text=="Mikrofon aus" && ui.Ui<TextBlock>("Signal").Text.Contains("Sprachbefehl")
                    && calls==1,"Explicit voice stop takes priority over an input interruption");
            }
            var current=new Listener(ui.Config,true);
            ui.BeginListening(current,delegate{},null,retry=>calls++);
            current.InputEnded(lost);Pump(80);
            Click(ui,"Start");ui.RetryInput();
            Assert(calls==1 && ui.Ui<TextBlock>("Signal").Text.Contains("Manuell"),"Manual stop cancels pending recovery");
            current=new Listener(ui.Config,true);
            ui.BeginListening(current,delegate{},null,retry=>{calls++;throw lost;});
            current.InputEnded(lost);Pump(80);
            for(int i=0;i<5;i++) ui.RetryInput();
            Assert(calls==4 && ui.Ui<TextBlock>("State").Text=="Mikrofon aus" && ui.Ui<TextBlock>("Result").Text.Contains("Drei")
                && ui.Ui<ComboBox>("ProfileList").IsEnabled,"Missing input stops after three retries");
            current=new Listener(ui.Config,true);
            ui.BeginListening(current,delegate{},null,retry=>calls++);
            current.InputEnded(new IOException("Recognition error"));Pump(80);ui.RetryInput();
            Assert(calls==4 && ui.Ui<TextBlock>("Signal").Text.Contains("Spracherkennung"),"Engine failures do not reopen audio");
            current=new Listener(ui.Config,true);
            ui.BeginListening(current,delegate{},null,retry=>{calls++;current=retry;});
            for(int i=0;i<4;i++)
            {
                current.InputEnded(lost);Pump(50);
                ui.RetryInput();
            }
            Assert(calls==7 && ui.Ui<TextBlock>("State").Text=="Mikrofon aus","Repeated losses after reopening are bounded");
            application.Shutdown();
        }

        static void TestChords()
        {
            var cfg=Settings.Default();
            var tap=new Binding("Verjüngung","Shift+4");
            Assert(cfg.Check(tap,null)==null && L.Key(tap.Key)=="Shift + 4","German shortcut label");
            Assert(Keyboard.Build(0xA0,0)[0].body.key.scan==0x2a && Keyboard.Build(0xA2,0)[0].body.key.scan==0x1d &&
                Keyboard.Build(0xA4,0)[0].body.key.scan==0x38,"Left Shift, Ctrl and Alt scan codes");
            foreach(var bad in new[]{"Shift+F8","Ctrl+Shift+Esc","Alt+Tab","Alt+F4","Shift+Alt+Leertaste","Win+4","Shift+Shift+4","4+5","Shift+"})
                Assert(cfg.Check(new Binding("Feuer",bad),null)!=null,"Reject "+bad);
            var keys=new HeldKeys();
            var game=new TestTarget();
            bool expired;
            game.Active=false;
            Assert(keys.Apply(tap,0,game.SendDown)==Outcome.Inactive && game.Log.Count==0,"No inactive shortcut");
            game.Active=true;
            foreach(int physical in new[]{0xA0,0xA1,0xA2,0xA3,0xA4,0xA5,0x5B,0x5C,0x34})
            {
                game.Down.Add(physical);
                bool blocked=keys.Apply(tap,0,game.SendDown)==Outcome.Blocked;
                Assert(blocked && game.Log.Count==0 && game.Down.SetEquals(new[]{physical}),"Leave physical key alone "+physical);
                game.Down.Clear();
            }
            keys.Apply(cfg.Phrases()["vorwärts"],0,game.SendDown);
            keys.Apply(tap,20,game.SendDown);
            Assert(keys.HasModifiers && game.Batches.SequenceEqual(new[]{1,2}) && String.Join(",",game.Log)=="+W,+Shift,+4","One simultaneous Shift+4 batch while walking");
            Assert(keys.Tick(74,out expired) && game.Down.Count==3 && keys.Tick(75,out expired) &&
                !keys.HasModifiers && game.Batches.Last()==2 && game.Down.SetEquals(new[]{(int)'W'}) &&
                String.Join(",",game.Log).EndsWith("-4,-Shift"),"Tap releases key first and keeps W down");
            keys.ReleaseAll();game.Log.Clear();
            var held=new Binding("Sprint","Shift+W",-1);
            keys.Apply(held,100,game.SendDown);
            Assert(keys.Apply(cfg.Phrases()["vorwärts"],100,game.SendDown)==Outcome.Blocked &&
                keys.Apply(new Binding("Eis","Ctrl+5"),100,game.SendDown)==Outcome.Blocked,"Never change a different shortcut by accident");
            keys.Apply(tap,200,game.SendDown);
            keys.Tick(300,out expired);
            Assert(String.Join(",",game.Log)=="+Shift,+W,+4,-4" && game.Down.Count==2,"Share Shift until last binding releases");
            Assert(keys.Apply(held,400,game.SendDown)==Outcome.Released && String.Join(",",game.Log).EndsWith("-W,-Shift") && !game.Down.Any(),"Repeat releases the whole shortcut");
            game.Log.Clear();
            keys.Apply(held,500,game.SendDown);
            keys.Apply(new Binding("Seite","Shift+D",1000),600,game.SendDown);
            keys.Apply(held,650,game.SendDown);
            Assert(game.Down.Count==2 && keys.Tick(1600,out expired) && expired && !game.Down.Any() &&
                String.Join(",",game.Log)=="+Shift,+W,+D,-W,-D,-Shift","Release shared modifier after timed action");
            game.Log.Clear();
            keys.Apply(held,2000,game.SendDown);
            keys.Apply(cfg.Phrases()["zurück"],2100,game.SendDown);
            Assert(String.Join(",",game.Log)=="+Shift,+W,-W,-Shift,+S","Opposite direction releases modifiers first");
            keys.ReleaseAll(); game.Log.Clear();
            var multi=new Binding("Spezial","Ctrl+Shift+Alt+5",500);
            game.ChangeWindow=true;
            keys.Apply(multi,2500,game.SendDown);
            Assert(!game.Active && keys.ReleaseAll() && !game.Down.Any() &&
                String.Join(",",game.Log)=="+Ctrl,+Shift,+Alt,+5,-5,-Alt,-Shift,-Ctrl","Release in reverse order after losing focus");
            game=new TestTarget();
            foreach(int n in new[]{2,1,0,1}) game.Accept.Enqueue(n);
            Assert(keys.Apply(multi,3000,game.SendDown)==Outcome.Failed && keys.Any && keys.ReleaseAll() &&
                String.Join(",",game.Log)=="+Ctrl,+Shift,-Shift,-Ctrl" && !game.Down.Any(),"Partial press rolls back exactly the accepted keys, even after retry");
            game.Log.Clear();
            keys.Apply(multi,4000,game.SendDown);
            foreach(int n in new[]{1,1,0}) game.Accept.Enqueue(n);
            Assert(!keys.ReleaseAll() && keys.Any && keys.ReleaseAll() && String.Join(",",game.Log)=="+Ctrl,+Shift,+Alt,+5,-5,-Alt,-Shift,-Ctrl" &&
                !game.Down.Any(),"Partial release never resends completed events");
            Assert(keys.Apply(tap,5000,game.SendDown)==Outcome.Delivered && keys.ReleaseAll() && !game.Down.Any(),"Modifier state restored for next command");
        }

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
            var current=typeof(App).Assembly.GetName().Version;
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

        static void PickProfile(ComboBox picker,string name)
        {
            picker.SelectedItem=picker.Items.Cast<GameProfile>().Single(p=>p.Name==name);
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
            ui.Ui<TextBox>("GameName").Text="Druide";
            ui.Ui<TextBox>("GameProgram").Text="ExampleGame.exe";
            ui.Ui<CheckBox>("ProfileCopy").IsChecked=false;
            Capture(ui,"Game-profile",1064,781);
            Click(ui,"ProfileSave");
            Assert(ui.Config.IsGameProfile && ui.Config.Commands.Count==0 && ui.Config.Program=="ExampleGame","Empty profile scoped to executable");
            Click(ui,"New");
            ui.Ui<TextBox>("Input").Text="Verjüngung";
            ui.Ui<ComboBox>("KeyList").SelectedItem="4";
            ui.Ui<CheckBox>("ModShift").IsChecked=true;
            Assert(ui.Ui<TextBlock>("ChordPreview").Text=="Shift + 4","Live chord preview");
            Capture(ui,"Chord-de",1064,781);Click(ui,"Save");
            Assert(ui.Config.Phrases()["Verjüngung"].Key=="Shift+4" && ui.Config.Commands.Count==1,"Custom shortcut for one game");
            ui.ProcessWord(new Heard {Command=ui.Config.Commands[0],Confidence=.95f});
            Assert(ui.Ui<TextBlock>("LastKey").Text=="Shift + 4" && ui.Ui<TextBlock>("ResultLabel").Text=="TREFFER 1","Preview without sending keys");
            ui.Stop();
            Click(ui,"Train");
            Assert(((CheckBox)ui.Ui<StackPanel>("TrainList").Children[0]).ToolTip.ToString().EndsWith("Shift + 4"),"Training shows the full chord");
            Click(ui,"TrainCancel");
            var game=new TestTarget {Program="examplegame",Title="ExampleGame  ·  Adventure"};
            var other=new TestTarget {Program="ExampleGameTwo",Title="Other game"};
            Assert(ui.Config.Matches(game) && !ui.Config.Matches(other),"Only the exact executable matches");
            Click(ui,"ProfileNew");
            Assert(ui.Ui<TextBox>("GameProgram").Text=="ExampleGame.exe" && ui.Ui<TextBox>("GameName").Text=="","Reuse EXE for another class");
            ui.Ui<TextBox>("GameName").Text="dRUide";
            ui.Ui<TextBox>("GameProgram").Text="exampleGAME.EXE"; Click(ui,"ProfileSave");
            Assert(ui.Ui<TextBlock>("ProfileError").Text.Length>0,"Duplicate profile name rejected for same game");
            ui.Ui<TextBox>("GameName").Text="Magier";Click(ui,"ProfileSave");
            var choices=ui.Ui<ComboBox>("ProfileList");
            Assert(ui.Config.ProfileName=="Magier" && ui.Config.Matches(game) && choices.Items.Count==3 &&
                ui.Config.Commands.Single().Key=="Shift+4","Second class in same game with independent copy");
            ((Button)ui.Ui<StackPanel>("Rows").Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(ui.Ui<CheckBox>("ModShift").IsChecked==true && (string)ui.Ui<ComboBox>("KeyList").SelectedItem=="4","Reopen saved modifiers");
            ui.Ui<TextBox>("Input").Text="Feuerball";
            ui.Ui<ComboBox>("KeyList").SelectedItem="5";
            ui.Ui<CheckBox>("ModShift").IsChecked=false;
            ui.Ui<CheckBox>("ModCtrl").IsChecked=true;
            Click(ui,"Save");
            Assert(ui.Config.Phrases()["Feuerball"].Key=="Ctrl+5" && !ui.Config.Phrases().ContainsKey("Verjüngung"),"Mage has separate commands");
            Click(ui,"New");
            Assert(ui.Ui<TextBlock>("ChordPreview").Text=="1","New command resets all modifiers");
            ui.Ui<TextBox>("Input").Text="Zauber";
            ui.Ui<CheckBox>("ModAlt").IsChecked=true;
            ui.Ui<ComboBox>("KeyList").SelectedItem="F4";Click(ui,"Save");
            Assert(ui.Config.Commands.Count==1 && ui.Ui<TextBlock>("Error").Text.Length>0,"Block system shortcut in editor");
            Click(ui,"Cancel");
            Click(ui,"Game");
            var targets=ui.Ui<ComboBox>("Windows");
            targets.ItemsSource=new[]{game,other};targets.SelectedItem=other;
            Assert(!ui.Config.IsGameProfile && !ui.Config.Phrases().ContainsKey("Verjüngung"),"Unlinked window uses default profile");
            targets.SelectedItem=game;
            Assert(ui.Config.ProfileName=="Magier" && ui.Config.Phrases()["Feuerball"].Key=="Ctrl+5","Game selection restores last class");
            PickProfile(choices,"Druide");
            Assert(targets.SelectedItem==game && ui.Config.Commands.Single().Key=="Shift+4" &&
                !ui.Config.Phrases().ContainsKey("Feuerball"),"Switch class without losing the target or mixing commands");
            targets.SelectedItem=other;targets.SelectedItem=game;
            Assert(ui.Config.ProfileName=="Druide" && targets.SelectedItem==game,"Window reselect keeps manually chosen Druid");
            Capture(ui,"Druide-de",1064,781);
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
                    Assert(listener.Missing=="" && key=="Shift+4","German example recognized before training");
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
                Assert(String.Join(",",game.Log)=="+Shift,+4,-4,-Shift" && !game.Down.Any(),"Voice command to simulated target "+String.Join(",",game.Log));
                Assert(ui.Ui<TextBlock>("LastKey").Text=="Shift + 4","Voice match displays complete shortcut");
                ui.Stop();
                game.Log.Clear();
                game.ChangeWindow=true;
                var again=new Listener(ui.Config,true,WordPatterns.Load(patterns,ui.Config));
                ui.BeginListening(again,delegate{},game);
                Feed(again,pcm,1.0); Pump(400);
                Assert(!game.Active && !game.Down.Any() && String.Join(",",game.Log)=="+Shift,+4,-4,-Shift","Focus loss releases the voice shortcut");
                ui.Stop();game.Active=true;game.ChangeWindow=false;
                PickProfile(choices,"Magier");
                Assert(WordPatterns.Load(patterns,ui.Config)==null,"Druid voice pattern inactive for Mage");
            }
            var reloaded=new App(path);
            var picker=reloaded.Ui<ComboBox>("ProfileList");
            Assert(picker.Items.Count==3 && !reloaded.Config.IsGameProfile,"Restart with default profile and saved classes");
            Click(reloaded,"Game");
            var windows=reloaded.Ui<ComboBox>("Windows");
            windows.ItemsSource=new[]{game,other};windows.SelectedItem=game;
            Assert(reloaded.Config.ProfileName=="Magier" && reloaded.Config.Commands.Single().Key=="Ctrl+5","Remember last class across restart");
            PickProfile(picker,"Druide");
            Assert(reloaded.Config.Phrases()["Verjüngung"].Key=="Shift+4","Independent shortcut reload");
            Click(reloaded,"ProfileNew");
            reloaded.Ui<TextBox>("GameName").Text="Another";
            reloaded.Ui<TextBox>("GameProgram").Text="AnotherGame.exe";Click(reloaded,"ProfileSave");
            Assert(reloaded.Config.Commands.Count==1 && picker.Items.Count==4 && windows.SelectedItem==null,"Copy to another game clears unrelated window");
            Click(reloaded,"ProfileEdit");
            reloaded.Ui<TextBox>("GameName").Text="Different profile";
            reloaded.Ui<TextBox>("GameProgram").Text="AnotherRenamed.exe";Click(reloaded,"ProfileSave");
            Assert(reloaded.Config.Program=="AnotherRenamed" && reloaded.Config.ProfileName=="Different profile","Edit profile and change executable");
            var editRow=(Button)reloaded.Ui<StackPanel>("Rows").Children[0];
            editRow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            reloaded.Ui<ComboBox>("KeyList").SelectedItem="7"; Click(reloaded,"Save");
            Assert(reloaded.Config.Phrases()["Verjüngung"].Key=="Shift+7","Same word, different game key");
            PickProfile(picker,"Druide");
            Assert(reloaded.Config.Phrases()["Verjüngung"].Key=="Shift+4","Copied binding remains isolated");
            reloaded.Ui<ComboBox>("Locale").SelectedIndex=1;
            Assert(picker.Items.Count==1 && !reloaded.Config.IsGameProfile,"Language profiles are independent");
            var input=reloaded.Ui<ComboBox>("Device");
            input.ItemsSource=new[]{"USB Microphone"}; input.SelectedIndex=0;
            Click(reloaded,"ProfileNew");
            reloaded.Ui<TextBox>("GameName").Text="Adventure";
            reloaded.Ui<TextBox>("GameProgram").Text="ExampleGame.exe";
            Capture(reloaded,"Profile-en",1064,781);Click(reloaded,"ProfileCancel");
            Click(reloaded,"New");
            reloaded.Ui<TextBox>("Input").Text="heal";
            reloaded.Ui<ComboBox>("KeyList").SelectedItem="4";
            reloaded.Ui<CheckBox>("ModShift").IsChecked=true;
            Capture(reloaded,"Shortcut-en",1064,781);
            reloaded.Ui<CheckBox>("ModCtrl").IsChecked=true;
            reloaded.Ui<CheckBox>("ModAlt").IsChecked=true;
            reloaded.Ui<ComboBox>("KeyList").SelectedItem="Page Up";
            Assert(reloaded.Ui<TextBlock>("ChordPreview").Text=="Ctrl + Shift + Alt + Page Up","English combined modifiers and key label");
            Click(reloaded,"Save");
            Assert(Settings.Read(L.Profile(dir)).Commands.Last().Key=="Ctrl+Shift+Alt+Bild auf","Language-independent chord storage");
            reloaded.Ui<ComboBox>("Locale").SelectedIndex=0;
            PickProfile(picker,"Magier"); Click(reloaded,"ProfileEdit");Click(reloaded,"ProfileDelete");Click(reloaded,"ProfileDelete");
            Assert(picker.Items.Count==3 && reloaded.Config.ProfileName=="Druide" && reloaded.Config.Commands.Single().Key=="Shift+4","Delete Mage keeps Druid and its commands");
            Click(reloaded,"ProfileEdit");Click(reloaded,"ProfileDelete");Click(reloaded,"ProfileDelete");
            Assert(picker.Items.Count==2 && File.ReadAllBytes(path).SequenceEqual(original),"Delete one profile only, default file unchanged");
            app.Shutdown();
        }
    }
}
