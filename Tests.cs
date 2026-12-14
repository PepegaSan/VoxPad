using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Globalization;
using System.Speech.Synthesis;
using System.Speech.Recognition;
using System.Speech.AudioFormat;
using System.Runtime.InteropServices;
using System.Collections.Generic;

namespace VoxPad
{
    internal static class Pruefung
    {
        static void Assert(bool ok, string what)
        {
            if (!ok) throw new Exception("Testfehler: " + what);
            Console.WriteLine("OK  "+what);
        }

        static void Capture(App ui, string file, int w, int h)
        {
            var root = (Grid)ui.View.Content;
            ui.Fit(new Size(w,h));
            root.Measure(new Size(w,h));
            root.Arrange(new Rect(0,0,w,h));
            root.UpdateLayout();
            var img = new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var c = visual.RenderOpen()) c.DrawRectangle(ui.View.Background,null,new Rect(0,0,w,h));
            img.Render(visual);
            img.Render(root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(img));
            using (var stream = File.Create(file+".png")) png.Save(stream);
        }
        static void Click(App ui,string name)
        {
            ui.Ui<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        static void Movement()
        {
            var log = new List<string>();
            PressDown send = delegate(string key,out Func<bool> up)
            {
                log.Add("+"+key);
                up=delegate { log.Add("-"+key); return true; };
                return Outcome.Delivered;
            };
            var keys=new HeldKeys();
            var commands = Settings.Default().Phrases();
            bool expired;
            keys.Apply(commands["vorwärts"],0,send);
            Assert(keys.Tick(80000,out expired) && !expired && log.Count==1 && keys.Held.Single().Key=="W","W bleibt ohne Wiederholung gedrückt");
            keys.Apply(commands["rechts"],81000,send);
            Assert(keys.Held.Count()==2 && String.Join(",",log)=="+W,+D","W + D gleichzeitig");
            keys.Apply(commands["rechts"],82000,send);
            Assert(keys.Held.Single().Key=="W" && log.Last()=="-D","Nur D loslassen");
            keys.Apply(commands["zurück"],83000,send);
            Assert(keys.Held.Single().Key=="S" && String.Join(",",log).EndsWith("-W,+S"),"Richtungswechsel");
            keys.Apply(commands["links"],84000,send);
            keys.Apply(commands["rechts"],85000,send);
            Assert(keys.Held.Count()==2 && String.Join(",",log).EndsWith("+A,-A,+D"),"Gegenrichtung A / D");
            keys.ReleaseAll(); keys.ReleaseAll();
            Assert(!keys.Any && log.Count==10 && log.Last()=="-D","Alle Tasten einmal freigeben");
            keys.Apply(new Binding("Sprint","W",3000),86000,send);
            Assert(keys.Tick(88999,out expired) && keys.Any && !expired,"Nach 2999 ms gehalten");
            Assert(keys.Tick(89000,out expired) && !keys.Any && expired && log.Last()=="-W","Nach 3 s losgelassen");
            keys.Apply(commands["vier"],90000,send);
            Assert(keys.Tick(90054,out expired) && keys.Any && !keys.Held.Any() && keys.Tick(90055,out expired) && !keys.Any,"Kurzes Tippen");
            int calls=0;
            keys.Apply(commands["links"],91000,delegate(string key,out Func<bool> up)
            {
                up=delegate {return ++calls>1;}; return Outcome.Delivered;
            });
            keys.Apply(commands["vorwärts"],92000,send);
            Assert(!keys.ReleaseAll() && log.Last()=="-W" && keys.Any && keys.ReleaseAll() && !keys.Any,"Freigabe trotz Fehler und Wiederholung");
        }

        static void Local()
        {
            string file = System.IO.Path.Combine(Environment.CurrentDirectory, "test-"+Guid.NewGuid().ToString("N")+".xml");
            try
            {
                var app = new Application();
                var ui = new App(file);
                Assert(ui.View.Title=="VoxPad 1.2","Fenstertitel VoxPad");
                Assert(Offline.NormalizeNumbers("{\"conf\":0,955,\"end\":1,25,\"text\":\"4,5\"}")==
                    "{\"conf\":0.955,\"end\":1.25,\"text\":\"4,5\"}","Decimal commas in native speech results");
                Assert(Offline.NormalizeNumbers("{\"conf\":1.0,\"start\":0.25}")==
                    "{\"conf\":1.0,\"start\":0.25}","Invariant JSON stays unchanged");
                Movement();
                Assert(ui.Config.Commands.Count==12, "Voreinstellungen");
                Assert(ui.Config.Phrases()["Tee"].Key=="T" && ui.Config.Phrases()["vier"].Key=="4", "T und vier");
                Assert(ui.Config.Check(new Binding("TEE","G"),null)!=null, "Gleichlautende Befehle abweisen");
                Assert(ui.Config.Check(new Binding("Mikrofon aus","M"),null)!=null, "Stoppbefehl reserviert");
                Assert(ui.Config.Check(new Binding("Befehl","F8"),null)!=null, "F8 reserviert");
                Assert(ui.Config.Check(new Binding("4","1"),null)!=null, "Zahlen als Wörter");
                Assert(ui.Config.Check(new Binding("Befehl 1","X"),null)!=null, "Ungültige Eingabe");
                Assert(ui.Config.Check(new Binding("Karte öffnen","M"),null)==null, "Mehrere Wörter");
                var cmd = ui.Config.Phrases()["vier"];
                var word = new Heard { Command=cmd, Confidence=.8f };
                int times=0;
                Func<string,Outcome> send = k => { times++; return Outcome.Delivered; };
                Assert(Decision.Evaluate(word,60,false,true,send)==Outcome.Preview && times==0,"Testmodus ohne Ausgabe");
                Assert(Decision.Evaluate(word,60,true,false,send)==Outcome.Inactive && times==0,"Falscher Fokus ohne Ausgabe");
                Assert(Decision.Evaluate(word,90,true,true,send)==Outcome.Weak && times==0,"Niedrige Konfidenz ohne Ausgabe");
                Assert(Decision.Evaluate(new Heard { Stop=true },95,true,true,send)==Outcome.Stop && times==0,"Sprachstopp");
                Assert(Decision.Evaluate(word,60,true,true,send)==Outcome.Delivered && times==1,"Eine simulierte Ausgabe bei aktivem Ziel");
                Assert(Marshal.SizeOf(typeof(Keyboard.Input))==(IntPtr.Size==8 ? 40 : 28),"Größe INPUT");
                foreach (var pair in Keyboard.Keys)
                {
                    var p = Keyboard.Build(pair.Value,0);
                    if (p==null || p[0].body.key.scan==0 || p[1].body.key.scan!=p[0].body.key.scan || p[1].body.key.flags!=(p[0].body.key.flags | 2)) throw new Exception("Scan: "+pair.Key);
                }
                Assert(Keyboard.Build(52,0)[0].body.key.scan==5 && Keyboard.Build(84,0)[0].body.key.scan==0x14,"Scans 4 und T");
                Assert(Keyboard.Build(0x26,0)[0].body.key.flags==9,"Pfeiltaste mit erweitertem Scancode");
                Capture(ui,"Start",958,761);
                ui.ProcessWord(word);
                ui.ProcessWord(new Heard {Command=ui.Config.Phrases()["vorwärts"],Confidence=.83f});
                ui.ProcessWord(new Heard {Command=ui.Config.Phrases()["rechts"],Confidence=.82f});
                Assert(ui.Ui<TextBlock>("Held").Text=="W + D","Halten in der Vorschau");
                Capture(ui,"Treffer",958,761);
                ui.ProcessWord(new Heard {Release=true,Confidence=.25f});
                Assert(ui.Ui<TextBlock>("Held").Text=="–","Stopp auch unter der Schwelle");
                Click(ui,"Prefix");
                Click(ui,"New");
                ui.Ui<TextBox>("Input").Text="Inventar";
                ui.Ui<ComboBox>("KeyList").SelectedItem="I";
                ui.Ui<ComboBox>("ActionList").SelectedItem=Binding.Actions[3000];
                Capture(ui,"Bearbeiten",958,761);
                Click(ui,"Save");
                ui.Ui<Slider>("Threshold").Value=72;
                var loaded = Settings.Read(file);
                Assert(loaded.Threshold==72 && loaded.Prefix && loaded.Commands.Count==13 && loaded.Phrases()["Taste Inventar"].Key=="I" && loaded.Phrases()["Taste Inventar"].Duration==3000 && loaded.Phrases()["Taste vorwärts"].Duration==-1,"Speichern und erneutes Laden");
                Assert(!loaded.Phrases().ContainsKey("vier") && loaded.Phrases().ContainsKey("Taste vier"),"Nur mit Vorsatz");
                ((Button)ui.Ui<StackPanel>("Rows").Children[12]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Click(ui,"Remove"); Click(ui,"Remove");
                Assert(Settings.Read(file).Commands.Count==12,"Entfernen");
                Click(ui,"Game");
                Capture(ui,"Spiel",814,569);
                Click(ui,"Help");
                Capture(ui,"Hilfe",958,667);
                File.WriteAllText(file,"<!DOCTYPE a [<!ENTITY x SYSTEM 'file:///bad'>]><a/>");
                bool blocked=false;
                try { Settings.Read(file); } catch { blocked=true; }
                Assert(blocked,"Ungültige Konfiguration ablehnen");
                app.Shutdown();
            }
            finally { if (File.Exists(file)) File.Delete(file); }
        }

        static CultureInfo De { get {return L.SpeechCulture;} }
        static MemoryStream Make(SpeechSynthesizer synth, params string[] sentences)
        {
            var ms = new MemoryStream();
            synth.SetOutputToWaveStream(ms);
            var prompt = new PromptBuilder(De);
            prompt.AppendBreak(TimeSpan.FromMilliseconds(250));
            foreach (var sentence in sentences)
            {
                prompt.AppendText(sentence);
                prompt.AppendBreak(TimeSpan.FromMilliseconds(700));
            }
            synth.Speak(prompt); synth.SetOutputToNull();
            ms.Position=0;
            return ms;
        }
        static void Audio()
        {
            using (var synth = new SpeechSynthesizer())
            {
                synth.SelectVoiceByHints(VoiceGender.Female,VoiceAge.Adult,0,De);
                Console.WriteLine(synth.Voice.Name);
                foreach (bool prefix in new[]{ false, true })
                {
                    var cfg = Settings.Default();
                    cfg.Prefix = prefix;
                    using (var engine=new Listener(cfg))
                    {
                        var heard = new List<string>();
                        bool began = false;
                        int hits=0;
                        using (var finished = new ManualResetEvent(false))
                        using (var ms=Make(synth,cfg.Commands.Select(b=>b.Phrase(prefix)).Concat(new[]{Settings.ReleaseWord,Settings.StopWord}).ToArray()))
                        {
                            engine.Began += delegate { began=true; };
                            engine.Recognized += delegate(Heard item)
                            {
                                string key = item.Stop ? "STOP" : item.Release ? "FREI" : item.Command.Key;
                                Console.WriteLine("  {0} → {1}    {2:P1}   {3}",item.Phrase,key,item.Confidence,began ? "ok" : "kein Start");
                                heard.Add(key);
                                if (began && (item.Confidence>=cfg.Threshold/100f || item.Stop || item.Release)) hits++;
                                began=false;
                            };
                            engine.Ended += delegate(Exception err) { if(err!=null) Console.WriteLine(err); finished.Set(); };
                            engine.Engine.SetInputToWaveStream(ms);
                            engine.Engine.RecognizeAsync(RecognizeMode.Multiple);
                            Assert(finished.WaitOne(25000),"Audioende");
                            var expected = cfg.Commands.Select(b=>b.Key).Concat(new[]{"FREI","STOP"}).ToList();
                            Console.WriteLine("Erkannt und über Schwelle: "+hits+" / "+expected.Count);
                            Assert(expected.SequenceEqual(heard) && hits==expected.Count,"Alle Befehle " + (prefix ? "mit" : "ohne") + " Vorsatz");
                        }
                    }
                }
            }
        }

        sealed class TestTarget : Target
        {
            public bool Active = true, ChangeWindow;
            public readonly List<string> Log = new List<string>();
            internal override bool IsActive { get { return Active; } }
            internal override bool Exists { get { return true; } }
            internal override Outcome SendDown(string key,out Func<bool> up)
            {
                Log.Add("+"+key);
                up=delegate { Log.Add("-"+key); return true; };
                if (ChangeWindow) Active=false;
                return Outcome.Delivered;
            }
        }

        static void SimulatedGame(App ui,SpeechSynthesizer synth,bool change)
        {
            var target=new TestTarget { ChangeWindow=change };
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(50) };
            var start=DateTime.UtcNow;
            using (var ms=Make(synth,"vorwärts","rechts","Stopp","links",Settings.StopWord))
            {
                var current = new Listener(ui.Config);
                ui.BeginListening(current,delegate
                {
                    current.Engine.SetInputToWaveStream(ms);
                    current.Engine.RecognizeAsync(RecognizeMode.Multiple);
                },target);
                timer.Tick += delegate
                {
                    if (ui.Ui<TextBlock>("State").Text=="Mikrofon aus" || (DateTime.UtcNow-start).TotalSeconds>15)
                        frame.Continue=false;
                };
                timer.Start();
                Dispatcher.PushFrame(frame);
                timer.Stop();
                string log=String.Join(",",target.Log);
                Assert(log==(change ? "+W,-W" : "+W,+D,-W,-D,+A,-A"),"Testfenster " + (change ? "mit Fokuswechsel " : "mit Sprachstopp ") + log);
                Assert(ui.Ui<TextBlock>("Held").Text=="–" && ui.Ui<TextBlock>("State").Text=="Mikrofon aus","Keine Taste bleibt nach dem Stopp aktiv");
            }
        }

        static void Integration()
        {
            var app = new Application();
            var ui = new App(System.IO.Path.Combine(Environment.CurrentDirectory, "test-"+Guid.NewGuid().ToString("N")+".xml"));
            using (var synth = new SpeechSynthesizer())
            {
                synth.SelectVoiceByHints(VoiceGender.Female,VoiceAge.Adult,0,De);
                foreach (string command in new[] {"vier", "T"})
                {
                    var frame = new DispatcherFrame();
                    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
                    var start = DateTime.UtcNow;
                    using (var ms=Make(synth,command,Settings.StopWord))
                    {
                        var current = new Listener(ui.Config);
                        ui.BeginListening(current,delegate
                        {
                            current.Engine.SetInputToWaveStream(ms);
                            current.Engine.RecognizeAsync(RecognizeMode.Multiple);
                        });
                        Assert(ui.Ui<TextBlock>("State").Text=="Testmodus aktiv","Testmodus gestartet");
                        timer.Tick += delegate
                        {
                            if (ui.Ui<TextBlock>("State").Text=="Mikrofon aus" || (DateTime.UtcNow-start).TotalSeconds>15)
                                frame.Continue=false;
                        };
                        timer.Start();
                        Dispatcher.PushFrame(frame);
                        timer.Stop();
                        Assert(ui.Ui<TextBlock>("Result").Text.StartsWith("Mikrofon aus"),"Sprachstopp in der Oberfläche");
                        Assert(ui.Ui<TextBlock>("LastKey").Text==(command=="vier" ? "4":"T") && ui.Ui<TextBlock>("Confidence").Text.Length>0, "Audio bis Tastenanzeige "+command);
                    }
                }
                SimulatedGame(ui,synth,false);
                SimulatedGame(ui,synth,true);
            }
            app.Shutdown();
        }

        static byte[] Pcm(SpeechSynthesizer synth,string sentence)
        {
            using(var ms=new MemoryStream())
            {
                synth.SetOutputToAudioStream(ms,new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
                var p=new PromptBuilder(De); p.AppendText(sentence); synth.Speak(p);synth.SetOutputToNull();
                return ms.ToArray();
            }
        }
        static void Feed(Listener l,byte[] pcm,double factor)
        {
            for(int i=0;i<15;i++) l.Feed(new byte[640]);
            for(int start=0;start<pcm.Length;start+=640)
            {
                byte[] chunk=new byte[640];
                for(int j=0;j<640 && start+j+1<pcm.Length;j+=2)
                {
                    int v=(int)Math.Round(factor*BitConverter.ToInt16(pcm,start+j));
                    chunk[j]=(byte)v;chunk[j+1]=(byte)(v>>8);
                }
                l.Feed(chunk);
            }
            for(int i=0;i<32;i++) l.Feed(new byte[640]);
        }
        static void VoskTest()
        {
            OfflineFiles.Root=Path.Combine(Environment.CurrentDirectory,"Modell-Test");
            var cfg=Settings.Default();
            using(var synth=new SpeechSynthesizer())
            {
                synth.SelectVoiceByHints(VoiceGender.Female,VoiceAge.Adult,0,De);
                foreach(bool prefix in new[]{false,true})
                {
                    cfg.Prefix=prefix;
                    using(var s=new Listener(cfg,true))
                    {
                        Assert(s.Missing.Length==0,"Vosk-Wortschatz");
                        string key="";
                        var observed=new List<string>();
                        s.Recognized+=delegate(Heard item){
                            key=item.Release ? "FREI" : item.Stop ? "AUS" : item.Command.Key;
                            Console.Write(" -> "+key+" "+item.Confidence.ToString("P0"));
                            if(item.Confidence>=cfg.Threshold/100f||item.Stop||item.Release) observed.Add(key);
                        };
                        s.Rejected+=candidate=>Console.Write(" [verworfen: "+candidate+"]");
                        foreach(string command in cfg.Commands.Select(b=>b.Phrase(prefix)).Concat(new[]{"Stopp","Mikrofon aus"}))
                        {
                            Console.Write(command);
                            Feed(s,Pcm(synth,command),1.0);Console.WriteLine();
                        }
                        string actual=String.Join(",",observed);
                        Console.WriteLine("Alle: "+actual);
                        Assert(actual=="1,2,3,4,5,T,W,A,S,D,M,Leertaste,FREI,AUS","Alle 14 Befehle in Vosk");
                        foreach(var rate in new[]{0,-2,2})
                        {
                            synth.Rate=rate;
                            foreach(var gain in new[]{1.0,0.07,0.02})
                            {
                                key="";
                                Console.Write("vier, Tempo "+rate+" / Faktor "+gain);
                                Feed(s,Pcm(synth,prefix?"Taste vier":"vier"),gain);Console.WriteLine();
                                if(key!="4") throw new Exception("Leise vier nicht erkannt");
                            }
                        }
                        synth.Rate=0;
                        foreach(var t in new[]{"vier vier vier","Hallo","Wie geht es dir","eins zwei drei","ja","nein","vier","wir","weiter","Guten Morgen","bitte","Tee"})
                        {
                            key="";
                            Console.Write(t);Feed(s,Pcm(synth,t),1.0);Console.WriteLine();
                            string expected=prefix ? "" : (t=="Tee" ? "T" : (t=="vier"||t=="vier vier vier" ? "4" : ""));
                            if(key!=expected) throw new Exception("Unerwartete Ausgabe bei "+t);
                        }
                    }
                }
            }
        }

        static void Pipeline()
        {
            OfflineFiles.Root=Path.Combine(Environment.CurrentDirectory,"Modell-Test");
            var application=new Application();
            string dir=Path.Combine(Environment.CurrentDirectory,"profile-"+Guid.NewGuid().ToString("N"));
            var ui=new App(L.Profile(dir));
            foreach(bool english in new[]{ false,true,false })
            using(var synth=new SpeechSynthesizer())
            {
                ui.Ui<ComboBox>("Locale").SelectedIndex=english ? 1 : 0;
                synth.SelectVoiceByHints(VoiceGender.Female,VoiceAge.Adult,0,De);
                var test=Pcm(synth,L.T("vier","four"));
                var other=Pcm(synth,L.T("Hallo","hello"));
                foreach(bool vosk in new[]{true,false})
                {
                    Console.WriteLine(vosk ? "Vosk" : "Windows");
                    var current=new Listener(ui.Config,vosk);
                    ui.BeginListening(current,current.Prepare);
                    var frame=new DispatcherFrame();
                    var limit=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(50)};
                    var before=DateTime.UtcNow;
                    var samples=new List<byte>();
                    samples.AddRange(new byte[9600]);
                    samples.AddRange(test);
                    samples.AddRange(new byte[32000]);
                    if(vosk) samples.AddRange(other);
                    samples.AddRange(new byte[32000]);
                    byte[] pcm=samples.ToArray();
                    int pos=0;
                    var feed=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(14)};
                    feed.Tick+=delegate
                    {
                        if(pos>=pcm.Length) {feed.Stop();return;}
                        byte[] block=new byte[640];
                        Buffer.BlockCopy(pcm,pos,block,0,Math.Min(640,pcm.Length-pos));
                        current.Feed(block);pos+=640;
                    };
                    feed.Start();
                    limit.Tick+=delegate
                    {
                        if(pos>=pcm.Length || (DateTime.UtcNow-before).TotalSeconds>9) frame.Continue=false;
                    };
                    limit.Start();Dispatcher.PushFrame(frame);feed.Stop();limit.Stop();
                    Console.WriteLine(ui.Ui<TextBlock>("LastWord").Text+" "+ui.Ui<TextBlock>("Result").Text);
                    bool hit=ui.Ui<TextBlock>("LastKey").Text=="4" && ui.Ui<TextBlock>("ResultLabel").Text==L.T("TREFFER 1","MATCH 1");
                    if(vosk) Capture(ui,"Eingang",998,781);
                    Click(ui,"Start");
                    Assert(hit,"PCM input to first match · "+L.Code);
                }
            }
            application.Shutdown();
        }

        static void ProfileTest()
        {
            string dir=Path.Combine(Environment.CurrentDirectory,"profile-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            L.English=false;
            var application=new Application();
            var german=Settings.Default();
            german.Threshold=33;
            german.Commands.Add(new Binding("Inventar","I",3000));
            german.Save(L.Profile(dir));
            var ui=new App(L.Profile(dir));
            var locale=ui.Ui<ComboBox>("Locale");
            string path=L.Profile(dir);
            var initial=File.ReadAllText(path);
            locale.SelectedIndex=1;
            Assert(L.English && ui.Config.Commands.Count==12 && ui.Config.Threshold==60,"Switch to English");
            Assert(ui.Config.Phrases()["forward"].Key=="W" && ui.Config.Phrases()["four"].Key=="4" && ui.Config.Phrases()["tea"].Key=="T","English bindings");
            Assert(ui.Config.Check(new Binding("stop","Z"),null)!=null && ui.Config.Check(new Binding("microphone off","Z"),null)!=null,"Reserved commands");
            Assert((string)ui.Ui<Button>("Game").Content=="Game mode" && ui.Ui<TextBlock>("State").Text=="Microphone off","English controls");
            // Use a generic input label for documentation images.
            var inputs=ui.Ui<ComboBox>("Device");
            inputs.ItemsSource=new[]{"USB Microphone"}; inputs.SelectedIndex=0;
            Capture(ui,"English",1064,781);
            Click(ui,"New");
            ui.Ui<TextBox>("Input").Text="inventory";
            ui.Ui<ComboBox>("KeyList").SelectedItem="Space";
            ui.Ui<ComboBox>("ActionList").SelectedItem="3 seconds";
            Capture(ui,"English-editor",1064,781);
            Click(ui,"Save");
            Assert(ui.Config.Commands.Last().Key=="Leertaste" && ui.Config.Commands.Last().Duration==3000,"English key picker and duration");
            Click(ui,"Help");
            Capture(ui,"English-help",1064,781);
            Click(ui,"GotIt");
            Click(ui,"Prefix");
            Assert(ui.Config.Phrases().ContainsKey("key four"),"English prefix");
            locale.SelectedIndex=0;
            Assert(!L.English && ui.Config.Phrases()["Inventar"].Duration==3000 && ui.Config.Threshold==33,"Restore German profile");
            Assert(File.ReadAllText(path)==initial,"Existing profile unchanged");
            Assert((string)ui.Ui<Button>("Game").Content=="Spielmodus","German controls");
            Capture(ui,"German",1064,781);
            locale.SelectedIndex=1;
            Assert(ui.Config.Prefix && ui.Config.Phrases()["key inventory"].Duration==3000,"Restore English profile");
            L.English=false; L.Load(dir);
            Assert(L.English,"Persist language choice");
            application.Shutdown();
        }

        static void EnglishAudio()
        {
            OfflineFiles.Root=Path.Combine(Environment.CurrentDirectory,"Modell-Test");
            L.English=true;
            var cfg=Settings.Default();
            using(var synth=new SpeechSynthesizer())
            {
                var voices=synth.GetInstalledVoices().Where(x=>x.Enabled && x.VoiceInfo.Culture.Name=="en-US").Select(x=>x.VoiceInfo.Name).ToList();
                Assert(voices.Count>0,"English desktop voice installed");
                foreach(string voice in voices)
                {
                    synth.SelectVoice(voice);
                    Console.WriteLine(voice);
                    foreach(bool prefix in new[]{false,true})
                    {
                        cfg.Prefix=prefix;
                        using(var s=new Listener(cfg,true))
                        {
                            Assert(s.Missing.Length==0,"US English vocabulary "+s.Missing);
                            var observed=new List<string>();
                            s.Recognized+=delegate(Heard item){
                                string key=item.Release ? "STOP" : item.Stop ? "OFF" : item.Command.Key;
                                Console.Write(" -> "+key+" "+item.Confidence.ToString("P0"));
                                if(item.Confidence>=cfg.Threshold/100f||item.Stop||item.Release) observed.Add(key);
                            };
                            s.Rejected+=candidate=>Console.Write(" [rejected: "+candidate+"]");
                            foreach(string command in cfg.Commands.Select(b=>b.Phrase(prefix)).Concat(new[]{"stop","microphone off"}))
                            {
                                Console.Write(command);
                                Feed(s,Pcm(synth,command),1.0);Console.WriteLine();
                            }
                            Console.WriteLine("Matches: "+String.Join(",",observed));
                            Assert(String.Join(",",observed)=="1,2,3,4,5,T,W,A,S,D,M,Leertaste,STOP,OFF","All 14 commands, prefix = "+prefix);
                            observed.Clear();
                            foreach(string command in new[]{"hello","good morning","yes","no","test","four","one two three","how are you","tea"})
                            {
                                Console.Write(command);Feed(s,Pcm(synth,command),1.0);Console.WriteLine();
                            }
                            Assert(String.Join(",",observed)==(prefix ? "" : "4,T"),"Conversation words and prefix filtering");
                        }
                    }
                }
            }
        }

        [STAThread] static int Main(string[] args)
        {
            try
            {
                if (args.Contains("--profiles")) ProfileTest();
                else if (args.Contains("--english")) EnglishAudio();
                else if (args.Contains("--signal")) Pipeline();
                else if (args.Contains("--vosk")) VoskTest();
                else if (args.Contains("--sprache")) { Audio(); Integration(); }
                else Local();
                return 0;
            }
            catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
