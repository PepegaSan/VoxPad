using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace VoxPad
{
    internal static class OfflineFiles
    {
        internal static string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SprachTaste","Vosk-0.3.45-de-0.15");
        static readonly Dictionary<string,string> Binaries=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
            {"libgcc_s_seh-1.dll","201BF8A54EBB490F93EA4BEB20740A483BF67036B90B5720F32D0C746A72D1E9"},
            {"libstdc++-6.dll","A1D96A848A567D7657E152CFE92E2FD62DA412968CC11EC8BDB04BF20EBC5747"},
            {"libvosk.dll","9331C2F6A32CF77141AF27C9750E79532718F51BBC2E3CEA3C60F14CA4251E4E"},
            {"libwinpthread-1.dll","92CAEB8A4EA281C674003462A233F3B445B685B0A6F93EB11254FEDA2DDA9CDE"}
        };
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr LoadLibraryExW(string path,IntPtr file,uint mode);
        static bool Valid(string path,string hash,long size)
        {
            if(!File.Exists(path) || new FileInfo(path).Length!=size) return false;
            if(hash==null) return true;
            using(var src=File.OpenRead(path))
            using(var sha=SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(src)).Replace("-","")==hash;
        }
        static void Unpack(string resource,string prefix,string destination,bool native)
        {
            using(var resourceStream=Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            using(var zip=new ZipArchive(resourceStream,ZipArchiveMode.Read))
            {
                foreach(var e in zip.Entries)
                {
                    if(!e.FullName.StartsWith(prefix,StringComparison.Ordinal) || e.Name.Length==0) continue;
                    string relative=e.FullName.Substring(prefix.Length);
                    string hash=null;
                    if(native && !Binaries.TryGetValue(relative,out hash)) continue;
                    string path=Path.GetFullPath(Path.Combine(destination,relative));
                    if(!path.StartsWith(destination+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
                    if(Valid(path,hash,e.Length)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    string tmp=path+".neu";
                    using(var input=e.Open())
                    using(var output=File.Create(tmp)) input.CopyTo(output);
                    if(!Valid(tmp,hash,e.Length)) throw new InvalidDataException(L.T("Sprachpaket konnte nicht geprüft werden.","Could not validate the speech package."));
                    if(File.Exists(path)) File.Replace(tmp,path,null);
                    else File.Move(tmp,path);
                }
            }
        }
        static bool nativeLoaded;
        internal static string Load()
        {
            string model=Path.Combine(Root,L.Code);
            if(L.English) Unpack("en.zip","vosk-model-small-en-us-0.15/",model,false);
            else Unpack("de.zip","vosk-model-small-de-0.15/",model,false);
            Unpack("vosk.whl","vosk/",Root,true);
            foreach(var name in new[] {"THIRD_PARTY_NOTICES.md","Apache-2.0.txt","GCC-Runtime-Exception.txt","GPL-3.0.txt","Winpthreads.txt"})
            {
                using(var data=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                {
                    if(data==null) continue;
                    string path=Path.Combine(Root,name);
                    if(File.Exists(path) && new FileInfo(path).Length==data.Length) continue;
                    using(var output=File.Create(path)) data.CopyTo(output);
                }
            }
            if(!nativeLoaded && LoadLibraryExW(Path.Combine(Root,"libvosk.dll"),IntPtr.Zero,0x900)==IntPtr.Zero)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),L.T("Vosk konnte nicht geladen werden.","Could not load Vosk."));
            nativeLoaded=true;
            return model;
        }
    }

    internal sealed class Offline : IDisposable
    {
        const string Dll="libvosk.dll";
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern void vosk_set_log_level(int level);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr vosk_model_new(byte[] path);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int vosk_model_find_word(IntPtr m,byte[] word);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr vosk_recognizer_new_grm(IntPtr m,float rate,byte[] gram);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern void vosk_recognizer_set_words(IntPtr r,int on);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int vosk_recognizer_accept_waveform(IntPtr r,byte[] data,int length);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr vosk_recognizer_final_result(IntPtr r);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern void vosk_recognizer_free(IntPtr r);
        static byte[] Utf(string s){return Encoding.UTF8.GetBytes(s+"\0");}
        static string ReadUtf(IntPtr s)
        {
            if(s==IntPtr.Zero) return "{}";
            int n=0;
            while(n<65536 && Marshal.ReadByte(s,n)!=0) ++n;
            var bytes=new byte[n]; Marshal.Copy(s,bytes,0,n);
            return Encoding.UTF8.GetString(bytes);
        }
        // Das unveränderliche Modell bleibt zwischen Mikrofonstarts im Prozess geladen.
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern void vosk_model_free(IntPtr m);
        static IntPtr model;
        static string loadedLanguage;

        IntPtr recognizer;
        readonly JavaScriptSerializer json=new JavaScriptSerializer();
        readonly HashSet<string> allowed;
        readonly Dictionary<string,string> compounds=new Dictionary<string,string>(StringComparer.Ordinal);
        readonly SpeechSegments segments;
        internal WordPatterns Patterns;
        internal bool PersonalMatch {get; private set;}
        readonly Action<string,float> result;
        internal readonly List<string> Missing=new List<string>();
        static bool Known(string word) { return vosk_model_find_word(model,Utf(word))>=0; }

        // A small number of three-part words and short stems fall outside
        // the general two-part rule below. Only try exact, complete spellings.
        static readonly string[] SpellCompounds={
            "feuer zauber schutz","frost feuer blitz","frost zauber schutz","eis lanze",
            "eis rüstung","eis barriere","terror bären gestalt","hervor rufung","mana schild"
        };
        static readonly string[] EnglishCompounds={"flame strike","pyro blast","frost bolt","counter spell",
            "moon fire","star fire","bark skin","swift mend"};

        // The small German model knows "Frost" and "Blitz" separately.
        // Only accept an unambiguous split of a missing compound. Neither
        // part becomes a command, and an explicit two-word binding wins.
        static string Compound(string phrase)
        {
            string start=L.T("taste","key");
            string prefix=phrase.StartsWith(start+" ",StringComparison.Ordinal) ? start+" " : "";
            string word=phrase.Substring(prefix.Length);
            if(word.Contains(" ") || (prefix!="" && !Known(start))) return null;
            foreach(var form in L.English ? EnglishCompounds : SpellCompounds)
                if(form.Replace(" ","")==word && form.Split(' ').All(Known)) return prefix+form;
            if(L.English || word.Length<8) return null;
            string found=null;
            for(int i=4;i<=word.Length-4;i++)
            {
                string a=word.Substring(0,i), b=word.Substring(i);
                if(a==b || a=="stopp" || b=="stopp" || !Known(a) || !Known(b)) continue;
                if(found!=null) return null;
                found=prefix+a+" "+b;
            }
            return found;
        }

        static void EnsureModel()
        {
            if(model!=IntPtr.Zero && loadedLanguage!=L.Code)
            {
                vosk_model_free(model); model=IntPtr.Zero;
            }
            if(model==IntPtr.Zero)
            {
                string dir=OfflineFiles.Load();
                vosk_set_log_level(-1);
                model=vosk_model_new(Utf(dir));
                loadedLanguage=L.Code;
                if(model==IntPtr.Zero) throw new InvalidDataException(L.T("Das deutsche Sprachmodell ist nicht lesbar.","Cannot read the US English speech model."));
            }
        }

        // The editor and the recognizer use the very same vocabulary check.
        // This only loads the local model. It never opens an audio device.
        internal static string SpokenForm(string phrase)
        {
            EnsureModel();
            string p=phrase.ToLowerInvariant();
            return p.Split(' ').All(Known) ? p : Compound(p);
        }

        internal Offline(IEnumerable<string> phrases,Action onBegin,Action<string,float> onEnd,bool quietSpeech=false)
        {
            EnsureModel();
            allowed=new HashSet<string>(StringComparer.Ordinal);
            var commands=phrases.ToArray();
            var configured=new HashSet<string>(commands,StringComparer.OrdinalIgnoreCase);
            var spoken=new List<string>();
            foreach(string phrase in commands)
            {
                string p=phrase.ToLowerInvariant();
                string form=SpokenForm(p);
                if(form!=p)
                {
                    if(form==null || configured.Contains(form)) { Missing.Add(phrase); continue; }
                    compounds[form]=p;
                }
                allowed.Add(p);
                spoken.Add(form);
            }
            // Häufige Gesprächswörter im Suchraum lassen, aber nie als Tastendruck
            // werten. Sonst erzwingt die sehr enge Grammatik zu viele Fehlzuordnungen.
            string[] ordinary=("ja nein na okay gut sehr guten morgen hallo herzlich willkommen tschüss " +
                "danke bitte schön ich du er sie es wir ihr das der die ein eine den und oder dass " +
                "also dann mal jetzt gleich noch kein keine warum wie wo wer was geht gehts " +
                "mir mich dir dich weiter weiß nicht mit ist sind war habe hat haben so hier auf " +
                "in zu am an bei für von aus kann kannst komm kommt wenn man nur immer wieder " +
                "wird werden doch mehr richtig falsch alles klar ach oh hey äh hm genau " +
                "null sechs sieben acht neun zehn sprechen sage sagen spiel test " +
                "fehler tier keks fuchs vogel drücken kiste reihe sessel tag stark viel nichts " +
                "text echt recht wächst bier tür grüße").Split(' ');
            if(L.English) ordinary=("yes no hi hello okay please thanks you thank good morning evening night " +
                "i we they are can need help not right now is it me he she my and so well all a the at " +
                "this that there go how who what where when why really was have will today on in now " +
                "zero six seven eight nine ten something hey oh off about just would like say play game test").Split(' ');
            if(compounds.ContainsKey("frost blitz") || compounds.ContainsKey("taste frost blitz"))
                ordinary=ordinary.Concat(new[]{"frostschutz","schutz","frostig","frust","früh",
                    "frostbeule","beule","blitze","biss","blau","blick","bitte","blut"}).ToArray();
            if(compounds.Values.Any(p=>p=="sternenfeuer" || p=="taste sternenfeuer" ||
                                        p=="sternfeuer" || p=="taste sternfeuer"))
                ordinary=ordinary.Concat(new[]{"sonnen","stein","sternchen","sturm","ferne","schwerter",
                    "sternenlicht","sternenhimmel","sternenmeer","sternzeichen","im","feuerwerk"}).ToArray();
            var repeated=allowed.Where(w=>w==L.T("rechts","right") || w==L.T("links","left")).Select(w=>w+" "+w);
            var grammar=spoken.Concat(repeated).Concat(ordinary.Where(Known)).Concat(new[]{"[unk]"}).Distinct().ToArray();
            recognizer=vosk_recognizer_new_grm(model,16000,Utf(json.Serialize(grammar)));
            if(recognizer==IntPtr.Zero) throw new InvalidOperationException(L.T("Vosk konnte die Befehle nicht laden.","Vosk could not load the command list."));
            vosk_recognizer_set_words(recognizer,1);
            result=onEnd;
            segments=new SpeechSegments(onBegin,pcm=>{ if(pcm==null) result("",0); else Decode(pcm); },quietSpeech);
        }

        internal void Push(byte[] block,double rms)
        {
            if(recognizer!=IntPtr.Zero) segments.Push(block,rms);
        }

        void Decode(byte[] pcm)
        {
            if(recognizer==IntPtr.Zero) return;
            // Leise Einzelwörter anheben, ohne Windows oder das Eingabegerät zu verändern.
            int peak=1;
            for(int i=0;i+1<pcm.Length;i+=2)
                peak=Math.Max(peak,Math.Abs((int)BitConverter.ToInt16(pcm,i)));
            double gain=Math.Min(40.0,17000.0/peak);
            byte[] original=pcm;
            if(gain>1.0)
            {
                if(Patterns!=null) pcm=(byte[])original.Clone();
                for(int i=0;i+1<pcm.Length;i+=2)
                {
                    int s=(int)Math.Round(BitConverter.ToInt16(pcm,i)*gain);
                    pcm[i]=(byte)s; pcm[i+1]=(byte)(s>>8);
                }
            }
            if(vosk_recognizer_accept_waveform(recognizer,pcm,pcm.Length)<0)
                throw new InvalidDataException(L.T("Die Spracherkennung konnte den Ton nicht lesen.","The speech engine could not read the audio."));
            var raw=ReadUtf(vosk_recognizer_final_result(recognizer));
            var d=json.Deserialize<Dictionary<string,object>>(NormalizeNumbers(raw));
            string text=d.ContainsKey("text") ? (string)d["text"] : "";
            float confidence=1.0f;
            object words;
            if(!d.TryGetValue("result",out words)) confidence=0;
            else foreach(Dictionary<string,object> word in (System.Collections.IEnumerable)words)
                confidence=Math.Min(confidence,Convert.ToSingle(word["conf"]));
            string compound;
            // Both pieces must be clear before using an inferred spelling.
            // Otherwise require independent evidence from the voice patterns.
            if(!allowed.Contains(text) && TryCompound(text,out compound))
            {
                if(confidence>=.8f) text=compound;
                else { text=""; confidence=0; }
            }
            PersonalMatch=false;
            if(Patterns!=null)
            {
                string candidate=text;
                float originalScore=confidence;
                text=Patterns.Resolve(text,allowed.Contains(text),original,ref confidence);
                PersonalMatch=text.Length!=0 && (text!=candidate || confidence>originalScore);
            }
            result(text,confidence);
        }

        // Vosk can return "sternen feuer sternen feuer" in one segment.
        // Pass exact repetitions of the same complete form to the listener.
        // Never combine partial words, mixed commands or missing prefixes.
        internal bool TryCompound(string text,out string phrase)
        {
            if(compounds.TryGetValue(text,out phrase)) return true;
            if(compounds.Count==0 || text.IndexOf(' ')<0) return false;
            var tokens=text.Split(' ');
            for(int count=2;count<=6 && count<=tokens.Length/2;count++)
            {
                if(tokens.Length%count!=0) continue;
                string part=String.Join(" ",tokens.Take(tokens.Length/count)),command;
                if(!compounds.TryGetValue(part,out command) ||
                   text!=String.Join(" ",Enumerable.Repeat(part,count))) continue;
                phrase=String.Join(" ",Enumerable.Repeat(command,count));
                return true;
            }
            return false;
        }
        // Native recognizers can inherit a decimal comma after a Windows engine
        // switch. Limit normalization to numeric properties, never the transcript.
        internal static string NormalizeNumbers(string raw)
        {
            return Regex.Replace(raw,@"(""(?:conf|start|end)""\s*:\s*-?[0-9]+),(?=[0-9])","$1.");
        }
        public void Dispose()
        {
            if(recognizer!=IntPtr.Zero) vosk_recognizer_free(recognizer);
            recognizer=IntPtr.Zero;segments.Clear();
        }
    }

    internal sealed class SpeechSegments
    {
        readonly List<byte> audio=new List<byte>(160000);
        readonly Queue<byte[]> lead=new Queue<byte[]>();
        readonly Action begin;
        readonly Action<byte[]> finish;
        bool speaking,tooLong;
        int quiet,frames,loud;
        double floor=10,top;
        readonly bool quietSpeech;
        internal SpeechSegments(Action start,Action<byte[]> end,bool quietSpeech=false)
        {
            begin=start;finish=end;this.quietSpeech=quietSpeech;
        }
        internal void Clear() { audio.Clear(); lead.Clear(); }
        // Keep 400 ms of input before the onset to retain quiet fricatives.
        internal void Push(byte[] block,double rms)
        {
            if(!speaking)
            {
                lead.Enqueue(block);
                if(lead.Count>20) lead.Dequeue();
                // Start buffering at a softer onset than we accept for a word.
                // This keeps quiet initial consonants attached to the vowel.
                if(rms<Math.Max(quietSpeech?8:24,floor*2.7))
                {
                    floor=Math.Max(quietSpeech?1:4,Math.Min(120,floor*.956+rms*.044)); return;
                }
                speaking=true; tooLong=false; frames=quiet=loud=0; top=0;
                foreach(var part in lead) audio.AddRange(part);
                lead.Clear();
                begin();
            }
            else if(!tooLong) audio.AddRange(block);
            frames++;
            top=Math.Max(rms,top);
            double off=Math.Max(Math.Max(quietSpeech?5:15,floor*1.65),top*.032);
            if(rms>off) {quiet=0;loud++;} else quiet++;
            if(frames>220) tooLong=true;
            if(quiet<12 && frames<270) return;
            speaking=false;
            try
            {
                if(tooLong || loud<3 || (quietSpeech && top<12)) {finish(null);return;}
                byte[] sample=audio.ToArray();
                if(quietSpeech && top<96) RaiseSoftSpeech(sample,top);
                finish(sample);
            }
            finally { audio.Clear(); }
        }

        // Use a single gain for the complete word, including its quiet onset.
        // This runs before both training and matching. Never amplify silence
        // between commands or clip a transient in the look-back buffer.
        static void RaiseSoftSpeech(byte[] pcm,double rms)
        {
            int peak=1;
            for(int i=0;i+1<pcm.Length;i+=2)
                peak=Math.Max(peak,Math.Abs((int)BitConverter.ToInt16(pcm,i)));
            double gain=Math.Min(8,Math.Min(96/rms,30000.0/peak));
            if(gain<=1) return;
            for(int i=0;i+1<pcm.Length;i+=2)
            {
                int value=(int)Math.Round(BitConverter.ToInt16(pcm,i)*gain);
                pcm[i]=(byte)value;pcm[i+1]=(byte)(value>>8);
            }
        }

    }
}
