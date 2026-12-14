using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace VoxPad
{
    // Each example contains normalized short-term spectral shapes, never PCM.
    // 16 kHz mono. Use the same endpoint detector for training and listening.
    internal static class WordSound
    {
        internal const int Bands=22, Min=10, Max=120;
        const int Window=400, Step=160, N=512;
        static readonly double[] taper=Enumerable.Range(0,Window).Select(i=>.54-.46*Math.Cos(2*Math.PI*i/(Window-1))).ToArray();
        static readonly int[] edges=Enumerable.Range(0,Bands+2).Select(i=>(int)Math.Round((780*Math.Pow(8100.0/780,i/(Bands+1.0))-700)*N/16000)).ToArray();

        // In-place radix-2 FFT. Reuse the same buffers for the whole word.
        static void Spectrum(double[] re,double[] im)
        {
            for(int i=1,j=0;i<N;i++)
            {
                int bit=N/2;
                while((j&bit)!=0) { j^=bit; bit>>=1; }
                j|=bit;
                if(i<j) { double t=re[i]; re[i]=re[j]; re[j]=t; }
            }
            for(int len=2;len<=N;len*=2)
            {
                int half=len/2;
                double c=Math.Cos(2*Math.PI/len),s=Math.Sin(2*Math.PI/len),wr=1,wi=0;
                for(int k=0;k<half;k++)
                {
                    for(int i=k;i<N;i+=len)
                    {
                        int j=i+half;
                        double r=re[j]*wr-im[j]*wi, v=re[j]*wi+im[j]*wr;
                        re[j]=re[i]-r; im[j]=im[i]-v;
                        re[i]+=r; im[i]+=v;
                    }
                    double next=wr*c-wi*s; wi=wr*s+wi*c; wr=next;
                }
            }
            for(int i=0;i<=N/2;i++) re[i]=re[i]*re[i]+im[i]*im[i];
        }

        internal static float[][] Extract(byte[] pcm)
        {
            int length=pcm.Length/2;
            if(length<Window || length>16000*5) return null;
            var samples=new short[length];
            Buffer.BlockCopy(pcm,0,samples,0,length*2);
            var power=new double[1+(length-Window)/Step];
            double peak=0;
            for(int i=0;i<power.Length;i++)
            {
                double sum=0;
                for(int p=i*Step;p<i*Step+Window;p++) sum+=samples[p]*samples[p];
                peak=Math.Max(peak,power[i]=sum/Window);
            }
            if(peak<24*24) return null;
            double gate=Math.Max(16*16,peak*.0006);
            int start=Array.FindIndex(power,x=>x>=gate), end=Array.FindLastIndex(power,x=>x>=gate);
            if(end-start+1<Min) return null;
            // Bound comparison cost even for a full list of longer phrases.
            var frames=new float[Math.Min(Max,end-start+1)][];
            var re=new double[N]; var im=new double[N];
            for(int index=0;index<frames.Length;index++)
            {
                int i=start+index*(end-start)/(frames.Length-1);
                Array.Clear(im,0,N); Array.Clear(re,Window,N-Window);
                for(int j=0;j<Window;j++)
                {
                    int p=i*Step+j;
                    re[j]=(samples[p]-.965*(p>0 ? samples[p-1] : 0))*taper[j];
                }
                Spectrum(re,im);
                var bands=frames[index]=new float[Bands];
                double max=1;
                for(int b=0;b<Bands;b++)
                {
                    int lo=edges[b], mid=edges[b+1], hi=edges[b+2];
                    double sum=0;
                    for(int k=lo+1;k<=mid;k++) sum+=re[k]*(k-lo)/(mid-lo);
                    for(int k=mid+1;k<hi;k++) sum+=re[k]*(hi-k)/(hi-mid);
                    bands[b]=(float)(sum/(hi-lo)); max=Math.Max(max,bands[b]);
                }
                double mean=0, norm=0;
                for(int b=0;b<Bands;b++) mean+=(bands[b]=(float)Math.Log(bands[b]+max*.0001));
                mean/=Bands;
                for(int b=0;b<Bands;b++) norm+=(bands[b]-mean)*(bands[b]-mean);
                norm=Math.Sqrt(Math.Max(.01,norm));
                for(int b=0;b<Bands;b++) bands[b]=(float)((bands[b]-mean)/norm);
            }
            return frames;
        }

        // Dynamic time warping with bounded local drift and a penalty for
        // stretching a sound. Short partial matches can't skip word endings.
        internal static double Distance(float[][] a,float[][] b)
        {
            int n=a.Length,m=b.Length;
            if(n>m*2 || m>n*2) return 1;
            var prev=Enumerable.Repeat(1000d,m+1).ToArray();
            var next=new double[m+1];
            prev[0]=0;
            for(int i=1;i<=n;i++)
            {
                next[0]=1000;
                for(int j=1;j<=m;j++)
                {
                    if(Math.Abs(i*m-j*n)>.28*n*m) { next[j]=1000; continue; }
                    float[] x=a[i-1],y=b[j-1];
                    double dot=0;
                    for(int k=0;k<Bands;k++) dot+=x[k]*y[k];
                    next[j]=Math.Min(prev[j-1],.055+Math.Min(prev[j],next[j-1]))+Math.Max(0,1-dot);
                }
                var swap=prev; prev=next; next=swap;
            }
            return 2*prev[m]/(n+m);
        }
    }

    internal sealed class WordPatterns
    {
        internal const int Examples=3;
        const int LegacyFormat=0x56500101, Format=0x56500102;
        internal static string Id(Binding b,bool prefix) { return Binding.Spoken(b.Phrase(prefix)).ToLowerInvariant(); }
        internal static string Filename(string dir,bool prefix)
        {
            return Path.Combine(dir,"Patterns."+L.Code+(prefix ? ".prefix" : "")+".dat");
        }
        internal bool Prefix;
        internal readonly Dictionary<string,List<float[][]>> Words=new Dictionary<string,List<float[][]>>();

        internal int Count(string word)
        {
            List<float[][]> list;
            return Words.TryGetValue(word,out list) ? list.Count : 0;
        }

        internal double Score(string word,float[][] sample)
        {
            return BestRound(Words[word],sample);
        }

        // Compare pronunciations separately. One stray sample from each of
        // two different rounds must not be enough to trigger a command.
        static double BestRound(List<float[][]> list,float[][] sample,bool checkTolerance=false,bool strict=false)
        {
            double best=double.PositiveInfinity;
            for(int i=0;i+Examples<=list.Count;i+=Examples)
            {
                double a=WordSound.Distance(list[i],sample);
                double b=WordSound.Distance(list[i+1],sample);
                if(Math.Min(a,b)>=2*best) continue;
                double c=WordSound.Distance(list[i+2],sample);
                double score=(Math.Min(a,b)+Math.Min(Math.Max(a,b),c))*.5;
                if(score>=best) continue;
                if(checkTolerance && (score>.17 || score>Tolerance(list,i,strict))) continue;
                best=score;
                if(best==0) break;
            }
            return best;
        }

        // Usually use the median pairwise distance. If Vosk strongly favors
        // a different ordinary word, require a match as tight as the closest
        // pair. One noisy example cannot widen that override threshold.
        static double Tolerance(List<float[][]> x,int i,bool strict)
        {
            var d=new[]{WordSound.Distance(x[i],x[i+1]),WordSound.Distance(x[i+1],x[i+2]),WordSound.Distance(x[i],x[i+2])};
            Array.Sort(d);
            if(strict) return Math.Max(.03,Math.Min(.115,d[0]*1.12+.015));
            return Math.Max(.04,Math.Min(.17,d[1]*1.12+.015));
        }

        internal bool Add(string word,float[][] sample)
        {
            if(sample==null || String.IsNullOrEmpty(word)) return false;
            List<float[][]> list;
            if(!Words.TryGetValue(word,out list)) Words.Add(word,list=new List<float[][]>());
            if(list.Count>=Examples) return false;
            // Don't silently enroll a click, a different word or a repeated
            // example of the preceding prompt as the next command.
            if(list.Count!=0 && list.Min(x=>WordSound.Distance(x,sample))>.36) return false;
            foreach(var pair in Words)
                if(pair.Key!=word && pair.Value.Count>=Examples && Score(pair.Key,sample)<.14) return false;
            list.Add(sample);
            return true;
        }

        internal string Resolve(string text,bool assigned,byte[] pcm,ref float confidence)
        {
            // Preserve explicit untrained mappings, safety words and repetitions.
            if(Words.Count==0 || (assigned && !Words.ContainsKey(text))) return text;
            if(Prefix && !text.StartsWith(L.T("taste ","key "),StringComparison.Ordinal)) return text;
            bool several=!assigned && text.Contains(" ") && (!Prefix || text.Count(c=>c==' ')>1);
            if(several)
            {
                string[] words=text.Split(' ');
                if(words.Contains(Settings.ReleaseWord.ToLowerInvariant()) ||
                   text.Contains(Settings.StopWord.ToLowerInvariant())) return text;
                for(int n=2;n<=6 && n<=words.Length;n++)
                    if(words.Length%n==0 && text==String.Join(" ",Enumerable.Repeat(String.Join(" ",words.Take(words.Length/n)),n))) return text;
            }
            var sample=WordSound.Extract(pcm);
            if(sample==null) return text;
            string best=null;
            double first=1,second=1,assignedCost=1;
            foreach(var pair in Words)
            {
                double cost=BestRound(pair.Value,sample);
                if(pair.Key==text) assignedCost=cost;
                if(cost<first) { second=first; first=cost; best=pair.Key; }
                else second=Math.Min(second,cost);
            }
            if(first>.17) return text;
            bool strict=!assigned && confidence>=.90f && text!="" && text!="[unk]";
            // A newer and more consistent round should not disqualify an
            // earlier match. Check each round against its own tolerance.
            first=BestRound(Words[best],sample,true,strict);
            if(first>.17) return text;
            if(several && (first>.1 || !best.Contains(" "))) return text;
            if(second-first<.065)
            {
                if(assigned && assignedCost-first<.065) { confidence=0; return ""; }
                return text;
            }
            // Require a close acoustic match to two examples. A transcript
            // such as "wir" alone can never become a command.
            if(!assigned && first>(text=="" || text=="[unk]" ? .145 : .115)) return text;
            if(assigned && text!=best && assignedCost-first<.1) return text;
            float estimate=(float)Math.Max(.55,.99-first*2.15);
            if(text!=best || confidence<estimate) confidence=estimate;
            return best;
        }

        // A failed attempt can be retried without duplicating examples. Read
        // the original again, including phrases absent from today's key map.
        internal WordPatterns AppendTo(string path)
        {
            if(Words.Count==0 || Words.Values.Any(x=>x.Count!=Examples)) throw new InvalidDataException();
            var combined=ReadAll(path,Prefix) ?? new WordPatterns {Prefix=Prefix};
            foreach(var pair in Words)
            {
                List<float[][]> list;
                if(!combined.Words.TryGetValue(pair.Key,out list))
                    combined.Words.Add(pair.Key,list=new List<float[][]>());
                list.AddRange(pair.Value);
            }
            combined.Save(path);
            return combined;
        }

        internal void Save(string path)
        {
            if(Words.Count==0) throw new InvalidDataException();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+".new";
            try
            {
                using(var writer=new BinaryWriter(File.Create(temp)))
                {
                    writer.Write(Format);
                    writer.Write(Words.Count);
                    foreach(var pair in Words)
                    {
                        if(pair.Value.Count==0 || pair.Value.Count%Examples!=0) throw new InvalidDataException();
                        writer.Write(pair.Key);
                        writer.Write(pair.Value.Count);
                        foreach(var sample in pair.Value)
                        {
                            writer.Write(sample.Length);
                            foreach(var frame in sample)
                                foreach(float value in frame) writer.Write(value);
                        }
                    }
                }
                if(File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally { if(File.Exists(temp)) File.Delete(temp); }
        }

        internal static WordPatterns Load(string path,Settings cfg)
        {
            var set=ReadAll(path,cfg.Prefix);
            if(set==null) return null;
            var available=new HashSet<string>(cfg.Commands.Select(b=>Id(b,cfg.Prefix)));
            foreach(string word in set.Words.Keys.Except(available).ToArray()) set.Words.Remove(word);
            return set.Words.Count==0 ? null : set;
        }

        internal static WordPatterns ReadAll(string path,bool prefix)
        {
            if(!File.Exists(path)) return null;
            using(var file=File.OpenRead(path)) return Read(file,prefix);
        }

        internal static WordPatterns Read(Stream file,bool prefix)
        {
            var set=new WordPatterns {Prefix=prefix};
            using(var reader=new BinaryReader(file))
            {
                int format=reader.ReadInt32();
                if(format!=LegacyFormat && format!=Format) throw new InvalidDataException();
                const int minimumBytes=sizeof(int)+WordSound.Min*WordSound.Bands*sizeof(float);
                int count=reader.ReadInt32();
                if(count<1 || count>(file.Length-file.Position)/(Examples*minimumBytes)) throw new InvalidDataException();
                for(int w=0;w<count;w++)
                {
                    string word=reader.ReadString();
                    if(word.Length<1 || word.Length>80 || set.Words.ContainsKey(word)) throw new InvalidDataException();
                    var list=set.Words[word]=new List<float[][]>();
                    int examples=format==LegacyFormat ? Examples : reader.ReadInt32();
                    if(examples<Examples || examples%Examples!=0 || examples>(file.Length-file.Position)/minimumBytes)
                        throw new InvalidDataException();
                    for(int i=0;i<examples;i++)
                    {
                        int n=reader.ReadInt32();
                        if(n<WordSound.Min || n>WordSound.Max) throw new InvalidDataException();
                        var sample=new float[n][];
                        for(int j=0;j<n;j++)
                        {
                            var frame=sample[j]=new float[WordSound.Bands];
                            for(int k=0;k<frame.Length;k++)
                            {
                                float value=reader.ReadSingle();
                                if(!(value>=-1 && value<=1)) throw new InvalidDataException();
                                frame[k]=value;
                            }
                        }
                        list.Add(sample);
                    }
                }
                if(file.Position!=file.Length) throw new InvalidDataException();
            }
            return set;
        }
    }
}
