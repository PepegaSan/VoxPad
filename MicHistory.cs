using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace VoxPad
{
    internal enum MicEvent
    {
        TestStarted,GameStarted,Manual,Voice,Hotkey,CtrlHotkey,GameClosed,AudioLost,
        Waiting,Restored,Disconnected,EngineError,AudioError,KeyError,ReleaseError,
        WindowClosed,SettingsError,StartError,VoiceIgnored
    }

    // Only fixed event codes and local timestamps. No device, process, window,
    // command, exception text or audio is written to the history.
    internal sealed class MicHistory
    {
        internal const int Limit=32;
        const string Format="yyyy-MM-dd HH:mm:ss";
        readonly string file;
        internal readonly List<KeyValuePair<DateTime,MicEvent>> Entries=new List<KeyValuePair<DateTime,MicEvent>>();
        internal bool Temporary {get; private set;}

        internal MicHistory(string dir)
        {
            file=Path.Combine(dir,"mic-history.txt");
            try
            {
                if(!File.Exists(file) || new FileInfo(file).Length>8192) return;
                foreach(string line in File.ReadLines(file).Take(Limit))
                {
                    DateTime time;
                    MicEvent code;
                    if(line.Length<21 || line[19]!=' ' ||
                        !DateTime.TryParseExact(line.Substring(0,19),Format,CultureInfo.InvariantCulture,DateTimeStyles.None,out time) ||
                        !Enum.TryParse(line.Substring(20),out code) || code.ToString()!=line.Substring(20) ||
                        !Enum.IsDefined(typeof(MicEvent),code)) continue;
                    Entries.Add(new KeyValuePair<DateTime,MicEvent>(time,code));
                }
            }
            catch(Exception) { Temporary=true; }
        }

        internal void Add(MicEvent code)
        {
            Entries.Insert(0,new KeyValuePair<DateTime,MicEvent>(DateTime.Now,code));
            if(Entries.Count>Limit) Entries.RemoveAt(Entries.Count-1);
            Save();
        }

        internal void Clear() { Entries.Clear();Save(); }

        void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                string temp=file+".tmp";
                File.WriteAllLines(temp,Entries.Select(e=>e.Key.ToString(Format,CultureInfo.InvariantCulture)+" "+e.Value));
                if(File.Exists(file)) File.Replace(temp,file,null);
                else File.Move(temp,file);
                Temporary=false;
            }
            catch(Exception) { Temporary=true; } // A disk error must not stop listening.
        }

        internal static string Describe(MicEvent code)
        {
            switch(code)
            {
                case MicEvent.TestStarted: return L.T("Mikrofon gestartet · Testmodus","Microphone started · Test mode");
                case MicEvent.GameStarted: return L.T("Mikrofon gestartet · Spielmodus","Microphone started · Game mode");
                case MicEvent.Manual: return L.T("Manuell gestoppt","Stopped manually");
                case MicEvent.Voice: return L.T("Stopp durch Sprachbefehl","Stopped by voice command");
                case MicEvent.VoiceIgnored: return L.T("Sprachabschaltung ignoriert · Spielmodus","Voice shutdown ignored · Game mode");
                case MicEvent.Hotkey: return L.T("Stopp mit F8","Stopped with F8");
                case MicEvent.CtrlHotkey: return L.T("Stopp mit Strg + F8","Stopped with Ctrl + F8");
                case MicEvent.GameClosed: return L.T("Spielfenster geschlossen","Game window closed");
                case MicEvent.AudioLost: return L.T("Audiostream unterbrochen","Audio stream interrupted");
                case MicEvent.Waiting: return L.T("Warte auf denselben Eingang","Waiting for the same input");
                case MicEvent.Restored: return L.T("Audiodaten wieder verfügbar","Audio stream restored");
                case MicEvent.Disconnected: return L.T("Audioverbindung unterbrochen","Input disconnected");
                case MicEvent.EngineError: return L.T("Spracherkennung beendet","Speech engine stopped");
                case MicEvent.AudioError: return L.T("Audiofehler","Audio error");
                case MicEvent.KeyError: return L.T("Tasteneingabe blockiert","Key input blocked");
                case MicEvent.ReleaseError: return L.T("Fehler bei der Tastenfreigabe","Key release error");
                case MicEvent.SettingsError: return L.T("Speichern fehlgeschlagen","Could not save settings");
                case MicEvent.StartError: return L.T("Mikrofonstart fehlgeschlagen","Could not start microphone");
                default: return L.T("VoxPad geschlossen","VoxPad closed");
            }
        }
    }

    internal sealed partial class App
    {
        void SetupHistory()
        {
            Click("History",delegate
            {
                OpenPanel("HistoryPanel");
                RenderHistory();
                Btn("HistoryBack").Focus();
            });
            Click("HistoryBack",CloseDialog);
            Click("HistoryClear",delegate {history.Clear();RenderHistory();});
            Click("HistoryStop",delegate {if(Running) Stop(MicEvent.Manual);});
        }

        void Record(MicEvent code)
        {
            history.Add(code);
            if(Ui<Border>("HistoryPanel").Visibility==Visibility.Visible) RenderHistory();
        }

        void RefreshHistoryState()
        {
            if(Ui<Border>("HistoryPanel").Visibility!=Visibility.Visible) return;
            Text("HistoryState").Text=Text("State").Text;
            Text("HistoryState").Foreground=Text("State").Foreground;
            Btn("HistoryStop").Content=L.T("Mikrofon stoppen","Stop microphone");
            Show("HistoryStop",Running);
        }

        void RenderHistory()
        {
            RefreshHistoryState();
            var list=Ui<StackPanel>("HistoryRows");
            list.Children.Clear();
            Btn("HistoryClear").IsEnabled=history.Entries.Count!=0;
            if(history.Entries.Count==0)
                list.Children.Add(new TextBlock {Text=L.T("Noch keine Ereignisse","No events yet"),
                    Foreground=soft,Margin=new Thickness(0,86,0,0),HorizontalAlignment=HorizontalAlignment.Center});
            foreach(var item in history.Entries)
            {
                var row=new DockPanel {Margin=new Thickness(2,7,2,7)};
                var stamp=new TextBlock { Text=item.Key.ToString(L.T("dd.MM.  HH:mm:ss","MMM dd  HH:mm:ss"),L.SpeechCulture),
                    FontSize=13,Width=125,Foreground=soft,ToolTip=item.Key.ToString("g",L.SpeechCulture) };
                row.Children.Add(stamp);
                bool started=item.Value==MicEvent.GameStarted || item.Value==MicEvent.TestStarted || item.Value==MicEvent.Restored;
                bool error=item.Value==MicEvent.AudioLost || item.Value==MicEvent.Disconnected || item.Value==MicEvent.EngineError ||
                    item.Value==MicEvent.KeyError || item.Value==MicEvent.ReleaseError || item.Value==MicEvent.AudioError || item.Value==MicEvent.StartError;
                row.Children.Add(new TextBlock { Text=MicHistory.Describe(item.Value),Foreground=started?green:error?warn:pale,
                    TextWrapping=TextWrapping.Wrap });
                list.Children.Add(row);
            }
            Text("HistoryNote").Text=history.Temporary ? L.T("Verlauf konnte nur für diese Sitzung aktualisiert werden.",
                "Could only update history for this session.") :
                L.T("Die letzten 32 Ereignisse bleiben auf diesem PC. Gespeichert werden nur Zeitpunkt und Ereignistyp.",
                    "The last 32 events stay on this PC. Only the time and type of event are saved.");
            Text("HistoryNote").Foreground=history.Temporary ? warn : soft;
            Ui<ScrollViewer>("HistoryScroll").ScrollToTop();
        }
    }
}
