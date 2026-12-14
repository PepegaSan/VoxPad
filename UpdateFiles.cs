using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;

namespace VoxPad
{
    // The app and its short-lived installer share the same validation rules.
    internal static class UpdateFiles
    {
        internal const string Payload="package.bin",Helper="VoxPadUpdate.exe",Previous="previous.bin";
        internal const int Limit=268435456;
        internal static string Stage(string application,string id)
        {
            Guid guid;
            if(!Guid.TryParseExact(id,"N",out guid)) throw new InvalidDataException();
            return Path.Combine(Path.GetDirectoryName(application),".VoxPad-"+guid.ToString("N"));
        }
        internal static string Signal(string id) { return @"Local\VoxPadUpdate-"+id; }
        internal static string Started(string id) { return Signal(id)+"-started"; }

        internal static string Hash(string path)
        {
            using(var input=File.OpenRead(path))
            using(var sha=SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
        }

        internal static void Verify(string path,Version version,string digest)
        {
            var f=new FileInfo(path);
            if(!f.Exists || f.Length<=0 || f.Length>Limit || (f.Attributes & FileAttributes.ReparsePoint)!=0 ||
                !String.Equals(Hash(path),digest,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
            var identity=AssemblyName.GetAssemblyName(path);
            if(identity.Name!="VoxPad" || identity.Version!=version || identity.ProcessorArchitecture!=ProcessorArchitecture.Amd64)
                throw new InvalidDataException();
        }

        internal static void Clean(string dir)
        {
            // Only remove the two files created for this update. Leave any
            // recovery copy intact if the installation was interrupted.
            if(!Directory.Exists(dir) || (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) return;
            if(File.Exists(Path.Combine(dir,Previous))) return;
            foreach(string name in new[]{Helper,Payload})
            {
                string path=Path.Combine(dir,name);
                if(File.Exists(path)) File.Delete(path);
            }
            Directory.Delete(dir,false);
        }

        internal static void Replace(string application,string stage,Version version,string digest,Func<bool> launch)
        {
            string package=Path.Combine(stage,Payload),backup=Path.Combine(stage,Previous);
            var current=AssemblyName.GetAssemblyName(application);
            if(current.Name!="VoxPad" || version<=current.Version || File.Exists(backup)) throw new InvalidDataException();
            Verify(package,version,digest);
            for(int i=0;;i++)
            {
                try { File.Replace(package,application,backup); break; }
                catch(IOException)
                {
                    if(i>=15 || !File.Exists(package) || File.Exists(backup)) throw;
                    Thread.Sleep(150);
                }
            }
            try
            {
                using(var guard=File.OpenRead(application))
                {
                    Verify(application,version,digest);
                    if(!launch()) throw new IOException("VoxPad");
                }
            }
            catch
            {
                File.Replace(backup,application,null);
                throw;
            }
            try { File.Delete(backup); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
    }
}
