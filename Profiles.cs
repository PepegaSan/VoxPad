using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace VoxPad
{
    internal sealed class GameProfile
    {
        internal string FileName,Name,Program;
        public override string ToString()
        {
            return String.IsNullOrEmpty(Program) ? L.T("Standard","Default") : Name+"  ·  "+Program+".exe";
        }
        internal static string Normalize(string input)
        {
            var name=(input ?? "").Trim();
            if(name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) name=name.Substring(0,name.Length-4).Trim();
            if(name.Length>240 || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || name=="." || name=="..") return "";
            return name;
        }
        internal static Settings From(Settings source,string name,string program,bool copy)
        {
            var s=new Settings {ProfileName=name,Program=program,Device=source.Device,Threshold=source.Threshold,
                Prefix=source.Prefix,WindowsEngine=source.WindowsEngine};
            if(copy) foreach(var b in source.Commands) s.Commands.Add(new Binding(b.Word,b.Key,b.Duration));
            return s;
        }
    }

    internal sealed partial class App
    {
        readonly string dataDir;
        string defaultFile;
        bool profileBusy,editingProfile,confirmProfileDelete;
        readonly List<GameProfile> profiles=new List<GameProfile>();
        string ProfileDirectory { get {return Path.Combine(dataDir,"Profiles",L.Code);} }
        ComboBox ProfileList { get {return Ui<ComboBox>("ProfileList");} }
        ComboBox ProfileWindow { get {return Ui<ComboBox>("ProfileWindow");} }
        TextBox GameName { get {return Ui<TextBox>("GameName");} }
        TextBox GameProgram { get {return Ui<TextBox>("GameProgram");} }

        void SetupProfiles()
        {
            ReloadProfiles();
            ProfileList.SelectionChanged+=delegate
            {
                if(profileBusy || refreshing || Running) return;
                var profile=ProfileList.SelectedItem as GameProfile;
                if(profile!=null) SwitchProfile(profile);
            };
            ProfileWindow.SelectionChanged+=delegate
            {
                var t=ProfileWindow.SelectedItem as Target;
                if(t==null || String.IsNullOrEmpty(t.Program)) return;
                GameProgram.Text=t.Program+".exe";
                if(String.IsNullOrWhiteSpace(GameName.Text)) GameName.Text=t.Program;
            };
            Click("ProfileNew",delegate { EditProfile(false); });
            Click("ProfileEdit",delegate { EditProfile(true); });
            Click("ProfileCancel",CloseDialog);
            Click("ProfileSave",SaveProfile);
            Click("ProfileDelete",DeleteProfile);
        }

        void ReloadProfiles()
        {
            profileBusy=true;
            try
            {
                profiles.Clear();
                profiles.Add(new GameProfile {FileName=defaultFile,Name=L.T("Standard","Default"),Program=""});
                if(Directory.Exists(ProfileDirectory))
                {
                    string[] paths;
                    try {paths=Directory.GetFiles(ProfileDirectory,"*.xml");}
                    catch(IOException) {paths=new string[0];}
                    catch(UnauthorizedAccessException) {paths=new string[0];}
                    foreach(var path in paths)
                    {
                        Guid id;
                        if(!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path),"N",out id)) continue;
                        try
                        {
                            var s=Settings.Read(path);
                            if(s.IsGameProfile) profiles.Add(new GameProfile {FileName=path,Name=s.ProfileName,Program=s.Program});
                        }
                        catch(Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
                    }
                }
                ProfileList.ItemsSource=profiles.Take(1).Concat(profiles.Skip(1).OrderBy(p=>p.Name)).ToArray();
                ProfileList.SelectedItem=profiles.FirstOrDefault(p=>p.FileName==file) ?? profiles[0];
                Btn("ProfileEdit").IsEnabled=!Running && Config.IsGameProfile;
            }
            finally {profileBusy=false;}
        }

        void MatchSelectedWindow()
        {
            var chosen=WindowList.SelectedItem as Target;
            if(chosen==null || profileBusy || Running) return;
            var linked=profiles.Skip(1).FirstOrDefault(p=>String.Equals(p.Program,chosen.Program,StringComparison.OrdinalIgnoreCase));
            ProfileList.SelectedItem=linked ?? profiles[0];
        }

        void SwitchProfile(GameProfile profile)
        {
            if(Running || profile==null || profile.FileName==file) return;
            bool nextDefault=profile.FileName==defaultFile;
            Settings next;
            try
            {
                next=Settings.Read(profile.FileName);
                if(nextDefault==next.IsGameProfile || (!nextDefault && next.Program!=profile.Program)) throw new InvalidDataException();
            }
            catch(Exception)
            {
                profileBusy=true;
                ProfileList.SelectedItem=profiles.FirstOrDefault(p=>p.FileName==file);
                WindowList.SelectedIndex=-1;
                profileBusy=false;
                Status(L.T("Das Profil konnte nicht geladen werden.","Could not load the profile."),warn);
                return;
            }
            file=profile.FileName;
            ActivateProfile(next);
        }

        void ActivateProfile(Settings next)
        {
            refreshing=true;
            try
            {
                if(String.IsNullOrEmpty(next.Device)) next.Device=Config.Device;
                Config=next;loadFailed=false;
                if(!Config.Matches(WindowList.SelectedItem as Target)) WindowList.SelectedIndex=-1;
                Backend.SelectedIndex=Config.WindowsEngine ? 1 : 0;
                Ui<Slider>("Threshold").Value=Config.Threshold;
                Text("ThresholdLabel").Text=Config.Threshold+" %";
                Text("Held").Text="–"; flashEnd=DateTime.MinValue;
                RefreshRows(); SetControls(false); ResetPreview(); RefreshDevices();
            }
            finally { refreshing=false; }
        }

        void OpenPanel(string name)
        {
            Ui<Grid>("Page").IsEnabled=false;
            foreach(string panel in new[]{"EditPanel","HelpPanel","TrainPanel","UpdatePanel","ProfilePanel"}) Show(panel,panel==name);
            Show("Overlay",true);
        }

        void EditProfile(bool change)
        {
            if(Running || (change && !Config.IsGameProfile)) return;
            editingProfile=change;confirmProfileDelete=false;
            Text("ProfileTitle").Text=change?L.T("Spielprofil bearbeiten","Edit game profile"):L.T("Neues Spielprofil","New game profile");
            Text("ProfileError").Text="";
            GameName.Text=change ? Config.ProfileName : "";
            GameProgram.Text=change ? Config.Program+".exe" : "";
            Ui<CheckBox>("ProfileCopy").IsChecked=Config.Commands.Count>0;
            Show("ProfileCopy",!change);
            Show("ProfileDelete",change);
            Btn("ProfileDelete").Content=L.T("Profil löschen","Delete profile");
            var windows=Target.List().Where(t=>!String.IsNullOrEmpty(t.Program)).ToList();
            ProfileWindow.ItemsSource=windows;
            var pick=game ? WindowList.SelectedItem as Target : null;
            ProfileWindow.SelectedItem=change ? windows.FirstOrDefault(t=>Config.Matches(t)) :
                windows.FirstOrDefault(t=>pick!=null && t.Handle==pick.Handle && t.ProcessId==pick.ProcessId);
            OpenPanel("ProfilePanel"); GameName.Focus();GameName.SelectAll();
        }

        void SaveProfile()
        {
            string name=Binding.Clean(GameName.Text);
            string program=GameProfile.Normalize(GameProgram.Text);
            var error=Text("ProfileError");
            if(name.Length==0 || name.Length>48) { error.Text=L.T("Gib einen Profilnamen ein.","Enter a profile name.");return; }
            if(program.Length==0) { error.Text=L.T("Wähle ein Fenster oder gib den EXE-Namen ohne Pfad an.","Choose a window or enter the EXE filename without its path.");return; }
            foreach(var p in profiles)
            {
                if(editingProfile && p.FileName==file) continue;
                if(String.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase)) { error.Text=L.T("Dieser Profilname ist vergeben.","This profile name is in use.");return; }
                if(String.Equals(p.Program,program,StringComparison.OrdinalIgnoreCase)) { error.Text=L.T("Diesem Spiel ist bereits ein Profil zugeordnet.","This game already has a profile.");return; }
            }
            string destination=editingProfile ? file : Path.Combine(ProfileDirectory,Guid.NewGuid().ToString("N")+".xml");
            var s=GameProfile.From(Config,name,program,editingProfile || Ui<CheckBox>("ProfileCopy").IsChecked==true);
            try { s.Save(destination); }
            catch(Exception ex) { error.Text=ex.Message;return; }
            var window=ProfileWindow.SelectedItem as Target;
            file=destination;
            CloseDialog(); ActivateProfile(s); ReloadProfiles();
            if(game && window!=null && s.Matches(window))
                WindowList.SelectedItem=WindowList.Items.Cast<Target>().FirstOrDefault(t=>t.ProcessId==window.ProcessId && t.Handle==window.Handle);
        }

        void DeleteProfile()
        {
            if(!editingProfile || !Config.IsGameProfile || file==defaultFile || Running) return;
            if(!confirmProfileDelete)
            {
                confirmProfileDelete=true;
                Btn("ProfileDelete").Content=L.T("Ja, löschen","Confirm delete");
                Text("ProfileError").Text=L.T("Profil und Belegungen löschen? Das gemeinsame Stimmtraining bleibt erhalten.",
                    "Delete this profile and its bindings? Shared voice training will be kept.");
                return;
            }
            try
            {
                var fallback=Settings.Read(defaultFile);
                File.Delete(file);
                file=defaultFile;
                CloseDialog(); ActivateProfile(fallback); ReloadProfiles();
            }
            catch(Exception ex) {Text("ProfileError").Text=ex.Message;}
        }
    }
}
