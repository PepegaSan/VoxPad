using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Speech.Recognition;
using System.Speech.AudioFormat;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace VoxPad
{
    internal sealed class Binding
    {
        public string Word { get; set; }
        public string Key { get; set; }
        // Optional reference for a custom spoken name. Unassigned spells are never bindings.
        internal WowSpell Spell;
        internal string WowForm="auto";
        internal bool KeyOnly;
        internal bool VoiceOnly;
        internal string DisplayKey { get {return VoiceOnly ? L.T("Nur Sprache","Voice only") : L.Key(Key);} }
        // 0 = kurz drücken, -1 = halten, positive Werte = Dauer in Millisekunden.
        public int Duration { get; set; }
        static readonly Dictionary<int,string> DeActions = new Dictionary<int,string> {
            {0,"Tippen"}, {-1,"Halten"}, {500,"0,5 Sekunden"}, {1000,"1 Sekunde"},
            {2000,"2 Sekunden"}, {3000,"3 Sekunden"}, {5000,"5 Sekunden"},
            {10000,"10 Sekunden"}, {15000,"15 Sekunden"}, {30000,"30 Sekunden"}
        };
        static readonly Dictionary<int,string> EnActions = new Dictionary<int,string> {
            {0,"Tap"}, {-1,"Hold"}, {500,"0.5 seconds"}, {1000,"1 second"},
            {2000,"2 seconds"}, {3000,"3 seconds"}, {5000,"5 seconds"},
            {10000,"10 seconds"}, {15000,"15 seconds"}, {30000,"30 seconds"}
        };
        internal static Dictionary<int,string> Actions { get { return L.English ? EnActions : DeActions; } }
        public Binding(string word, string key, int duration=0) { Word = word; Key = key; Duration=duration; }
        public string ActionName { get { return Duration>0 ? (Duration / 1000.0).ToString("0.#",L.SpeechCulture) + " s" : Actions[Duration]; } }
        public string Phrase(bool prefix) { return (prefix ? L.T("Taste ","key ") : "") + Word; }
        public static string Clean(string text) { return Regex.Replace((text ?? "").Trim(), @"\s+", " "); }
        // In einer deutschen Grammatik ist „Tee“ die eindeutige Schreibweise des Lautes T.
        public static string Spoken(string text,bool? english=null)
        {
            return Regex.Replace(Clean(text), @"\b[tT]\b", (english??L.English) ? "tea" : "Tee");
        }
    }

    internal sealed class Settings
    {
        internal static string StopWord { get { return L.T("Mikrofon aus","microphone off"); } }
        internal static string ReleaseWord { get { return L.T("Stopp","stop"); } }
        internal const int MaxCount = 200;
        internal List<Binding> Commands = new List<Binding>();
        internal bool Prefix;
        internal string Device = "";
        internal string ProfileName="",Program="";
        internal bool IsGameProfile { get { return Program.Length!=0; } }
        internal bool Matches(Target window)
        {
            return !IsGameProfile || (window!=null && String.Equals(window.Program,Program,StringComparison.OrdinalIgnoreCase));
        }
        internal bool WindowsEngine;
        internal bool QuietSpeech;
        internal int Threshold = 60;
        internal static Settings Default()
        {
            var s = new Settings();
            s.Commands.AddRange(new[] {
                new Binding(L.T("eins","one"),"1"), new Binding(L.T("zwei","two"),"2"),
                new Binding(L.T("drei","three"),"3"), new Binding(L.T("vier","four"),"4"),
                new Binding(L.T("fünf","five"),"5"), new Binding("T","T"),
                new Binding(L.T("vorwärts","forward"),"W",-1), new Binding(L.T("links","left"),"A",-1),
                new Binding(L.T("zurück","back"),"S",-1), new Binding(L.T("rechts","right"),"D",-1),
                new Binding(L.T("Karte","map"),"M"), new Binding(L.T("Springen","jump"),"Leertaste")
            });
            return s;
        }

        internal string Check(Binding item, Binding original,bool? english=null)
        {
            if (original == null && Commands.Count >= MaxCount) return L.T("Maximale Befehle pro Profil erreicht (","Maximum commands per profile reached (")+MaxCount+").";
            if (item.Word.Length < 1 || item.Word.Length > 40 ||
                !Regex.IsMatch(item.Word, @"^\p{L}+(?:[ -]\p{L}+)*$"))
                return L.T("Nutze Buchstaben und Leerzeichen, z. B. „vier“ oder „Karte öffnen“.","Use words like “four” or “open map” without numbers.");
            if (!Keyboard.Valid(item.Key) || !Binding.Actions.ContainsKey(item.Duration)) return L.T("Wähle eine Taste und eine Aktion aus.","Choose a key and an action.");
            if (Keyboard.Reserved(item.Key)) return L.T("Diese Kombination steuert Windows. Wähle eine andere.","This shortcut controls Windows. Choose another combination.");
            bool en=english??L.English;
            var sound = Binding.Spoken(item.Word,en);
            if (new[] { en ? "microphone off" : "Mikrofon aus", en ? "stop" : "Stopp", "Stop" }.Contains(sound, StringComparer.OrdinalIgnoreCase))
                return L.T("„Mikrofon aus“ und „Stopp“ sind reserviert.","“Microphone off” and “stop” are reserved.");
            if (Commands.Any(b => b != original && String.Equals(Binding.Spoken(b.Word,en), sound, StringComparison.OrdinalIgnoreCase)))
                return L.T("Dieser Sprachbefehl ist bereits vergeben.","This command is already assigned.");
            return null;
        }

        internal Dictionary<string,Binding> Phrases()
        {
            var result = new Dictionary<string,Binding>(StringComparer.OrdinalIgnoreCase);
            foreach (var b in Commands) result.Add(Binding.Spoken(b.Phrase(Prefix)), b);
            // Explicit custom commands always take precedence. Only add longer
            // forms when their single-word command is already configured.
            if(!Prefix)
                foreach(var b in Commands)
                    foreach(var alias in Alternatives(b.Word))
                        if(!result.ContainsKey(alias)) result.Add(alias,b);
            return result;
        }
        internal static IEnumerable<string> Alternatives(string word)
        {
            string value=word.ToLowerInvariant();
            string digits=L.T("null eins zwei drei vier fünf sechs sieben acht neun zehn",
                              "zero one two three four five six seven eight nine ten");
            if(digits.Split(' ').Contains(value))
                yield return L.T("Nummer ","number ")+value;
            if(value==L.T("links","left") || value==L.T("rechts","right"))
                yield return L.T("nach ","move ")+value;
        }

        internal static Settings Read(string path)
        {
            if (!File.Exists(path)) return Default();
            using(var src=File.OpenRead(path)) return Read(src,L.English);
        }

        internal static Settings Read(Stream src,bool english)
        {
            var cfg = new Settings();
            var limits = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 64000 };
            using (var rd = XmlReader.Create(src, limits))
            {
                var root = XElement.Load(rd);
                if (root.Name != "SprachTaste") throw new InvalidDataException();
                cfg.Prefix = (bool)root.Attribute("Vorsatz");
                cfg.Device = (string)root.Attribute("Mikrofon") ?? "";
                cfg.ProfileName=(string)root.Attribute("Profil") ?? "";
                cfg.Program=(string)root.Attribute("Programm") ?? "";
                if(cfg.IsGameProfile && (String.IsNullOrWhiteSpace(cfg.ProfileName) || cfg.ProfileName.Length>48
                    || cfg.Program!=GameProfile.Normalize(cfg.Program))) throw new InvalidDataException();
                cfg.WindowsEngine = (bool?)root.Attribute("WindowsErkennung") ?? false;
                cfg.QuietSpeech = (bool?)root.Attribute("LeiseSprache") ?? false;
                cfg.Threshold = (int)root.Attribute("Schwelle");
                if (cfg.Threshold < 5 || cfg.Threshold > 95) throw new InvalidDataException();
                foreach (var entry in root.Elements("Befehl"))
                {
                    var item = new Binding(Binding.Clean((string)entry.Attribute("Wort")), (string)entry.Attribute("Taste") ?? "", (int?)entry.Attribute("DauerMs") ?? 0);
                    var id=(string)entry.Attribute("Zauber");
                    if(id!=null) item.Spell=WowSpell.All.FirstOrDefault(s=>s.Id==id);
                    item.KeyOnly=(bool?)entry.Attribute("NurTaste")??false;
                    item.VoiceOnly=(bool?)entry.Attribute("NurSprache")??false;
                    if(item.VoiceOnly && (item.Spell==null || item.KeyOnly || item.Duration!=0 ||
                       !WowTransfer.ForWow(cfg) || WowTransfer.WowKey(item.Key)==null ||
                       !(item.Key.StartsWith("Ctrl+Shift+") || item.Key.StartsWith("Ctrl+Alt+")))) throw new InvalidDataException();
                    item.WowForm=(string)entry.Attribute("Gestalt")??"auto";
                    if(!WowForms.Codes.Contains(item.WowForm)) throw new InvalidDataException();
                    if (cfg.Check(item, null,english) != null) throw new InvalidDataException();
                    cfg.Commands.Add(item);
                }
            }
            if (cfg.Commands.Count == 0 && !cfg.IsGameProfile) throw new InvalidDataException();
            return cfg;
        }

        internal void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var root = new XElement("SprachTaste", new XAttribute("Vorsatz", Prefix), new XAttribute("Schwelle", Threshold),
                new XAttribute("Mikrofon", Device), new XAttribute("WindowsErkennung",WindowsEngine),
                QuietSpeech ? new XAttribute("LeiseSprache",true) : null,
                Commands.Select(b => new XElement("Befehl", new XAttribute("Wort", b.Word), new XAttribute("Taste", b.Key), new XAttribute("DauerMs",b.Duration),
                    b.Spell==null ? null : new XAttribute("Zauber",b.Spell.Id),
                    !b.KeyOnly ? null : new XAttribute("NurTaste",true),
                    !b.VoiceOnly ? null : new XAttribute("NurSprache",true),
                    b.WowForm=="auto" ? null : new XAttribute("Gestalt",b.WowForm))));
            if(IsGameProfile) { root.SetAttributeValue("Profil",ProfileName); root.SetAttributeValue("Programm",Program); }
            string temp = path + ".tmp";
            root.Save(temp);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }

    internal sealed class Heard
    {
        internal Binding Command;
        internal string Phrase;
        internal float Confidence;
        internal bool Stop, Release, Personal;
        internal int Repetitions=1;
    }

    // Ein eigener Erkenner pro laufender Sitzung. Keine Diktatgrammatik.
    internal sealed class Listener : IDisposable
    {
        readonly object feedLock=new object();
        bool closed;
        internal readonly SpeechRecognitionEngine Engine;
        readonly Dictionary<string,Binding> phrases;
        internal event Action<Heard> Recognized;
        internal event Action Began;
        internal event Action<string> Rejected;
        internal event Action<int> Level;
        internal event Action<Exception> Ended;
        readonly Offline offline;
        readonly bool quietSpeech;
        AudioInput input;
        PcmStream stream;
        internal string Missing {get {return offline==null ? "" : String.Join(", ",offline.Missing);}}
        internal bool CanHear(Binding command) {return phrases.ContainsValue(command);}

        internal Listener(Settings cfg,bool useVosk=false,WordPatterns personal=null)
        {
            var lang = L.SpeechCulture;
            phrases = cfg.Phrases();
            var grammar=phrases.Keys.Concat(new[] { Settings.StopWord, Settings.ReleaseWord }).ToArray();
            if(useVosk)
            {
                quietSpeech=cfg.QuietSpeech;
                offline=new Offline(grammar,delegate {if(Began!=null) Began();},Handle,quietSpeech);
                if(personal!=null && personal.Prefix==cfg.Prefix)
                {
                    offline.Patterns=personal;
                    if(!cfg.Prefix) offline.Missing.RemoveAll(w=>personal.Words.ContainsKey(w.ToLowerInvariant()));
                }
                // A partially available profile must behave the same on initial
                // start and reconnect. Keep unknown phrases out of the dispatcher.
                foreach(string word in offline.Missing) phrases.Remove(word);
                return;
            }
            var info = SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(r => r.Culture.Name == lang.Name);
            if (info == null) throw new InvalidOperationException(L.T("Die deutsche Windows-Spracherkennung fehlt. Installiere in den Windows-Sprachoptionen für Deutsch (Deutschland) die Spracherkennung.","The US English Windows recognizer is missing. Install speech recognition for English (United States) in Windows language settings, or choose Vosk."));
            Engine = new SpeechRecognitionEngine(info);
            try
            {
                var gb = new GrammarBuilder { Culture = lang };
                gb.Append(new Choices(grammar));
                Engine.LoadGrammar(new Grammar(gb));
                try { Engine.UpdateRecognizerSetting("CFGConfidenceRejectionThreshold",1); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
                Engine.EndSilenceTimeout = TimeSpan.FromMilliseconds(240);
                Engine.EndSilenceTimeoutAmbiguous = TimeSpan.FromMilliseconds(340);
                Engine.BabbleTimeout = TimeSpan.FromSeconds(4);
                Engine.InitialSilenceTimeout = TimeSpan.Zero;
                Engine.SpeechDetected += delegate { if (Began != null) Began(); };
                Engine.SpeechRecognitionRejected += delegate { if (Rejected != null) Rejected(""); };
                Engine.SpeechRecognized += delegate(object o, SpeechRecognizedEventArgs e)
                {
                    Handle(e.Result.Text,e.Result.Confidence);
                };
                Engine.RecognizeCompleted += delegate(object o, RecognizeCompletedEventArgs e) { if (Ended != null) Ended(e.Error); };
            }
            catch { Engine.Dispose(); throw; }
        }
        void Handle(string text,float score)
        {
            Binding cmd;
            int count=1;
            if(!phrases.ContainsKey(text))
            {
                var tokens=text.Split(' ');
                for(int n=2;n<=tokens.Length && n<=6;n++)
                {
                    if(tokens.Length%n!=0) continue;
                    string single=String.Join(" ",tokens.Take(tokens.Length/n));
                    if(!String.Equals(text,String.Join(" ",Enumerable.Repeat(single,n)),StringComparison.OrdinalIgnoreCase)) continue;
                    if(!phrases.ContainsKey(single) && !String.Equals(single,Settings.ReleaseWord,StringComparison.OrdinalIgnoreCase)
                        && !String.Equals(single,Settings.StopWord,StringComparison.OrdinalIgnoreCase)) continue;
                    text=single; count=n; break;
                }
            }
            bool stop = String.Equals(text, Settings.StopWord, StringComparison.OrdinalIgnoreCase);
            bool release = String.Equals(text, Settings.ReleaseWord, StringComparison.OrdinalIgnoreCase);
            if (phrases.TryGetValue(text,out cmd) || stop || release)
            {
                if (Recognized!=null) Recognized(new Heard { Command=cmd, Stop=stop, Release=release, Phrase=text, Confidence=score, Repetitions=count, Personal=offline!=null && offline.PersonalMatch });
            }
            else if (Rejected!=null) Rejected(text);
        }
        internal void Prepare()
        {
            if(offline!=null) return;
            stream=new PcmStream();
            Engine.SetInputToAudioStream(stream,new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
            Engine.RecognizeAsync(RecognizeMode.Multiple);
        }
        internal void Start(Microphone mic)
        {
            Prepare();
            try { input=new AudioInput(mic,Feed,InputEnded); }
            catch(InvalidOperationException ex) { throw new InputLostException(ex.Message,ex); }
        }
        internal void InputEnded(Exception error) { if(Ended!=null) Ended(error); }
        internal static double Rms(byte[] chunk)
        {
            double power=0;
            for(int i=0;i+1<chunk.Length;i+=2)
            {
                double v=BitConverter.ToInt16(chunk,i);
                power+=v*v;
            }
            return Math.Sqrt(power/Math.Max(1,chunk.Length/2));
        }
        internal void Feed(byte[] chunk)
        {
            lock(feedLock)
            {
                if(closed) return;
                double rms=Rms(chunk);
                // Include the additional 6 dB of input range on the meter.
                double range=quietSpeech?76:70;
                int value=(int)Math.Max(0,Math.Min(100,(20*Math.Log10(Math.Max(1,rms)/32768.0)+range)*100/range));
                if(Level!=null) Level(value);
                if(closed) return;
                if(offline!=null) offline.Push(chunk,rms);
                else stream.Push(chunk);
            }
        }
        public void Dispose()
        {
            // Drain in-flight callbacks before freeing the native recognizer.
            // Release the lock before AudioInput joins its worker thread.
            lock(feedLock)
            {
                if(closed) return;
                closed=true;
            }
            if(input!=null) input.Dispose();
            if(offline!=null) offline.Dispose();
            if(stream!=null) stream.Dispose();
            if(Engine!=null)
            {
                try { Engine.RecognizeAsyncCancel(); } catch (InvalidOperationException) {}
                Engine.Dispose();
            }
        }
    }

    internal enum Outcome { Stop, Ignored, Release, Released, Weak, Preview, Inactive, Blocked, Delivered, Failed, TransferRequired }
    internal static class Decision
    {
        internal static Outcome Evaluate(Heard word, int threshold, bool game, bool focused, Func<string,Outcome> send)
        {
            if (word.Stop) return game ? Outcome.Ignored : Outcome.Stop;
            if (word.Release) return Outcome.Release;
            if (word.Command == null || Math.Round(word.Confidence*100) < threshold) return Outcome.Weak;
            if (!game) return Outcome.Preview;
            if (!focused) return Outcome.Inactive;
            return send(word.Command.Key);
        }
    }
}
