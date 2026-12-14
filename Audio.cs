using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace VoxPad
{
    // Missing audio buffers are different from valid buffers full of silence.
    // Only device failures are eligible for a reconnect.
    internal sealed class InputLostException : IOException
    {
        internal InputLostException(string text,Exception inner=null) : base(text,inner) {}
    }

    internal sealed class Microphone
    {
        internal readonly uint Id;
        internal readonly string Name;
        internal Microphone(uint id, string name) { Id=id; Name=name; }
        public override string ToString() { return Name; }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Caps
        {
            public ushort vendor, model;
            public uint version;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string name;
            public uint formats;
            public ushort channels,reserved;
        }
        [DllImport("winmm.dll")] static extern uint waveInGetNumDevs();
        [DllImport("winmm.dll",CharSet=CharSet.Unicode)] static extern uint waveInGetDevCapsW(UIntPtr index, out Caps caps, uint size);
        internal static List<Microphone> List()
        {
            var list=new List<Microphone>();
            uint n=waveInGetNumDevs();
            for (uint i=0;i<n;++i)
            {
                Caps c;
                if (waveInGetDevCapsW(new UIntPtr(i),out c,(uint)Marshal.SizeOf(typeof(Caps)))==0)
                    list.Add(new Microphone(i,c.name));
            }
            return list;
        }
    }

    // Aufnahme im PCM-Format, ein Kanal mit 16 kHz und 16 Bit. Kein Speichern auf Platte.
    internal sealed class AudioInput : IDisposable
    {
        [StructLayout(LayoutKind.Sequential,Pack=2)] struct Format
        {
            public ushort type,channels;
            public uint rate,bytes;
            public ushort block,bits,extra;
        }
        [StructLayout(LayoutKind.Sequential)] struct Header
        {
            public IntPtr data;
            public uint capacity,used;
            public UIntPtr user;
            public uint flags,loops;
            public IntPtr next,reserved;
        }
        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, uint id, ref Format format, IntPtr callback, UIntPtr instance, uint mode);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);
        [DllImport("winmm.dll",CharSet=CharSet.Unicode)] static extern int waveInGetErrorTextW(int err, System.Text.StringBuilder text, int len);
        const int Bytes=640, Count=32;
        readonly int size=Marshal.SizeOf(typeof(Header));
        readonly AutoResetEvent ready=new AutoResetEvent(false);
        readonly IntPtr[] slots=new IntPtr[Count];
        IntPtr device;
        volatile bool finish;
        Thread worker;
        int prepared;
        static Format Pcm() { return new Format { type=1,channels=1,rate=16000,bytes=32000,block=2,bits=16 }; }
        internal static bool SupportsFormat(Microphone m)
        {
            IntPtr unused;
            var data=Pcm();
            return waveInOpen(out unused,m.Id,ref data,IntPtr.Zero,UIntPtr.Zero,1)==0;
        }
        static void Check(int error)
        {
            if (error==0) return;
            var b=new System.Text.StringBuilder(300);
            waveInGetErrorTextW(error,b,b.Capacity);
            throw new InvalidOperationException(L.T("Audioeingang (","Audio input (")+error+") · "+b);
        }
        internal AudioInput(Microphone mic,Action<byte[]> receive,Action<Exception> onError)
        {
            if (mic==null) throw new InvalidOperationException(L.T("Wähle ein verfügbares Mikrofon aus.","Select an available microphone."));
            var devices=Microphone.List();
            if (!devices.Exists(m=>m.Id==mic.Id && m.Name==mic.Name))
                throw new InvalidOperationException(L.T("Die Eingänge haben sich geändert. Aktualisiere die Mikrofonliste.","The available inputs changed. Refresh the microphone list."));
            try
            {
                var format=Pcm();
                Check(waveInOpen(out device,mic.Id,ref format,ready.SafeWaitHandle.DangerousGetHandle(),UIntPtr.Zero,0x50000));
                for (int i=0;i<slots.Length;++i)
                {
                    slots[i]=Marshal.AllocHGlobal(size+Bytes);
                    var hdr=new Header { data=IntPtr.Add(slots[i],size),capacity=Bytes };
                    Marshal.StructureToPtr(hdr,slots[i],false);
                    Check(waveInPrepareHeader(device,slots[i],size)); prepared++;
                    Check(waveInAddBuffer(device,slots[i],size));
                }
                Check(waveInStart(device));
                worker=new Thread(delegate()
                {
                    try
                    {
                        int next=0;
                        while(!finish)
                        {
                            if(!ready.WaitOne(2500)) throw new InputLostException(L.T("Vom gewählten Mikrofon kommen keine Daten mehr.","The selected input stopped sending audio."));
                            while(!finish)
                            {
                                IntPtr addr=slots[next];
                                var h=(Header)Marshal.PtrToStructure(addr,typeof(Header));
                                if((h.flags&1)==0) break;
                                if(h.used==0 || h.used>Bytes) throw new InputLostException(L.T("Die Audioverbindung wurde unterbrochen.","The audio connection was interrupted."));
                                var pcm=new byte[h.used];
                                Marshal.Copy(h.data,pcm,0,pcm.Length);
                                try { Check(waveInAddBuffer(device,addr,size)); }
                                catch(InvalidOperationException ex) { throw new InputLostException(ex.Message,ex); }
                                next=(next+1)%Count;
                                receive(pcm);
                            }
                        }
                    }
                    catch(Exception e) { if(!finish) onError(e); }
                });
                worker.IsBackground=true;
                worker.Name=L.T("VoxPad · Eingang","VoxPad · Input");
                worker.Start();
            }
            catch { Dispose(); throw; }
        }
        public void Dispose()
        {
            if (finish) return;
            finish=true; ready.Set();
            if(worker!=null && worker.IsAlive) worker.Join();
            if(device!=IntPtr.Zero)
            {
                waveInReset(device);
                for(int i=0;i<slots.Length;++i)
                {
                    if(slots[i]==IntPtr.Zero) continue;
                    if(i>=prepared || waveInUnprepareHeader(device,slots[i],size)==0)
                        Marshal.FreeHGlobal(slots[i]);
                }
                waveInClose(device); device=IntPtr.Zero;
            }
            ready.Dispose();
        }
    }

    // Der alternative Windows-Erkenner liest denselben ausgewählten Eingang.
    internal sealed class PcmStream : Stream
    {
        readonly Queue<byte[]> queue=new Queue<byte[]>();
        int offset;
        long position;
        bool ended;
        internal void Push(byte[] chunk)
        {
            lock(queue)
            {
                if(ended) return;
                if(queue.Count>=100) throw new IOException(L.T("Windows verarbeitet den Ton zu langsam. Wähle Vosk.","Windows is processing audio too slowly. Try Vosk."));
                queue.Enqueue(chunk);
                Monitor.PulseAll(queue);
            }
        }
        public override int Read(byte[] buf,int start,int count)
        {
            if(count==0) return 0;
            lock(queue)
            {
                int n=0;
                while(n<count && !ended)
                {
                    while(queue.Count==0 && !ended) Monitor.Wait(queue);
                    if (ended) break;
                    var first=queue.Peek();
                    int part=Math.Min(count-n,first.Length-offset);
                    Buffer.BlockCopy(first,offset,buf,start+n,part);
                    offset+=part; n+=part;
                    if(offset==first.Length) {offset=0;queue.Dequeue();}
                }
                position+=n;
                return n;
            }
        }
        protected override void Dispose(bool disposing)
        {
            lock(queue){ended=true;queue.Clear();Monitor.PulseAll(queue);}
            base.Dispose(disposing);
        }
        public override bool CanRead {get{return true;}}
        public override bool CanSeek {get{return false;}}
        public override bool CanWrite {get{return false;}}
        public override long Length {get{return Int64.MaxValue;}}
        public override long Position {get{return Interlocked.Read(ref position);}set{if(value!=Position) throw new NotSupportedException();}}
        public override void Flush(){}
        public override long Seek(long x,SeekOrigin y)
        {
            if((x==0 && y==SeekOrigin.Current) || (y==SeekOrigin.Begin && x==Position)) return Position;
            throw new NotSupportedException();
        }
        public override void SetLength(long x){throw new NotSupportedException();}
        public override void Write(byte[] b,int o,int c){throw new NotSupportedException();}
    }
}
