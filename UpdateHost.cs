using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace VoxPad
{
    internal static class UpdateHost
    {
        static Process Start(string path,string id)
        {
            var info=new ProcessStartInfo(path) {UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)};
            info.EnvironmentVariables["VOXPAD_UPDATE_ID"]=id;
            return Process.Start(info);
        }
        [STAThread] static int Main(string[] args)
        {
            if(args.Length!=5) return 1;
            string stage=Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string id=args[1],digest=args[3],app=null;
            bool english=args[4]=="en",exited=false;
            try
            {
                Version version=Version.Parse(args[2]);
                using(var parent=Process.GetProcessById(Int32.Parse(args[0])))
                {
                    app=parent.MainModule.FileName;
                    if(!String.Equals(UpdateFiles.Stage(app,id),stage,StringComparison.OrdinalIgnoreCase)
                        || AssemblyName.GetAssemblyName(app).Name!="VoxPad"
                        || (File.GetAttributes(stage)&FileAttributes.ReparsePoint)!=0) return 1;
                    using(var ready=EventWaitHandle.OpenExisting(UpdateFiles.Signal(id))) ready.Set();
                    if(!parent.WaitForExit(30000)) return 1;
                    exited=true;
                }
                UpdateFiles.Replace(app,stage,version,digest,delegate
                {
                    using(var started=new EventWaitHandle(false,EventResetMode.ManualReset,UpdateFiles.Started(id)))
                    using(var next=Start(app,id))
                    {
                        if(next==null) return false;
                        // Wait for the new window to render. An early exit is
                        // a failed launch, even when the process returned zero.
                        for(int i=0;i<150;i++)
                        {
                            if(started.WaitOne(200)) return true;
                            if(next.HasExited) return started.WaitOne(0);
                        }
                        // Never terminate or overwrite a slow, running program.
                        return !next.HasExited;
                    }
                });
                return 0;
            }
            catch(Exception)
            {
                if(exited && File.Exists(app) && !File.Exists(Path.Combine(stage,UpdateFiles.Previous)))
                    try { using(var prior=Start(app,id)) {} } catch(Exception) {}
                MessageBox.Show(english ? "The update could not be completed. Check your installation folder. Your profiles have not been changed."
                    : "Das Update konnte nicht abgeschlossen werden. Prüfe den Programmordner. Deine Profile bleiben unverändert.",
                    "VoxPad",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return 1;
            }
        }
    }
}
