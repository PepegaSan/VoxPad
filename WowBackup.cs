using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace VoxPad
{
    internal sealed class WowBackup
    {
        internal const string Entry="WoW/VoxPad.xml";
        internal const int Limit=8*1024*1024;
        const int CharacterLimit=512, DiskLimit=32*1024*1024;
        readonly string[] rows;
        readonly Dictionary<string,string> revisions=new Dictionary<string,string>();
        readonly List<WowCharacter> characters=new List<WowCharacter>();
        internal int CharacterCount {get {return characters.Count;}}
        internal int Reviews {get {return characters.Count(c=>c.NeedsReview(revisions));}}
        internal string Summary
        {
            get {
                string info="WoW Forever · "+rows.Length+L.T(" Belegungen · "," bindings · ")+CharacterCount+
                    (CharacterCount==1 ? L.T(" Charakter"," character") : L.T(" Charaktere"," characters"));
                if(Reviews>0) info+=L.T(" · Erneut bestätigen: "," · Reconfirm: ")+Reviews;
                return info;
            }
        }

        // Paths are local choices, never values from the backup.
        static string GameFor(string addon)
        {
            if(String.IsNullOrWhiteSpace(addon) || !Path.IsPathRooted(addon) || addon.StartsWith(@"\\") ||
                !addon.TrimEnd('\\').EndsWith(@"\_forever_\Interface\AddOns\VoxPad",StringComparison.OrdinalIgnoreCase)) return null;
            var game=Path.GetFullPath(Path.Combine(addon,@"..\..\.."));
            return File.Exists(Path.Combine(game,"Wow.exe")) ? game : null;
        }
        internal static string FindGame(string root,string current=null,bool installed=false)
        {
            string known=Path.Combine(root,"wow-addon.txt");
            var game=GameFor(current) ?? (File.Exists(known) ? GameFor(File.ReadAllText(known).Trim()) : null);
            if(game!=null) return game;
            var home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SprachTaste");
            // Do not search the real machine when working with an isolated data directory.
            if(!String.Equals(root,home,StringComparison.OrdinalIgnoreCase)) return null;
            var folders=new List<string> {Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)};
            folders.AddRange(DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed).Select(d=>d.RootDirectory.FullName));
            var choices=folders.Where(p=>!String.IsNullOrEmpty(p)).Select(p=>Path.Combine(p,@"World of Warcraft\_forever_"))
                .Where(p=>File.Exists(Path.Combine(p,"Wow.exe"))).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var existing=choices.Where(g=>File.Exists(Path.Combine(g,@"Interface\AddOns\VoxPad\VoxPad.toc"))).ToArray();
            if(existing.Length==1) return existing[0];
            return !installed && choices.Length==1 ? choices[0] : null;
        }

        internal static bool IsRunning(string game)
        {
            foreach(var p in Process.GetProcessesByName("Wow"))
            using(p)
            {
                try
                {
                    var module=p.MainModule;
                    if(module==null || String.Equals(module.FileName,Path.Combine(game,"Wow.exe"),StringComparison.OrdinalIgnoreCase))return true;
                }
                catch(InvalidOperationException) {}
                catch(System.ComponentModel.Win32Exception){return true;}
            }
            return false;
        }
        static readonly Regex Key=new Regex(@"\A(?:ALT-)?(?:CTRL-)?(?:SHIFT-)?(?:[A-Z0-9]|NUMPAD[0-9]|F(?:[1-79]|1[0-2])|SPACE|BACKSPACE|PAGEUP|PAGEDOWN|HOME|END|LEFT|RIGHT|UP|DOWN)\z");
        static bool Voice(string key)
        {
            return key.StartsWith("CTRL-SHIFT-",StringComparison.Ordinal) || key.StartsWith("ALT-CTRL-",StringComparison.Ordinal);
        }
        WowBackup(string[] lines)
        {
            rows=lines;
            // Keep the installed export even if the desktop profile has since
            // been edited. Recompute the same revision as readProfiles in Lua.
            WowTransfer.FormatRows(rows);
            var reserved=new Dictionary<string,SortedSet<string>>();
            var names=new Dictionary<string,string>();
            var catalog=new HashSet<string>(WowSpell.All.Select(s=>String.Join("\t",s.ClassId,s.German,s.English,s.Alternative??"-")));
            foreach(var line in rows)
            {
                var f=line.Split('\t');
                string id=f[0],kind=f[2],key=f[3],voice=f[4],mode=f[5],lang=id.Substring(0,2);
                bool auto=kind.EndsWith("@auto",StringComparison.Ordinal);
                string cls=auto ? kind.Substring(0,kind.Length-5) : kind;
                if(line.Contains(";") || Encoding.UTF8.GetByteCount(line)>640 ||
                    (key!="-" && !Key.IsMatch(key)) || (voice!="-" && !Key.IsMatch(voice)) ||
                    (key=="-" || auto) && !Voice(voice) || mode=="auto" || !WowForms.Codes.Contains(mode))
                    throw new InvalidDataException();
                string header=f[1]+"\t"+kind;
                if(names.ContainsKey(id) && names[id]!=header) throw new InvalidDataException();
                names[id]=header;
                if(f[8]=="KEY")
                {
                    if(!auto || key.Length!=1 || !"0123456789".Contains(key) || mode!="any" || f[6]!="-" || f[7]!="-" ||
                        !WowSpell.All.Any(s=>s.ClassId==cls)) throw new InvalidDataException();
                }
                else if(!catalog.Contains(String.Join("\t",cls,f[6],f[7],f[8]))) throw new InvalidDataException();
                if(auto)
                {
                    if(!reserved.ContainsKey(lang)) reserved[lang]=new SortedSet<string>(StringComparer.Ordinal);
                    reserved[lang].Add(voice);
                }
            }
            foreach(var group in rows.GroupBy(l=>l.Split('\t')[0]))
            {
                if(group.Count()>Settings.MaxCount) throw new InvalidDataException();
                string revision=String.Join("\n",group)+"\n";
                if(names[group.Key].EndsWith("@auto",StringComparison.Ordinal))
                    revision+=String.Join(" ",reserved[group.Key.Substring(0,2)]);
                revisions.Add(group.Key,revision);
            }
        }

        static string Child(string root,string component)
        {
            var path=Path.Combine(root,component);
            try
            {
                if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException(L.T("WoW-Ordnerverknüpfung gefunden. Keine Änderung.","Linked WoW path found. Nothing changed."));
            }
            catch(FileNotFoundException){} catch(DirectoryNotFoundException){}
            return path;
        }
        static string AccountRoot(string game)
        {
            return Child(Child(game,"WTF"),"Account");
        }
        static string CharacterFile(string game,WowCharacter c)
        {
            var folder=AccountRoot(game);
            foreach(string part in new[]{c.Account,c.Realm,c.Name,"SavedVariables","VoxPad.lua"}) folder=Child(folder,part);
            return folder;
        }
        static IEnumerable<string> Folders(string root)
        {
            if(!Directory.Exists(root)) yield break;
            foreach(string path in Directory.EnumerateDirectories(root))
                if((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0) yield return path;
        }
        internal static WowBackup Capture(string game)
        {
            if(game==null) return null;
            var addon=WowInstall.Destination(game);
            var bindings=Child(addon,"Bindings.lua");
            bool installed=File.Exists(bindings);
            if(!installed && File.Exists(Child(addon,"VoxPad.toc"))) throw new InvalidDataException();
            var snapshot=new WowBackup(installed ? WowTransfer.Read(bindings) : new string[0]);
            int total=0;
            foreach(string account in Folders(AccountRoot(game)))
            foreach(string realm in Folders(account))
            foreach(string name in Folders(realm))
            {
                string path=Child(Child(name,"SavedVariables"),"VoxPad.lua");
                if(!File.Exists(path) || new FileInfo(path).Length==0) continue;
                var c=new WowCharacter(Path.GetFileName(account),Path.GetFileName(realm),Path.GetFileName(name));
                if(snapshot.characters.Count>=CharacterLimit) throw new InvalidDataException();
                var bytes=Backup.ReadLocal(path,Math.Min(DiskLimit-total,WowCharacter.Limit));
                total+=bytes.Length;
                c.Read(bytes);
                snapshot.characters.Add(c);
            }
            return installed || snapshot.characters.Count>0 ? snapshot : null;
        }
        internal byte[] Export()
        {
            var data=new XElement("VoxPadWoW",new XAttribute("version",1),
                new XElement("Bindings",String.Join("\n",rows)),characters.Select(c=>c.Export()));
            return Encoding.UTF8.GetBytes(data.ToString(SaveOptions.DisableFormatting));
        }
        internal static WowBackup Load(Stream stream)
        {
            var limits=new XmlReaderSettings {DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=Limit};
            XElement data;
            using(var xml=XmlReader.Create(stream,limits))data=XElement.Load(xml);
            if(data.Name!="VoxPadWoW" || (string)data.Attribute("version")!="1" || data.Attributes().Count()!=1 ||
                data.Elements("Bindings").Count()!=1 || data.Element("Bindings").HasElements ||
                data.Element("Bindings").HasAttributes || data.Nodes().Any(x=>!(x is XElement))) throw new InvalidDataException();
            var snapshot=new WowBackup(WowTransfer.ParseRows(data.Element("Bindings").Value));
            var identities=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int total=0;
            foreach(var node in data.Elements().Where(e=>e.Name!="Bindings"))
            {
                var c=WowCharacter.Import(node);
                if(!identities.Add(c.Identity) || identities.Count>CharacterLimit) throw new InvalidDataException();
                total+=c.Render(snapshot.revisions).Length;
                if(total>DiskLimit) throw new InvalidDataException();
                snapshot.characters.Add(c);
            }
            return snapshot;
        }

        internal void Restore(string root,string game,Action<string,byte[]> replace)
        {
            if(IsRunning(game)) throw new IOException(L.T("Schließe WoW vor der Wiederherstellung.","Close WoW before restoring."));
            string dest=WowInstall.Destination(game);
            var changes=WowInstall.Plan(dest);
            // The trusted EXE supplies the code and the Lua wrapper. Files
            // from the ZIP can only fill validated data fields.
            changes["Bindings.lua"]=Encoding.UTF8.GetBytes(WowTransfer.FormatRows(rows));
            foreach(var file in changes) replace(Child(dest,file.Key),file.Value);
            foreach(var c in characters)
            {
                string path=CharacterFile(game,c);
                byte[] bytes=c.Render(revisions);
                replace(path,bytes);
            }
            replace(Child(root,"wow-addon.txt"),Encoding.UTF8.GetBytes(dest));
            if(!WowTransfer.Read(Path.Combine(dest,"Bindings.lua")).SequenceEqual(rows)) throw new IOException();
        }
    }
}
