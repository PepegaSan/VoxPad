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
    internal static partial class Pruefung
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
                Assert(ui.View.Title=="VoxPad "+typeof(App).Assembly.GetName().Version.ToString(3),"Fenstertitel VoxPad");
                Assert(Offline.NormalizeNumbers("{\"conf\":0,955,\"end\":1,25,\"text\":\"4,5\"}")==
                    "{\"conf\":0.955,\"end\":1.25,\"text\":\"4,5\"}","Decimal commas in native speech results");
                Assert(Offline.NormalizeNumbers("{\"conf\":1.0,\"start\":0.25}")==
                    "{\"conf\":1.0,\"start\":0.25}","Invariant JSON stays unchanged");
                Movement();
                TestChords();
                Assert(ui.Config.Commands.Count==12, "Voreinstellungen");
                Assert(ui.Config.Phrases()["Tee"].Key=="T" && ui.Config.Phrases()["vier"].Key=="4", "T und vier");
                Assert(ui.Config.Phrases()["Nummer vier"].Key=="4" && ui.Config.Phrases()["nach rechts"].Key=="D","Längere Alternativen");
                Assert(!ui.Config.Phrases().ContainsKey("Nummer sechs"),"Keine zusätzlichen Tasten");
                var manual=new Binding("Nummer vier","M");
                ui.Config.Commands.Add(manual);
                Assert(ui.Config.Phrases()["Nummer vier"]==manual,"Eigene Befehle haben Vorrang");
                ui.Config.Commands.Remove(manual);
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
                Assert(Decision.Evaluate(new Heard { Stop=true },95,true,true,send)==Outcome.Ignored && times==0,"Keine Sprachabschaltung im Spiel");
                Assert(Decision.Evaluate(new Heard { Stop=true },95,false,true,send)==Outcome.Stop && times==0,"Sprachabschaltung im Testmodus");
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
                Assert(!ui.Config.QuietSpeech,"Quiet speech is opt-in");
                Click(ui,"QuietSpeech");
                Assert(Settings.Read(file).QuietSpeech && ui.Config.Threshold==60,"Quiet speech saves without changing confidence");
                Assert(GameProfile.From(ui.Config,"Test","Wow",false).QuietSpeech,"Quick start and automatic profiles inherit input sensitivity");
                Capture(ui,"Leise",1064,781);
                ui.Ui<ComboBox>("EngineKind").SelectedIndex=1;
                Assert(ui.Ui<Button>("QuietSpeech").Visibility==Visibility.Collapsed,"Quiet speech hidden on Windows speech");
                ui.Ui<ComboBox>("EngineKind").SelectedIndex=0;
                Assert(ui.Ui<Button>("QuietSpeech").Visibility==Visibility.Visible && ui.Config.QuietSpeech,"Remember Vosk sensitivity");
                Click(ui,"QuietSpeech");
                Assert(!Settings.Read(file).QuietSpeech,"Return to normal sensitivity");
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
                Assert(!loaded.Phrases().ContainsKey("vier") && !loaded.Phrases().ContainsKey("Nummer vier") && loaded.Phrases().ContainsKey("Taste vier"),"Nur mit Vorsatz");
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
            public bool Active = true, ChangeWindow, Closed;
            public readonly List<string> Log = new List<string>();
            public readonly HashSet<int> Down = new HashSet<int>();
            public readonly Queue<int> Accept = new Queue<int>();
            public readonly List<int> Batches = new List<int>();
            readonly Keyboard.Output fake;
            readonly Dictionary<int,string> labels=new Dictionary<int,string>();
            readonly Dictionary<int,int> codes=new Dictionary<int,int>();

            internal TestTarget()
            {
                var all=new Dictionary<string,int>(Keyboard.Keys) { {"Win",0x5B},{"Ctrl",0xA2},{"Shift",0xA0},{"Alt",0xA4} };
                foreach(var pair in all)
                {
                    int scan=Scan(Keyboard.Build(pair.Value,0)[0]);
                    codes[scan]=pair.Value; labels[scan]=pair.Key;
                }
                fake=new Keyboard.Output(Down.Contains,Write);
            }
            static int Scan(Keyboard.Input i) {return i.body.key.scan+(int)(i.body.key.flags&1)*256;}
            int Write(Keyboard.Input[] batch)
            {
                Batches.Add(batch.Length);
                int count=Accept.Count==0 ? batch.Length : Math.Min(Accept.Dequeue(),batch.Length);
                foreach(var i in batch.Take(count))
                {
                    int scan=Scan(i);
                    bool up=(i.body.key.flags&2)!=0;
                    if(up) Down.Remove(codes[scan]); else Down.Add(codes[scan]);
                    Log.Add((up?"-":"+")+labels[scan]);
                }
                if(ChangeWindow) Active=false;
                return count;
            }
            internal override bool IsActive { get { return Active; } }
            internal override bool Exists { get { return !Closed; } }
            internal override Outcome SendDown(string key,out Func<bool> up)
            {
                return fake.Press(key,0,()=>Active,out up);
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
                Assert(log==(change ? "+W,-W" : "+W,+D,-W,-D,+A,-A"),"Testfenster " + (change ? "mit Fokuswechsel " : "bis zum Streamende ") + log);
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
                    Assert(!ui.Ui<Button>("QuietSpeech").IsEnabled,"No input sensitivity change during a live session");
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
                    ui.Stop();
                    int late=0;
                    current.Level+=delegate { late++; };
                    Feed(current,test,1.0);
                    current.Dispose();
                    Assert(late==0,"Late audio ignored after stop");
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
            Click(ui,"History"); Capture(ui,"History-en",1064,781); Click(ui,"HistoryBack");
            Click(ui,"Train"); Click(ui,"TrainAll");
            Assert(ui.Ui<TextBlock>("TrainBadge").Text=="12 selected","English training list");
            Capture(ui,"Training-en",1064,781);
            Click(ui,"TrainCancel");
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

        static void Pump(int milliseconds)
        {
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(milliseconds)};
            timer.Tick+=delegate {frame.Continue=false;};
            timer.Start(); Dispatcher.PushFrame(frame); timer.Stop();
        }

        static void Sample(Action<byte[]> send,byte[] pcm)
        {
            for(int p=0;p<pcm.Length;p+=640)
            {
                var frame=new byte[640];
                Buffer.BlockCopy(pcm,p,frame,0,Math.Min(640,pcm.Length-p));
                send(frame);
            }
            for(int i=0;i<30;i++) send(new byte[640]);
            Pump(25);
        }

        static void TrainSynthetic(App ui,SpeechSynthesizer synth,Binding[] requested)
        {
            Action<byte[]> send=null;
            using(var mock=new MemoryStream())
            {
                ui.BeginTraining((receive,error)=>{send=receive;return mock;});
                Assert(send!=null,"Synthetic input connected");
                foreach(var b in requested)
                {
                    string phrase=Binding.Spoken(b.Phrase(ui.Config.Prefix));
                    foreach(int rate in new[]{0,-1,1})
                    {
                        synth.Rate=rate;
                        if(ui.Ui<TextBlock>("TrainWord").Text!=L.Quote(phrase))
                            throw new Exception("Prompt mismatch, expected "+phrase+" got "+ui.Ui<TextBlock>("TrainWord").Text+" "+ui.Ui<TextBlock>("TrainHint").Text);
                        Sample(send,Pcm(synth,phrase));
                        if(b.Word=="vier" && rate==0) Capture(ui,"Training-active",1064,781);
                    }
                    synth.Rate=0;
                }
                Assert(!mock.CanRead && (string)ui.Ui<Button>("TrainAction").Content=="Speichern","Input closed before saving");
                Click(ui,"TrainAction");
            }
        }

        static void RepeatTraining(App ui,SpeechSynthesizer synth,string path,WordPatterns original)
        {
            // Recreate a 1.3 file in the disposable test profile.
            using(var writer=new BinaryWriter(File.Create(path)))
            {
                writer.Write(0x56500101);
                writer.Write(original.Words.Count);
                foreach(var word in original.Words)
                {
                    writer.Write(word.Key);
                    foreach(var sample in word.Value)
                    {
                        writer.Write(sample.Length);
                        foreach(var frame in sample) foreach(float value in frame) writer.Write(value);
                    }
                }
            }
            var oldBytes=File.ReadAllBytes(path);
            Assert(WordPatterns.Load(path,ui.Config).Count("vier")==3,"Load version 1.3 samples");
            Click(ui,"Train"); Click(ui,"TrainNone");
            var four=ui.Ui<StackPanel>("TrainList").Children.OfType<CheckBox>().Single(c=>((Binding)c.Tag).Word=="vier");
            four.IsChecked=true;four.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Action<byte[]> send=null;
            MemoryStream input=null;
            int starts=0;
            ui.BeginTraining((receive,error)=>{ starts++;send=receive;return input=new MemoryStream(); });
            Assert(ui.Ui<TextBlock>("TrainKey").Text.Contains("Runde 2"),"Next round number");
            foreach(int rate in new[]{3,4,5})
            {
                synth.Rate=rate;
                Sample(send,Pcm(synth,"vier"));
            }
            Assert(!input.CanRead && oldBytes.SequenceEqual(File.ReadAllBytes(path)),"Completing a round leaves the saved file untouched until Save");
            Assert(ui.Ui<TextBlock>("TrainBadge").Text=="Mikrofon aus" && !ui.Ui<TextBlock>("TrainDevice").Text.Contains("Mikrofon an"),"Microphone status after each round");
            Assert(ui.Ui<TextBlock>("TrainKey").Text.Contains("6 "), "Preview total before append");
            Capture(ui,"Training-append",1064,781);
            Click(ui,"TrainMore");
            Assert(starts==2 && input.CanRead && ui.Ui<TextBlock>("TrainKey").Text.Contains("Runde 3"),"Save and repeat restarts the same selection");
            Assert(WordPatterns.Load(path,ui.Config).Count("vier")==6,"First append preserves legacy data");
            foreach(int rate in new[]{-3,-4,-5})
            {
                synth.Rate=rate;
                Sample(send,Pcm(synth,"vier"));
            }
            Assert(!input.CanRead,"Second round completed");
            Click(ui,"TrainMore");
            var nine=File.ReadAllBytes(path);
            Assert(starts==3 && input.CanRead && WordPatterns.Load(path,ui.Config).Count("vier")==9,"Second append creates nine samples");
            synth.Rate=0;Sample(send,Pcm(synth,"vier"));Click(ui,"TrainAgain");Click(ui,"TrainCancel");
            Assert(!input.CanRead && nine.SequenceEqual(File.ReadAllBytes(path)),"Retry and cancel leave all previous rounds unchanged");
            var updated=WordPatterns.Load(path,ui.Config);
            foreach(var pair in original.Words)
            {
                var samples=updated.Words[pair.Key];
                Assert(samples.Count==(pair.Key=="vier"?9:3) &&
                    pair.Value.SelectMany(a=>a).SelectMany(a=>a).SequenceEqual(samples.Take(3).SelectMany(a=>a).SelectMany(a=>a)),
                    "Preserved original voice features for "+pair.Key);
            }
            Click(ui,"Train");
            Capture(ui,"Training-counts",1064,781);
            Click(ui,"TrainCancel");
            foreach(int rate in new[]{0,4,-4})
            {
                synth.Rate=rate;
                float confidence=0;
                Assert(updated.Resolve("[unk]",false,Pcm(synth,"vier"),ref confidence)=="vier","Match saved pronunciation at rate "+rate);
            }
            synth.Rate=0;
            var incomplete=new WordPatterns();
            incomplete.Add("vier",WordSound.Extract(Pcm(synth,"vier")));
            bool blocked=false;
            try { incomplete.AppendTo(path); } catch(InvalidDataException) { blocked=true; }
            Assert(blocked && nine.SequenceEqual(File.ReadAllBytes(path)),"Incomplete round cannot overwrite saved training");
            var complete=new WordPatterns();
            complete.Words["vier"]=original.Words["vier"];
            using(var locked=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                blocked=false;
                try { complete.AppendTo(path); } catch(IOException) { blocked=true; }
                Assert(blocked && nine.SequenceEqual(File.ReadAllBytes(path)),"Save failure leaves previous patterns unchanged");
            }
            string retry=path+".retry";
            File.Copy(path,retry);
            complete.AppendTo(retry);
            Assert(WordPatterns.Load(retry,ui.Config).Count("vier")==12,"Retry appends exactly one round");
            var damaged=oldBytes.Take(oldBytes.Length-1).ToArray();
            File.WriteAllBytes(path,damaged);
            Click(ui,"Train");Click(ui,"TrainAll");
            Assert(!ui.Ui<Button>("TrainAction").IsEnabled && ui.Ui<TextBlock>("TrainHint").Text.Contains("unverändert"),"Damaged profile protected in picker");
            Click(ui,"TrainCancel");
            blocked=false;
            try { complete.AppendTo(path); } catch(IOException) { blocked=true; } catch(InvalidDataException) { blocked=true; }
            Assert(blocked && damaged.SequenceEqual(File.ReadAllBytes(path)),"Damaged file is not replaced on save");
            File.WriteAllBytes(path,nine);
        }

        static void TrainingTest()
        {
            OfflineFiles.Root=Path.Combine(Environment.CurrentDirectory,"Modell-Test");
            var app=new Application();
            string dir=Path.Combine(Environment.CurrentDirectory,"profile-"+Guid.NewGuid().ToString("N"));
            string path=WordPatterns.Filename(dir,false);
            var settings=Settings.Default();
            settings.Commands.Add(new Binding("sechs","6"));
            settings.Commands.Add(new Binding("Karte öffnen","I"));
            settings.Save(L.Profile(dir));
            var ui=new App(L.Profile(dir));
            var devices=ui.Ui<ComboBox>("Device");
            devices.ItemsSource=new[]{"Synthetic input"};devices.SelectedIndex=0;
            Click(ui,"Train");
            var list=ui.Ui<StackPanel>("TrainList");
            Assert(list.Children.Count==14 && ui.Ui<TextBlock>("TrainBadge").Text=="4 ausgewählt","Training for every binding including phrases");
            Capture(ui,"Training-de",1064,781);
            Click(ui,"TrainAll");
            Assert(list.Children.OfType<CheckBox>().All(c=>c.IsChecked==true),"Select all");
            Click(ui,"TrainNone");
            Assert(!ui.Ui<Button>("TrainAction").IsEnabled,"No training without a choice");
            Click(ui,"TrainCancel");
            using(var synth=new SpeechSynthesizer())
            {
                synth.SelectVoiceByHints(VoiceGender.Female,VoiceAge.Adult,0,De);
                TestFricatives(synth);
                TestStarfireSpeech(synth);
                Click(ui,"Train");
                var mock=new MemoryStream();
                Action<byte[]> send=null;
                ui.BeginTraining((receive,error)=>{send=receive;return mock;});
                Sample(send,Pcm(synth,"vier"));
                Click(ui,"TrainAgain");
                Assert(ui.Ui<TextBlock>("TrainStep").Text.EndsWith("1 / 3"),"Retry a single word");
                Click(ui,"TrainCancel");
                Assert(!mock.CanRead && !File.Exists(path),"Cancel stops capture and stores nothing");
                Click(ui,"Train");Click(ui,"TrainAll");
                TrainSynthetic(ui,synth,ui.Config.Commands.ToArray());
                var saved=WordPatterns.Load(path,ui.Config);
                Assert(saved.Words.Count==14 && saved.Words.ContainsKey("tee") && saved.Words.ContainsKey("karte öffnen"),"Voice pattern round trip");
                RepeatTraining(ui,synth,path,saved);
                Click(ui,"Train");Capture(ui,"Training-saved",1064,781);
                Click(ui,"TrainNone");
                var first=(CheckBox)list.Children[0];
                first.IsChecked=true;first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                TrainSynthetic(ui,synth,new[]{ui.Config.Commands[0]});
                saved=WordPatterns.Load(path,ui.Config);
                Assert(saved.Words.Count==14 && saved.Count("eins")==6 && saved.Count("vier")==9,"Retraining preserves other commands");
                foreach(string word in new[]{"vier","fünf","sechs","rechts","karte öffnen","tee"})
                {
                    var pcm=Pcm(synth,word);float score=0;
                    string result=saved.Resolve("[unk]",false,pcm,ref score);
                    Assert(result==word && score>.6f,"Personal match "+word+" "+result+" "+score);
                }
                float confidence=1;
                var right=Pcm(synth,"rechts");var six=Pcm(synth,"sechs");
                Assert(saved.Resolve("sechs",true,right,ref confidence)=="rechts" && saved.Resolve("rechts",true,six,ref confidence)=="sechs","Correct ambiguous six and right");
                foreach(int rate in new[]{-2,2})
                {
                    synth.Rate=rate;
                    foreach(string w in new[]{"vier","fünf","sechs","rechts"})
                    {
                        var pcm=Pcm(synth,w);
                        var candidate=saved.Resolve("[unk]",false,pcm,ref confidence);
                        Assert(candidate==w,"Unseen speed "+rate+" "+w+" => "+candidate+" "+saved.Score(w,WordSound.Extract(pcm)));
                    }
                }
                synth.Rate=0;
                Assert(saved.Resolve("stopp",true,right,ref confidence)=="stopp" && saved.Resolve("mikrofon aus",true,six,ref confidence)=="mikrofon aus","Stop commands protected");
                Assert(saved.Resolve("rechts rechts",false,six,ref confidence)=="rechts rechts","Repeats preserved");
                Assert(saved.Resolve("karte offen",false,Pcm(synth,"Karte öffnen"),ref confidence)=="karte öffnen","Personal phrase match");
                foreach(string negative in new[]{"wir","hier","für","tier","bitte","nein","hallo","guten morgen"})
                {
                    var pcm=Pcm(synth,negative);
                    var candidate=saved.Resolve(negative,false,pcm,ref confidence);
                    Assert(candidate==negative,"No personal trigger "+negative+" => "+candidate+" "+saved.Score("vier",WordSound.Extract(pcm)));
                }
                var cfg=ui.Config;
                using(var check=new Listener(cfg,true,saved))
                {
                    var log=new List<string>();
                    check.Recognized+=h=>log.Add(h.Command.Key);
                    foreach(string phrase in new[]{"Nummer vier","Nummer fünf","Nummer sechs","nach rechts","vier","fünf","sechs","rechts"})
                        Feed(check,Pcm(synth,phrase),.5);
                    Assert(String.Join(",",log)=="4,5,6,D,4,5,6,D","Short and long commands "+String.Join(",",log));
                }
                var testProfile=Settings.Default();
                testProfile.Commands.AddRange(new[]{new Binding("sechs","6"),new Binding("sieben","7"),
                    new Binding("acht","8"),new Binding("neun","9"),new Binding("null","0")});
                using(var check=new Listener(testProfile,true))
                {
                    var log=new List<string>();
                    check.Recognized+=h=>log.Add(h.Command.Key);
                    foreach(var b in testProfile.Commands) Feed(check,Pcm(synth,b.Word),.5);
                    Assert(log.SequenceEqual(testProfile.Commands.Select(b=>b.Key)),"Extended number profile "+String.Join(",",log));
                }
                Click(ui,"Train");
                first=(CheckBox)list.Children[0];
                first.IsChecked=true;first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Click(ui,"TrainErase");Click(ui,"TrainErase");
                var afterDelete=WordPatterns.Load(path,cfg);
                Assert(afterDelete.Words.Count==13 && afterDelete.Count("eins")==0 && afterDelete.Count("vier")==9 && cfg.Commands.Count==14,"Remove only selected training history");
                Click(ui,"TrainCancel");
                Click(ui,"Prefix");Click(ui,"Train");Click(ui,"TrainNone");
                var four=(CheckBox)list.Children[3];four.IsChecked=true;four.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                TrainSynthetic(ui,synth,new[]{cfg.Commands[3]});
                var prefixed=WordPatterns.Load(WordPatterns.Filename(dir,true),cfg);
                var fourPcm=Pcm(synth,"Taste vier");
                Assert(prefixed.Words.ContainsKey("taste vier") && prefixed.Resolve("vier",false,fourPcm,ref confidence)=="vier","Training never supplies a missing prefix");
                Click(ui,"Prefix");
                Assert(WordPatterns.Load(path,cfg).Words.Count==13,"Separate profile for prefix");
                foreach(bool loseFocus in new[]{false,true})
                {
                    var target=new TestTarget { ChangeWindow=loseFocus };
                    var l=new Listener(cfg,true,saved);
                    ui.BeginListening(l,delegate{},target);
                    Feed(l,Pcm(synth,"rechts rechts"),1);
                    Pump(380);
                    Assert(String.Join(",",target.Log)=="+D,-D" && ui.Ui<TextBlock>("Held").Text=="–","Double right releases D "+String.Join(",",target.Log));
                    Assert(ui.Ui<TextBlock>("ResultLabel").Text==(loseFocus?"TREFFER 1":"TREFFER 2"),"Focus protects pending repeat");
                    if(!loseFocus)
                    {
                        Feed(l,Pcm(synth,"vier vier"),1);Pump(400);
                        Assert(String.Join(",",target.Log)=="+D,-D,+4,-4,+4,-4","Two separate taps "+String.Join(",",target.Log));
                    }
                    ui.Stop();
                }
            }
            app.Shutdown();
        }

        [STAThread] static int Main(string[] args)
        {
            try
            {
                if (args.Contains("--live-update")) TestPublicRelease();
                else if (args.Contains("--updates")) TestUpdates();
                else if (args.Contains("--games")) TestGames();
                else if (args.Contains("--spells")) TestSpells();
                else if (args.Contains("--wow")) TestWow();
                else if (args.Contains("--quick")) TestQuick();
                else if (args.Contains("--input")) TestInputLoss();
                else if (args.Contains("--backup")) TestBackup();
                else if (args.Contains("--training")) TrainingTest();
                else if (args.Contains("--profiles")) ProfileTest();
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
