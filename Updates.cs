using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace VoxPad
{
    internal sealed class ReleaseInfo
    {
        internal const string Releases="https://github.com/PepegaSan/VoxPad/releases";
        const string Api="https://api.github.com/repos/PepegaSan/VoxPad/releases/latest";
        internal Version Version;
        internal string Digest,BaseUrl;
        internal int Size;
        public sealed class Asset
        {
            public string name {get;set;}
            public string state {get;set;}
            public string browser_download_url {get;set;}
            public string digest {get;set;}
            public long size {get;set;}
        }
        public sealed class Release
        {
            public string tag_name {get;set;}
            public bool? draft {get;set;}
            public bool? prerelease {get;set;}
            public Asset[] assets {get;set;}
        }
        internal static ReleaseInfo Parse(string json,Version current)
        {
            var r=new JavaScriptSerializer {MaxJsonLength=1048576,RecursionLimit=30}.Deserialize<Release>(json);
            if(r==null || r.draft!=false || r.prerelease!=false || !Regex.IsMatch(r.tag_name??"",@"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z"))
                throw new InvalidDataException();
            var v=System.Version.Parse(r.tag_name.Substring(1)+".0");
            if(v.ToString(3)!=r.tag_name.Substring(1)) throw new InvalidDataException();
            if(v<=current) return null;
            string url=Releases+"/download/"+r.tag_name+"/";
            if(r.assets==null) throw new InvalidDataException();
            var exe=r.assets.SingleOrDefault(x=>x.name=="VoxPad.exe");
            var checksum=r.assets.SingleOrDefault(x=>x.name=="VoxPad.exe.sha256");
            if(exe==null || checksum==null || exe.state!="uploaded" || checksum.state!="uploaded"
               || exe.browser_download_url!=url+exe.name || checksum.browser_download_url!=url+checksum.name
               || !Regex.IsMatch(exe.digest??"",@"\Asha256:[0-9a-fA-F]{64}\z")
               || exe.size<1 || exe.size>UpdateFiles.Limit || checksum.size<=0 || checksum.size>1024)
                throw new InvalidDataException();
            return new ReleaseInfo { Version=v,Size=(int)exe.size,BaseUrl=url,Digest=exe.digest.Substring(7).ToLowerInvariant() };
        }

        internal static bool Trusted(Uri uri)
        {
            if(uri==null || !uri.IsAbsoluteUri || uri.Scheme!="https" || !uri.IsDefaultPort || uri.UserInfo.Length!=0) return false;
            return uri.Host=="api.github.com" || uri.Host=="github.com" ||
                uri.Host=="release-assets.githubusercontent.com" || uri.Host=="objects.githubusercontent.com";
        }

        // All URLs originate here. Never use a release description or a
        // caller-provided mirror as a download or process launch target.
        static void Fetch(string url,Stream output,int limit,CancellationToken cancel,Action<int> progress=null)
        {
            var uri=new Uri(url);
            for(int hop=0;hop<5;hop++)
            {
                if(!Trusted(uri)) throw new InvalidDataException();
                var request=(HttpWebRequest)WebRequest.Create(uri);
                request.UserAgent="VoxPad";
                request.Accept=url==Api?"application/vnd.github+json":"application/octet-stream";
                request.AllowAutoRedirect=false;
                request.Timeout=request.ReadWriteTimeout=15000;
                request.UseDefaultCredentials=false;
                cancel.ThrowIfCancellationRequested();
                using(cancel.Register(request.Abort))
                using(var response=(HttpWebResponse)request.GetResponse())
                {
                    if((int)response.StatusCode>=300 && (int)response.StatusCode<400)
                    {
                        uri=new Uri(uri,response.Headers["Location"]);continue;
                    }
                    if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>limit) throw new InvalidDataException();
                    using(var input=response.GetResponseStream())
                    {
                        var buffer=new byte[65536];int n,received=0;
                        while((n=input.Read(buffer,0,buffer.Length))>0)
                        {
                            cancel.ThrowIfCancellationRequested();
                            received+=n;
                            if(received>limit) throw new InvalidDataException();
                            output.Write(buffer,0,n);
                            if(progress!=null) progress((int)(100L*received/limit));
                        }
                    }
                    return;
                }
            }
            throw new InvalidDataException();
        }
        static string ReadText(string url,int limit,CancellationToken cancel)
        {
            using(var output=new MemoryStream())
            {
                Fetch(url,output,limit,cancel);
                return Encoding.UTF8.GetString(output.ToArray());
            }
        }
        internal static ReleaseInfo Latest(Version current,CancellationToken cancel)
        {
            return Parse(ReadText(Api,1048576,cancel),current);
        }
        internal bool ChecksumMatches(string text)
        {
            return Regex.IsMatch(text.Trim(),@"\A"+Digest+@"[ \t]+\*?VoxPad\.exe\z",RegexOptions.CultureInvariant|RegexOptions.IgnoreCase);
        }
        internal void Download(string dir,CancellationToken cancel,Action<int> progress)
        {
            if(!ChecksumMatches(ReadText(BaseUrl+"VoxPad.exe.sha256",1024,cancel))) throw new InvalidDataException();
            if(Directory.Exists(dir)) throw new IOException();
            Directory.CreateDirectory(dir);
            if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException();
            string package=Path.Combine(dir,UpdateFiles.Payload);
            using(var output=new FileStream(package,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                Fetch(BaseUrl+"VoxPad.exe",output,Size,cancel,progress);
                if(output.Length!=Size) throw new InvalidDataException();
            }
            cancel.ThrowIfCancellationRequested();
            UpdateFiles.Verify(package,Version,Digest);
            using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream("VoxPadUpdate.exe"))
            using(var dest=new FileStream(Path.Combine(dir,UpdateFiles.Helper),FileMode.CreateNew,FileAccess.Write,FileShare.None))
                source.CopyTo(dest);
        }
        internal void StartInstaller(string dir,string id)
        {
            using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,UpdateFiles.Signal(id)))
            {
                string args=Process.GetCurrentProcess().Id+" "+id+" "+Version+" "+Digest+" "+L.Code;
                var start=new ProcessStartInfo(Path.Combine(dir,UpdateFiles.Helper),args) {
                    UseShellExecute=false,WorkingDirectory=dir,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden };
                using(var helper=Process.Start(start))
                    if(helper==null || !ready.WaitOne(8000)) throw new IOException();
            }
        }
    }

    internal sealed partial class App
    {
        static readonly Version currentVersion=Assembly.GetExecutingAssembly().GetName().Version;
        string UpdateSetting {get {return Path.Combine(dataDir,"update-check.txt");}}
        ReleaseInfo available;
        CancellationTokenSource updateTask;
        bool downloading,installing,updateClosed,checkedGitHub,checkFailed;
        CheckBox Automatic {get {return Ui<CheckBox>("AutomaticUpdates");}}

        void SetupUpdates(bool startAutomatic)
        {
            bool enabled=true;
            try { enabled=!File.Exists(UpdateSetting) || File.ReadAllText(UpdateSetting).Trim()!="off"; }
            catch(Exception) {enabled=false;}
            Automatic.IsChecked=enabled;
            Automatic.Click+=delegate
            {
                try
                {
                    Directory.CreateDirectory(dataDir);
                    File.WriteAllText(UpdateSetting,Automatic.IsChecked==true?"on":"off");
                    if(Automatic.IsChecked==false && !downloading && updateTask!=null) updateTask.Cancel();
                }
                catch(Exception ex) { Automatic.IsChecked=Automatic.IsChecked!=true; MessageBox.Show(View,ex.Message,"VoxPad"); }
            };
            Click("Updates",delegate
            {
                if(Running || trainingInput!=null) return;
                OpenPanel("UpdatePanel"); RenderUpdates(); Btn("UpdateBack").Focus();
                if(!checkedGitHub && updateTask==null && Automatic.IsChecked==true && startAutomatic) CheckGitHub();
            });
            Click("ReleasePage",delegate
            {
                try { Process.Start(new ProcessStartInfo(ReleaseInfo.Releases+"/latest"){UseShellExecute=true}); }
                catch(Exception ex) { Text("UpdateInfo").Text=ex.Message; }
            });
            Click("UpdateNow",delegate {if(available==null) CheckGitHub();else InstallUpdate();});
            Click("UpdateBack",CloseUpdates);
            View.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs args)
            {
                if(installing) {args.Cancel=true;return;}
                if(downloading && updateTask!=null) {updateTask.Cancel();args.Cancel=true;return;}
                updateClosed=true;
                if(updateTask!=null) updateTask.Cancel();
            };
            if(!startAutomatic) return;
            View.ContentRendered+=delegate
            {
                if(Automatic.IsChecked==true && !checkedGitHub && updateTask==null) CheckGitHub();
            };
            string id=Environment.GetEnvironmentVariable("VOXPAD_UPDATE_ID");
            Environment.SetEnvironmentVariable("VOXPAD_UPDATE_ID",null);
            Guid token;
            if(Guid.TryParseExact(id,"N",out token))
            {
                string dir=UpdateFiles.Stage(Assembly.GetExecutingAssembly().Location,id);
                View.ContentRendered+=delegate
                {
                    try { using(var started=EventWaitHandle.OpenExisting(UpdateFiles.Started(id))) started.Set(); }
                    catch(WaitHandleCannotBeOpenedException) {}
                };
                Task.Run(delegate
                {
                    for(int i=0;i<60 && Directory.Exists(dir);i++)
                    {
                        Thread.Sleep(500);
                        try { UpdateFiles.Clean(dir); } catch(Exception) {}
                    }
                });
            }
        }

        void RefreshUpdateButton()
        {
            Text("UpdateLabel").Text=available==null ? "Updates" : L.T("Neu ","New ")+available.Version.ToString(3);
            Btn("Updates").Foreground=available==null ? soft : green;
        }

        void RenderUpdates()
        {
            RefreshUpdateButton();
            Text("VersionLabel").Text=L.T("Installiert   ","Installed   ")+currentVersion.ToString(3);
            bool busy=updateTask!=null;
            Show("DownloadProgress",downloading);
            Btn("UpdateNow").IsEnabled=!busy && !Running;
            Automatic.IsEnabled=!downloading;
            Btn("UpdateBack").IsEnabled=!installing;
            Btn("ReleasePage").IsEnabled=!downloading;
            Btn("UpdateBack").Content=downloading ? L.T("Abbrechen","Cancel") : L.T("Schließen","Close");
            Btn("UpdateNow").Content=available==null ? L.T("Jetzt prüfen","Check now") : L.T("Update installieren","Install update");
            Text("UpdateStatus").Foreground=checkFailed ? warn : green;
            if(downloading)
            {
                Text("UpdateStatus").Text=installing?L.T("Neustart wird vorbereitet","Preparing to restart"):L.T("Update wird geladen","Downloading update");
                Text("UpdateInfo").Text=L.T("Prüfe Download, Version und SHA-256-Prüfsumme.","Checking the download, version and SHA-256 checksum.");
            }
            else if(busy || checkFailed)
            {
                Text("UpdateStatus").Text=busy?L.T("Suche nach Updates …","Checking for updates …"):L.T("GitHub nicht erreichbar","Could not check GitHub");
                Text("UpdateInfo").Text=busy?L.T("VoxPad fragt die aktuelle Version ab.","Looking for the latest stable version."):L.T("Prüfe deine Verbindung oder versuche es später erneut. Die Spracherkennung funktioniert offline.","Check your connection or try again later. Speech recognition works offline.");
            }
            else if(available!=null)
            {
                Text("UpdateStatus").Text="VoxPad "+available.Version.ToString(3)+L.T(" verfügbar"," is available");
                Text("UpdateInfo").Text=Math.Ceiling(available.Size/1048576.0)+L.T(" MB   ·   Nach der Prüfung startet VoxPad mit ausgeschaltetem Mikrofon neu."," MB   ·   After verification, VoxPad will restart with the microphone off.");
            }
            else
            {
                Text("UpdateStatus").Text=checkedGitHub?L.T("VoxPad ist aktuell","VoxPad is up to date"):L.T("Updates von GitHub","GitHub updates");
                Text("UpdateInfo").Text=L.T("Nur stabile Veröffentlichungen von PepegaSan/VoxPad werden berücksichtigt.","Only stable releases from PepegaSan/VoxPad are offered.");
            }
        }

        async void CheckGitHub()
        {
            if(updateTask!=null || updateClosed) return;
            checkFailed=false;
            using(var task=updateTask=new CancellationTokenSource(TimeSpan.FromSeconds(25)))
            {
                RenderUpdates();
                try
                {
                    var found=await Task.Run(()=>ReleaseInfo.Latest(currentVersion,task.Token));
                    if(!task.IsCancellationRequested) { available=found;checkedGitHub=true; }
                    else checkFailed=true;
                }
                catch(Exception) {checkFailed=true;checkedGitHub=false;}
                finally { updateTask=null; if(!updateClosed) RenderUpdates(); }
            }
        }

        void CloseUpdates()
        {
            if(installing) return;
            if(downloading) { if(updateTask!=null) updateTask.Cancel(); return; }
            CloseDialog();
        }

        async void InstallUpdate()
        {
            if(available==null || Running || trainingInput!=null || updateTask!=null || keys.Any || updateClosed) return;
            string id=Guid.NewGuid().ToString("N");
            string dir=UpdateFiles.Stage(Assembly.GetExecutingAssembly().Location,id);
            downloading=true;
            Ui<ProgressBar>("DownloadProgress").Value=0;
            using(var task=updateTask=new CancellationTokenSource(TimeSpan.FromMinutes(10)))
            {
                RenderUpdates();
                try
                {
                    int last=-1;
                    await Task.Run(()=>available.Download(dir,task.Token,n=>{
                        if(n==last) return;last=n;
                        View.Dispatcher.BeginInvoke(new Action(delegate {if(updateTask==task) Ui<ProgressBar>("DownloadProgress").Value=n;}));
                    }));
                    task.Token.ThrowIfCancellationRequested();
                    installing=true; RenderUpdates();
                    await Task.Run(()=>available.StartInstaller(dir,id));
                    installing=downloading=false; updateTask=null;
                    View.Close();
                }
                catch(Exception ex)
                {
                    installing=downloading=false; updateTask=null;
                    try {UpdateFiles.Clean(dir);} catch(Exception) {}
                    RenderUpdates();
                    Text("UpdateStatus").Foreground=warn;
                    Text("UpdateStatus").Text=task.IsCancellationRequested?L.T("Download abgebrochen","Download cancelled"):L.T("Update nicht installiert","Update was not installed");
                    Text("UpdateInfo").Text=task.IsCancellationRequested ? L.T("Deine Version bleibt erhalten.","Your current version is unchanged.") :
                        ex is InvalidDataException ? L.T("Versions- oder Prüfsummenfehler. Deine Version bleibt erhalten.","Version or checksum mismatch. Your current version is unchanged.") :
                        ex is UnauthorizedAccessException ? L.T("Kein Schreibzugriff. Verschiebe VoxPad in einen eigenen Ordner und versuche es erneut.","Move VoxPad to a writable folder and try again.") :
                        L.T("Download oder Prüfung fehlgeschlagen. Deine Version bleibt erhalten.","Download or verification failed. Your version is unchanged.");
                }
            }
        }
    }
}
