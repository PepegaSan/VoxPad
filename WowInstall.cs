using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows;
using Microsoft.Win32;

namespace VoxPad
{
    internal static class WowInstall
    {
        static readonly string[] OldScripts={
            "B43AB7812699CA4DD987D8CFB9E881CAD80447D5BB5741BF1A29DE89488FC081", // 1.9
            "FBBB7EB3E4A9120AAF0AF937C19784D1341F11B3CB3DC88EDB73427ECE45735C", // 1.10
            "8DFDA3A0DA6FF9348F2E5401AF02CB3CDBC9DC655BB1AD5A6F3C0ADF42A33969"  // 1.11
        };
        static readonly string[] OldManifests={
            "EA49D3546124F4B92D19471C4A37CBBE3038F897D51E83BDB171D4D2282F20BC",
            "4B9D621D2190356B3EF920D3AE55FFFE6DC82FDBFACC818E877A1446E85133CC",
            "7F5C197276DC9CF7AD81714A4417764D3A2675C2C10DAE6B2755C5805506B420"
        };

        internal static byte[] Embedded(string name)
        {
            using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream("Addon."+name))
            using(var data=new MemoryStream()) {src.CopyTo(data);return data.ToArray();}
        }
        static void CheckDirectory(string path)
        {
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0 || !Directory.Exists(path))
                throw new IOException(L.T("Ordnerverknüpfungen werden übersprungen.","Cannot install through folder links."));
        }
        internal static string Destination(string game)
        {
            var root=Path.GetFullPath(game);
            if(root.StartsWith(@"\\") || !String.Equals(Path.GetFileName(root),"_forever_",StringComparison.OrdinalIgnoreCase)
                || !File.Exists(Path.Combine(root,"Wow.exe")))
                throw new InvalidDataException(L.T("Wähle Wow.exe im Ordner _forever_.","Select Wow.exe in the _forever_ folder."));
            CheckDirectory(root);
            foreach(string name in new[]{"Interface","AddOns","VoxPad"})
            {
                root=Path.Combine(root,name);
                if(Directory.Exists(root) || File.Exists(root)) CheckDirectory(root);
            }
            return root;
        }
        static bool NeedsUpdate(string file,byte[] content,string[] previous)
        {
            if((File.GetAttributes(file)&FileAttributes.ReparsePoint)==0 && new FileInfo(file).Length<=1024*1024)
            {
                var old=File.ReadAllBytes(file);
                if(content.SequenceEqual(old)) return false;
                using(var hash=SHA256.Create())
                    if(previous.Contains(BitConverter.ToString(hash.ComputeHash(old)).Replace("-",""))) return true;
            }
            throw new InvalidDataException(L.T("Eigene Änderungen im Add-on. Die Dateien bleiben erhalten.","Custom add-on files found. Nothing was changed."));
        }
        // Validate both files before either is changed. Restores use this
        // same installer plan but journal file replacements for rollback.
        internal static Dictionary<string,byte[]> Plan(string dest)
        {
            var changes=new Dictionary<string,byte[]>();
            bool existing=Directory.Exists(dest) && Directory.EnumerateFileSystemEntries(dest).Any();
            foreach(var name in new[]{"VoxPad.lua","VoxPad.toc"})
            {
                var bytes=Embedded(name);
                var path=Path.Combine(dest,name);
                if(!File.Exists(path) || NeedsUpdate(path,bytes,name=="VoxPad.lua" ? OldScripts : OldManifests))
                    changes.Add(name,bytes);
            }
            if(existing) WowTransfer.Read(Path.Combine(dest,"Bindings.lua"));
            else changes.Add("Bindings.lua",Embedded("Bindings.lua"));
            return changes;
        }
        static void Replace(string file,byte[] bytes)
        {
            string temp=file+Guid.NewGuid().ToString("N")+".tmp";
            try {File.WriteAllBytes(temp,bytes);File.Replace(temp,file,null);}
            finally {if(File.Exists(temp)) File.Delete(temp);}
        }
        internal static string Install(string game)
        {
            string dest=Destination(game);
            var changes=Plan(dest);
            Directory.CreateDirectory(dest);
            Destination(game);
            foreach(var item in changes)
            {
                string path=Path.Combine(dest,item.Key);
                if(File.Exists(path)) Replace(path,item.Value);
                else using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    f.Write(item.Value,0,item.Value.Length);
            }
            return dest;
        }
    }

    internal sealed partial class App
    {
        void InstallWowAddon()
        {
            if(Running) return;
            try
            {
                var game=wowDirectory==null ? null : Path.GetFullPath(Path.Combine(wowDirectory,@"..\..\.."));
                if(game==null || !File.Exists(Path.Combine(game,"Wow.exe")))
                {
                    var dialog=new OpenFileDialog {Title=L.T("Wähle Wow.exe im Ordner _forever_.","Choose Wow.exe in the _forever_ folder."),
                        Filter="WoW Forever|Wow.exe",CheckFileExists=true};
                    if(dialog.ShowDialog(View)!=true) return;
                    game=Path.GetDirectoryName(dialog.FileName);
                }
                string dest=WowInstall.Destination(game);
                if(MessageBox.Show(View,L.T("VoxPad für WoW Forever in diesem Ordner installieren oder aktualisieren? Bereits übertragene Profile bleiben erhalten.",
                    "Install or update VoxPad for WoW Forever here? Previously transferred profiles will be kept.")+"\n\n"+dest,
                    "VoxPad",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
                wowDirectory=WowInstall.Install(game);
                ShowDestination();
                Text("SendInfo").Foreground=green;
                Text("SendInfo").Text=L.T("Add-on bereit. Übertrage die Belegung und starte WoW einmal vollständig neu.",
                    "Add-on ready. Send your bindings and restart WoW completely once.");
            }
            catch(Exception e)
            {
                Text("SendInfo").Foreground=warn;
                Text("SendInfo").Text=L.T("Installation fehlgeschlagen. ","Install failed. ")+e.Message;
            }
        }
    }
}
