using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Linq;

namespace VoxPad
{
    internal class Target
    {
        internal IntPtr Handle;
        internal uint ProcessId;
        internal string Title;
        internal string Program;
        public override string ToString() { return Title; }
        internal virtual bool Exists
        {
            get
            {
                uint id;
                return Native.GetWindowThreadProcessId(Handle, out id) != 0 && id == ProcessId;
            }
        }
        internal virtual bool IsActive { get { return Native.GetForegroundWindow() == Handle && Exists; } }
        readonly Keyboard.Output output = new Keyboard.Output();
        internal virtual Outcome SendDown(string key, out Func<bool> up)
        {
            uint id;
            uint thread = Native.GetWindowThreadProcessId(Handle,out id);
            if (thread == 0 || id != ProcessId) { up=null; return Outcome.Inactive; }
            return output.Press(key,thread,()=>IsActive,out up);
        }

        internal static List<Target> List()
        {
            uint own = (uint)Process.GetCurrentProcess().Id;
            var result = new List<Target>();
            Native.EnumWindows(delegate(IntPtr h, IntPtr context)
            {
                uint id;
                if (!Native.IsWindowVisible(h) || Native.GetWindowThreadProcessId(h, out id) == 0 || own == id) return true;
                int cloaked;
                if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                var text = new StringBuilder(512);
                if (Native.GetWindowText(h, text, text.Capacity) == 0) return true;
                string title = text.ToString().Trim();
                if (title.Length == 0 || title == "Program Manager") return true;
                string process;
                try { using (var p = Process.GetProcessById((int)id)) process = p.ProcessName; }
                catch { process = null; }
                result.Add(new Target { Handle = h, ProcessId = id, Program=process, Title = (process ?? id.ToString()) + "  ·  " + title });
                return true;
            }, IntPtr.Zero);
            result.Sort((x,y) => String.Compare(x.Title, y.Title, StringComparison.CurrentCultureIgnoreCase));
            return result;
        }
    }

    internal static class Native
    {
        internal delegate bool EnumProc(IntPtr hwnd, IntPtr param);
        [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc cb, IntPtr a);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern int GetWindowText(IntPtr hwnd, StringBuilder s, int max);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("dwmapi.dll")] internal static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
        [DllImport("dwmapi.dll")] internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    }

    internal static class Keyboard
    {
        internal const int HotkeyId = 0x4D2;
        internal static readonly Dictionary<string,int> Keys = MakeKeys();
        // The last component is always one of the original key IDs. Keeping the
        // whole chord in Taste prevents older readers from sending just its base.
        internal static string Chord(string key,bool ctrl,bool shift,bool alt,bool win)
        {
            return (win?"Win+":"")+(ctrl?"Ctrl+":"")+(shift?"Shift+":"")+(alt?"Alt+":"")+key;
        }
        internal static string MainKey(string chord) { return chord.Substring(chord.LastIndexOf('+')+1); }
        internal static string Modifiers(string chord) { return chord.Substring(0,chord.LastIndexOf('+')+1); }
        internal static bool Valid(string chord)
        {
            if(String.IsNullOrEmpty(chord)) return false;
            string key=MainKey(chord);
            return Keys.ContainsKey(key) && chord==Chord(key,chord.Contains("Ctrl+"),chord.Contains("Shift+"),chord.Contains("Alt+"),chord.Contains("Win+"));
        }
        internal static bool Reserved(string chord)
        {
            string key=MainKey(chord);
            return (chord.Contains("Alt+") && (key=="Tab" || key=="F4" || key=="Esc" || key=="Leertaste"))
                || (chord.Contains("Ctrl+") && key=="Esc");
        }
        static Dictionary<string,int> MakeKeys()
        {
            var keys = new Dictionary<string,int>();
            for (int i=0; i<=9; i++) keys.Add(i.ToString(), 0x30+i);
            for (char c='A'; c<='Z'; c++) keys.Add(c.ToString(), c);
            keys.Add("Leertaste", 0x20);
            keys.Add("Tab", 0x09);
            keys.Add("Esc", 0x1B);
            keys.Add("Enter", 0x0D);
            keys.Add("Rücktaste", 0x08);
            string[] nav = { "Bild auf", "Bild ab", "Ende", "Pos 1", "Links", "Oben", "Rechts", "Unten" };
            for (int i=0; i<nav.Length; i++) keys.Add(nav[i], 0x21+i);
            for (int i=1; i<=12; i++) if (i != 8) keys.Add("F"+i, 0x6F+i);
            for (int i=0; i<=9; i++) keys.Add("Num "+i, 0x60+i);
            return keys;
        }

        [StructLayout(LayoutKind.Sequential)] internal struct KeyData
        {
            public ushort vk, scan;
            public uint flags, time;
            public UIntPtr extra;
        }
        [StructLayout(LayoutKind.Sequential)] struct MouseData
        {
            public int x,y;
            public uint data, flags, time;
            public UIntPtr extra;
        }
        [StructLayout(LayoutKind.Explicit)] internal struct Union
        {
            [FieldOffset(0)] public KeyData key;
            [FieldOffset(0)] private MouseData mouse;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct Input
        {
            public uint type;
            public Union body;
        }
        [DllImport("user32.dll", SetLastError=true)] static extern uint SendInput(uint count, Input[] input, int size);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint threadId);
        [DllImport("user32.dll", EntryPoint="MapVirtualKeyExW")] static extern uint MapVirtualKeyEx(uint key, uint mode, IntPtr layout);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        internal static bool StopPressed { get { return (GetAsyncKeyState(0x77) & 0x8000) != 0; } }
        internal static Input[] Build(int code, uint threadId)
        {
            uint scan = MapVirtualKeyEx((uint)code, 4, GetKeyboardLayout(threadId));
            // Der Ziffernblock hat eigene Scancodes, unabhängig vom Num-Lock-Zustand.
            if (code >= 0x60 && code <= 0x69) scan = new uint[] { 0x52,0x4f,0x50,0x51,0x4b,0x4c,0x4d,0x47,0x48,0x49 }[code-0x60];
            if (scan == 0) return null;
            var down = new Input { type = 1 };
            down.body.key.scan = (ushort)(scan & 255);
            bool extended = (code >= 0x21 && code <= 0x28) || (scan & 0xFF00) == 0xE000;
            down.body.key.flags = 8u | (extended ? 1u : 0u);
            var up = down;
            up.body.key.flags |= 2u;
            return new[] { down, up };
        }

        // One output per target. The real sender and the test sender both use
        // the same scan codes, focus checks, partial writes and key-up ordering.
        internal sealed class Output
        {
            readonly Func<int,bool> pressed;
            readonly Func<Input[],int> send;
            static readonly int size=Marshal.SizeOf(typeof(Input));
            static readonly string[] names={"Win+","Ctrl+","Shift+","Alt+"};
            static readonly int[] left={0x5B,0xA2,0xA0,0xA4}, right={0x5C,0xA3,0xA1,0xA5};
            string held="";
            int owners;
            Input[] modifierUps;

            internal Output() : this(k=>(GetAsyncKeyState(k)&0x8000)!=0,
                batch=>(int)SendInput((uint)batch.Length,batch,size)) {}
            internal Output(Func<int,bool> isPressed,Func<Input[],int> write)
            {
                pressed=isPressed; send=write;
            }

            // Retry only events that Windows has not accepted. Releases must
            // still work after a focus change and after a partial key-down.
            Func<bool> Release(Input[] events)
            {
                int offset=0;
                return delegate
                {
                    for(int i=0;i<2 && offset<events.Length;i++)
                        offset+=send(offset==0 ? events : events.Skip(offset).ToArray());
                    return offset==events.Length;
                };
            }

            internal Outcome Press(string chord,uint thread,Func<bool> active,out Func<bool> release)
            {
                release=null;
                if(!Valid(chord) || Reserved(chord)) return Outcome.Blocked;
                string mods=Modifiers(chord);
                int vk=Keys[MainKey(chord)];
                if((owners>0 && mods!=held) || pressed(vk)) return Outcome.Blocked;
                var codes=new List<int>();
                for(int i=0;i<names.Length;i++)
                {
                    // Never take ownership of a user's modifier. A second
                    // matching chord can share our own left-hand modifier.
                    if(pressed(right[i]) || pressed(left[i])!=held.Contains(names[i])) return Outcome.Blocked;
                    if(owners==0 && mods.Contains(names[i])) codes.Add(left[i]);
                }
                codes.Add(vk);
                var pairs=codes.Select(k=>Build(k,thread)).ToArray();
                if(pairs.Any(p=>p==null)) return Outcome.Failed;
                var down=pairs.Select(p=>p[0]).ToArray();
                if(!active()) return Outcome.Inactive;
                int sent=send(down);
                if(sent!=down.Length)
                {
                    if(sent>0) release=Release(pairs.Take(sent).Reverse().Select(p=>p[1]).ToArray());
                    return Outcome.Failed;
                }
                if(mods.Length!=0)
                {
                    if(owners==0)
                    {
                        held=mods;
                        modifierUps=pairs.Take(pairs.Length-1).Reverse().Select(p=>p[1]).ToArray();
                    }
                    owners++;
                }
                Func<bool> up=null;
                bool last=false;
                release=delegate
                {
                    if(up==null)
                    {
                        var mainUp=new[]{pairs.Last()[1]};
                        if(mods.Length!=0) { owners--; last=owners==0; }
                        up=Release(last ? mainUp.Concat(modifierUps).ToArray() : mainUp);
                    }
                    if(!up()) return false;
                    if(last) { held=""; modifierUps=null; }
                    return true;
                };
                return Outcome.Delivered;
            }
        }
    }

    internal delegate Outcome PressDown(string key, out Func<bool> release);

    // Identische Logik für Vorschau und Spiel. Nur der Ausgabekanal wird ausgetauscht.
    internal sealed class HeldKeys
    {
        sealed class Entry
        {
            public Binding Command;
            public long Until;
            public Func<bool> Up;
        }
        readonly Dictionary<string,Entry> active = new Dictionary<string,Entry>();
        static readonly Dictionary<string,string> opposites = new Dictionary<string,string> {
            {"W","S"},{"S","W"},{"A","D"},{"D","A"},
            {"Links","Rechts"},{"Rechts","Links"},{"Oben","Unten"},{"Unten","Oben"}
        };
        internal bool Any { get { return active.Count > 0; } }
        internal bool HasModifiers { get { return active.Values.Any(e=>e.Command.Key.Contains("+")); } }
        internal IEnumerable<Binding> Held { get { return active.Values.Where(e=>e.Command.Duration!=0).Select(e=>e.Command); } }
        internal static Outcome Simulate(string key, out Func<bool> release)
        {
            release = delegate { return true; };
            return Outcome.Preview;
        }
        internal Outcome Apply(Binding cmd, long now, PressDown down)
        {
            Entry existing;
            var key=Keyboard.MainKey(cmd.Key);
            var mods=Keyboard.Modifiers(cmd.Key);
            if (active.TryGetValue(key, out existing))
            {
                if (existing.Command.Key!=cmd.Key || existing.Command.Duration == 0 || cmd.Duration == 0) return Outcome.Blocked;
                return Release(key) ? Outcome.Released : Outcome.Failed;
            }
            string opposite=null;
            if(cmd.Duration!=0) opposites.TryGetValue(key,out opposite);
            foreach(var pair in active)
            {
                string other=Keyboard.Modifiers(pair.Value.Command.Key);
                if(pair.Key!=opposite && other.Length>0 && other!=mods) return Outcome.Blocked;
            }
            if (opposite!=null && !Release(opposite)) return Outcome.Failed;
            var entry = new Entry { Command=cmd, Until=cmd.Duration==-1 ? long.MaxValue : now+(cmd.Duration==0 ? 55 : cmd.Duration) };
            var result = down(cmd.Key, out entry.Up);
            if (result==Outcome.Delivered || result==Outcome.Preview) active.Add(key,entry);
            else if(entry.Up!=null && !entry.Up()) active.Add(key,entry);
            return result;
        }
        bool Release(string key)
        {
            Entry entry;
            if (!active.TryGetValue(key,out entry)) return true;
            if (!entry.Up()) return false;
            active.Remove(key);
            return true;
        }
        internal bool ReleaseAll()
        {
            bool ok = true;
            foreach (var key in active.Keys.ToArray()) ok &= Release(key);
            return ok;
        }
        internal bool Tick(long now, out bool expired)
        {
            expired = false;
            bool ok = true;
            foreach (var pair in active.Where(x => x.Value.Until <= now).ToArray())
            {
                expired |= pair.Value.Command.Duration != 0;
                ok &= Release(pair.Key);
            }
            return ok;
        }
    }
}
