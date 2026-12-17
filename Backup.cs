using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace VoxPad
{
    // One snapshot for both languages. Only managed data can be included or
    // replaced. The preview and the restore use the very same validated bytes.
    internal sealed class Backup
    {
        const string Manifest="VoxPad-v1.sha256";
        const int MaxSize=128*1024*1024, MaxFiles=4096;
        static readonly string[] rootFiles={"Befehle.xml","Commands.en.xml","language.txt","update-check.txt",
            "Patterns.de.dat","Patterns.en.dat","Patterns.de.prefix.dat","Patterns.en.prefix.dat","wow-auto-de.txt","wow-auto-en.txt"};
        static readonly Regex profile=new Regex(@"\AProfiles/(de|en)/([a-fA-F0-9]{32}\.xml|selected\.txt)\z");
        readonly SortedDictionary<string,byte[]> files=new SortedDictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
        int total;
        internal int Games { get; private set; }
        internal int Commands { get; private set; }
        internal int Examples { get; private set; }
        internal string Summary
        {
            get { return Games+(Games==1 ? L.T(" Spielprofil"," game profile") : L.T(" Spielprofile"," game profiles"))+
                "   ·   "+Commands+(Commands==1 ? L.T(" Befehl"," command") : L.T(" Befehle"," commands"))+
                "   ·   "+Examples+L.T(" Beispiele"," samples"); }
        }

        static void CheckPath(string path)
        {
            if((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException();
        }
        static string Local(string root,string name)
        {
            if(!rootFiles.Contains(name) && !profile.IsMatch(name)) throw new InvalidDataException();
            var full=root;
            foreach(string part in name.Split('/'))
            {
                full=Path.Combine(full,part);
                CheckPath(full);
            }
            return full;
        }

        static byte[] ReadBytes(Stream source,long length,int limit)
        {
            if(length<0 || length>limit) throw new InvalidDataException();
            var bytes=new byte[(int)length];
            for(int n=0;n<bytes.Length;)
            {
                int read=source.Read(bytes,n,bytes.Length-n);
                if(read==0) throw new InvalidDataException();
                n+=read;
            }
            if(source.ReadByte()!=-1) throw new InvalidDataException();
            return bytes;
        }

        void Add(string name,Stream source,long size)
        {
            if((!rootFiles.Contains(name) && !profile.IsMatch(name)) || files.ContainsKey(name) || files.Count>=MaxFiles)
                throw new InvalidDataException();
            int limit=name.EndsWith(".dat",StringComparison.Ordinal) ? MaxSize : 256*1024;
            var bytes=ReadBytes(source,size,Math.Min(limit,MaxSize-total));
            total+=bytes.Length;
            files.Add(name,bytes);
        }

        static IEnumerable<string> Names(string root)
        {
            foreach(var name in rootFiles)
                if(File.Exists(Local(root,name))) yield return name;
            foreach(var code in new[]{"de","en"})
            {
                string prefix="Profiles/"+code+"/";
                string selected=Local(root,prefix+"selected.txt");
                if(File.Exists(selected)) yield return prefix+"selected.txt";
                string folder=Path.GetDirectoryName(selected);
                if(!Directory.Exists(folder)) continue;
                foreach(string file in Directory.EnumerateFiles(folder,"*.xml"))
                {
                    string name=prefix+Path.GetFileName(file);
                    if(profile.IsMatch(name)) yield return name;
                }
            }
        }

        internal static Backup Capture(string root)
        {
            var snapshot=new Backup();
            foreach(string name in Names(root))
                using(var src=File.OpenRead(Local(root,name))) snapshot.Add(name,src,src.Length);
            return snapshot;
        }

        // Include the effective preferences on a first run as well.
        internal void Defaults(string language,bool automatic)
        {
            if(!files.ContainsKey("language.txt")) files.Add("language.txt",Encoding.UTF8.GetBytes(language));
            if(!files.ContainsKey("update-check.txt")) files.Add("update-check.txt",Encoding.UTF8.GetBytes(automatic?"on":"off"));
        }

        void Validate()
        {
            if(!files.ContainsKey("language.txt") || !files.ContainsKey("update-check.txt")) throw new InvalidDataException();
            Games=Commands=Examples=0;
            foreach(var pair in files)
            {
                string name=pair.Key;
                using(var input=new MemoryStream(pair.Value,false))
                {
                    if(name.EndsWith(".xml",StringComparison.Ordinal))
                    {
                        var settings=Settings.Read(input,name=="Commands.en.xml" || name.StartsWith("Profiles/en/",StringComparison.Ordinal));
                        if(settings.IsGameProfile!=profile.IsMatch(name)) throw new InvalidDataException();
                        if(settings.IsGameProfile) Games++;
                        Commands+=settings.Commands.Count;
                    }
                    else if(name.EndsWith(".dat",StringComparison.Ordinal))
                        Examples+=WordPatterns.Read(input,name.Contains(".prefix.")).Words.Values.Sum(w=>w.Count);
                    else
                    {
                        string text=Encoding.UTF8.GetString(pair.Value).TrimStart('\uFEFF').Trim();
                        if(name=="language.txt") { if(text!="de" && text!="en") throw new InvalidDataException(); }
                        else if(name=="update-check.txt" || name=="wow-auto-de.txt" || name=="wow-auto-en.txt") { if(text!="on" && text!="off") throw new InvalidDataException(); }
                        else foreach(string id in text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
                        {
                            Guid parsed;
                            if(!Guid.TryParseExact(id,"N",out parsed)) throw new InvalidDataException();
                        }
                    }
                }
            }
        }

        byte[] Checksums()
        {
            var sb=new StringBuilder("VoxPad 1\n");
            using(var sha=SHA256.Create())
                foreach(var pair in files)
                    sb.Append(BitConverter.ToString(sha.ComputeHash(pair.Value)).Replace("-","")).Append("  ").Append(pair.Key).Append('\n');
            return Encoding.UTF8.GetBytes(sb.ToString());
        }

        static void Put(ZipArchive zip,string name,byte[] bytes)
        {
            using(var output=zip.CreateEntry(name,CompressionLevel.Fastest).Open()) output.Write(bytes,0,bytes.Length);
        }

        // Write and verify a sibling file before replacing an older backup.
        internal void Save(string path,bool checkContents=true)
        {
            if(!String.Equals(Path.GetExtension(path),".zip",StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
            if(checkContents) Validate();
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var zip=new ZipArchive(file,ZipArchiveMode.Create))
                {
                    foreach(var pair in files) Put(zip,pair.Key,pair.Value);
                    Put(zip,Manifest,Checksums());
                }
                if(!Read(temp,false).Checksums().SequenceEqual(Checksums())) throw new InvalidDataException();
                if(File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally { if(File.Exists(temp)) File.Delete(temp); }
        }

        internal static Backup Load(string path) { return Read(path,true); }

        static Backup Read(string path,bool validate)
        {
            var result=new Backup();
            byte[] expected=null;
            using(var file=File.OpenRead(path))
            {
                if(file.Length>MaxSize+4*1024*1024) throw new InvalidDataException();
                using(var zip=new ZipArchive(file,ZipArchiveMode.Read))
                {
                    if(zip.Entries.Count>MaxFiles+1) throw new InvalidDataException();
                    foreach(var entry in zip.Entries)
                    using(var stream=entry.Open())
                    {
                        if(entry.FullName==Manifest)
                        {
                            if(expected!=null) throw new InvalidDataException();
                            expected=ReadBytes(stream,entry.Length,1024*1024);
                        }
                        else result.Add(entry.FullName,stream,entry.Length);
                    }
                }
            }
            if(expected==null || !result.Checksums().SequenceEqual(expected)) throw new InvalidDataException();
            if(validate) result.Validate();
            return result;
        }

        static void SetFile(string root,string name,byte[] content)
        {
            string path=Local(root,name);
            if(content==null) { File.Delete(path); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    output.Write(content,0,content.Length);
                if(File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally { if(File.Exists(temp)) File.Delete(temp); }
        }

        internal string Restore(string root,bool automatic)
        {
            Validate();
            var old=Capture(root);
            var original=new HashSet<string>(old.files.Keys,StringComparer.OrdinalIgnoreCase);
            var folder=Path.Combine(root,"Backups");
            CheckPath(folder);
            Directory.CreateDirectory(folder);
            var safety=Path.Combine(folder,"VoxPad-before-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".zip");
            old.Defaults(L.Code,automatic);
            // Preserve even a damaged original so the user can recover it.
            old.Save(safety,false);
            var changed=new Stack<string>();
            try
            {
                foreach(string name in files.Keys.Union(original,StringComparer.OrdinalIgnoreCase))
                {
                    byte[] replacement;
                    files.TryGetValue(name,out replacement);
                    if(replacement!=null && original.Contains(name) && replacement.SequenceEqual(old.files[name])) continue;
                    SetFile(root,name,replacement);
                    changed.Push(name);
                }
                if(!Capture(root).Checksums().SequenceEqual(Checksums())) throw new IOException();
            }
            catch
            {
                bool complete=true;
                foreach(string name in changed)
                {
                    try { SetFile(root,name,original.Contains(name) ? old.files[name] : null); }
                    catch(Exception) { complete=false; }
                }
                if(!complete) throw new IOException(L.T("Rücksicherung unvollständig. Vorheriger Stand in ",
                    "Rollback incomplete. Previous data in ")+safety);
                throw;
            }
            return safety;
        }
    }

    internal sealed partial class App
    {
        Backup pendingBackup;
        bool backupBusy;
        string BackupFilter { get {return L.T("VoxPad-Sicherung (*.zip)|*.zip","VoxPad backup (*.zip)|*.zip");} }

        void SetupBackup()
        {
            Click("BackupMenu",delegate
            {
                if(Running || trainingInput!=null || keys.Any || backupBusy) return;
                pendingBackup=null;
                OpenPanel("BackupPanel");
                BackupMessage(L.T("VoxPad speichert Änderungen lokal","VoxPad saves changes locally"),
                    L.T("Mit „Alles speichern“ erstellst du eine zusätzliche Kopie. Beim Laden kannst du die Sicherung vor dem Ersetzen prüfen.",
                        "Choose “Save everything” to create a separate copy. You can review a backup before replacing your data."));
                Btn("BackupSave").Focus();
            });
            Click("BackupSave",delegate
            {
                if(backupBusy || Running) return;
                var dialog=new SaveFileDialog { Filter=BackupFilter,DefaultExt=".zip",AddExtension=true,OverwritePrompt=true,
                    FileName="VoxPad-"+DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss")+".zip" };
                if(dialog.ShowDialog(View)==true) RunBackup(dialog.FileName,true);
            });
            Click("BackupLoad",delegate
            {
                if(backupBusy || Running) return;
                var dialog=new OpenFileDialog { Filter=BackupFilter,DefaultExt=".zip",CheckFileExists=true };
                if(dialog.ShowDialog(View)==true) RunBackup(dialog.FileName,false);
            });
            Click("BackupApply",delegate { if(pendingBackup!=null) RunBackup(null,false); });
            Click("BackupBack",CloseDialog);
            View.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e) { if(backupBusy) e.Cancel=true; };
        }

        void BackupMessage(string title,string info,string path=null,bool warning=false)
        {
            Text("BackupStatus").Text=title;
            Text("BackupStatus").Foreground=warning ? warn : green;
            Text("BackupInfo").Text=info;
            Text("BackupPath").Text=path??"";
            Text("BackupPath").ToolTip=path;
            Show("BackupPath",path!=null);
            Show("BackupApply",pendingBackup!=null);
            Btn("BackupBack").Content=pendingBackup==null ? L.T("Schließen","Close") : L.T("Abbrechen","Cancel");
        }

        async void RunBackup(string path,bool save)
        {
            await BackupOperation(path,save);
        }

        internal async Task BackupOperation(string path,bool save)
        {
            if(backupBusy || Running || keys.Any || trainingInput!=null || !Ui<Border>("BackupPanel").IsEnabled ||
                Ui<Border>("BackupPanel").Visibility!=Visibility.Visible) return;
            var candidate=pendingBackup;
            if(path==null && (save || candidate==null)) return;
            pendingBackup=null;
            backupBusy=true;
            bool automatic=Automatic.IsChecked==true;
            Ui<Border>("BackupPanel").IsEnabled=false;
            BackupMessage(save ? L.T("Speichere …","Saving …") : path!=null ? L.T("Prüfe Datei …","Checking file …") :
                L.T("Stelle Sicherung wieder her …","Restoring backup …"),L.T("Bitte kurz warten.","Please wait."));
            try
            {
                if(save)
                {
                    if(loadFailed) throw new InvalidDataException();
                    // Existing files already contain the user's saved data.
                    // Materialize the defaults only for a first-time export.
                    if(!File.Exists(file)) Config.Save(file);
                    var snapshot=await Task.Run(delegate
                    {
                        var data=Backup.Capture(dataDir);
                        data.Defaults(L.Code,automatic);
                        data.Save(path);
                        return data;
                    });
                    BackupMessage(L.T("Sicherung gespeichert und geprüft","Backup saved and verified"),snapshot.Summary,path);
                }
                else if(path!=null)
                {
                    pendingBackup=await Task.Run(()=>Backup.Load(path));
                    BackupMessage(pendingBackup.Summary,L.T(
                        "Diese Sicherung ersetzt alle Profile, Einstellungen und Trainingsdaten beider Sprachen. VoxPad sichert den bisherigen Stand vorher lokal.",
                        "This backup will replace all profiles, settings and training for both languages. VoxPad saves a local copy of your current data first."),path,true);
                }
                else
                {
                    string safety=await Task.Run(()=>candidate.Restore(dataDir,automatic));
                    ChangeLanguage(false,true);
                    BackupMessage(L.T("Sicherung wiederhergestellt","Backup restored"),candidate.Summary+"\n"+
                        L.T("Der bisherige Stand liegt im Ordner %LOCALAPPDATA%\\SprachTaste\\Backups.",
                            "Your previous data is in %LOCALAPPDATA%\\SprachTaste\\Backups."),safety);
                }
            }
            catch(Exception ex)
            {
                pendingBackup=null;
                BackupMessage(save?L.T("Speichern fehlgeschlagen","Save failed") :
                    path!=null?L.T("Sicherung abgelehnt · nichts geändert","Backup rejected · no changes") :
                    L.T("Wiederherstellung fehlgeschlagen","Restore failed"),
                    ex is InvalidDataException || ex is System.Xml.XmlException || ex is FormatException || ex is EndOfStreamException ?
                    L.T("Prüfe das Dateiformat und die Daten oder wähle eine andere VoxPad-Sicherung.",
                        "Check the format and data or choose another VoxPad backup.") : ex.Message,null,true);
            }
            finally
            {
                backupBusy=false;
                Ui<Border>("BackupPanel").IsEnabled=true;
                Btn("BackupBack").Focus();
            }
        }
    }
}
