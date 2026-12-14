using System;
using System.Collections.Generic;
using System.IO;
using Path = System.IO.Path;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: AssemblyTitle("VoxPad")]
[assembly: AssemblyDescription("Offline voice commands for the keyboard")]
[assembly: AssemblyProduct("VoxPad")]
[assembly: AssemblyVersion("1.7.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.7.2")]

namespace VoxPad
{
    internal sealed partial class App
    {
        internal readonly Window View;
        string file;
        internal Settings Config;
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(20) };
        readonly HeldKeys keys = new HeldKeys();
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        long nextLevel;
        readonly Dictionary<Binding,Button> rows = new Dictionary<Binding,Button>();
        readonly List<Border> bars = new List<Border>();
        readonly Brush green = ColorOf("#65E5BD"), soft = ColorOf("#A7B3C5"), warn = ColorOf("#FFBC95");
        readonly Brush inactive = ColorOf("#2D394A"), highlight = ColorOf("#1C3435"), dark = ColorOf("#0B2723");
        readonly Brush selected = ColorOf("#2A3546"), pale = ColorOf("#F2F6FB");
        DateTime flashEnd;
        IntPtr handle;
        Listener listener;
        bool game, canSend, registered, alternate, deleting, loadFailed;
        Target target;
        Binding editing;
        int level;
        int shown = -1;
        int hits;
        Heard repeat;
        long repeatDue;
        bool refreshing;
        long lastSound, lastAdvice;
        HwndSource source;

        // Datenordner und Mutex bleiben zur alten Version kompatibel.
        [STAThread]
        static void Main()
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SprachTaste");
            L.Load(dir);
            bool first;
            using (var single = new Mutex(false, @"Local\SprachTaste_CC3B9914_2026", out first))
            {
                if (!first)
                {
                    MessageBox.Show(L.T("VoxPad läuft bereits. Wechsle mit Alt + Tab zum geöffneten Fenster.","VoxPad is already running. Use Alt + Tab to switch to it."), "VoxPad");
                    return;
                }
                try
                {
                    var app = new Application();
                    var ui = new App(L.Profile(dir),true);
                    app.DispatcherUnhandledException += delegate { ui.keys.ReleaseAll(); };
                    app.SessionEnding += delegate { ui.EndTraining(); ui.Stop(); };
                    try { app.Run(ui.View); }
                    finally { ui.EndTraining(); ui.Stop(); }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(L.T("VoxPad konnte nicht fortfahren.\n\n","VoxPad could not continue.\n\n")+ex.GetBaseException().Message, "VoxPad", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        static Brush ColorOf(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        internal T Ui<T>(string name) where T: class { return (T)View.FindName(name); }
        Button Btn(string name) { return Ui<Button>(name); }
        TextBlock Text(string name) { return Ui<TextBlock>(name); }
        void Show(string name, bool on) { Ui<UIElement>(name).Visibility = on ? Visibility.Visible : Visibility.Collapsed; }
        void Click(string name, Action action) { Btn(name).Click += delegate { action(); }; }
        bool Running { get { return listener != null || reconnecting; } }
        ComboBox WindowList { get { return Ui<ComboBox>("Windows"); } }
        ComboBox Devices { get { return Ui<ComboBox>("Device"); } }
        ComboBox Backend { get { return Ui<ComboBox>("EngineKind"); } }
        ComboBox KeyList { get { return Ui<ComboBox>("KeyList"); } }
        ComboBox ActionList { get { return Ui<ComboBox>("ActionList"); } }
        TextBox Input { get { return Ui<TextBox>("Input"); } }

        internal App(string path,bool autoUpdate=false)
        {
            defaultFile=file=path;
            dataDir=Path.GetDirectoryName(path);
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                View = (Window)XamlReader.Load(stream);
            View.Resources.MergedDictionaries.Add(L.Resources());
            var languages=Ui<ComboBox>("Locale");
            languages.ItemsSource=new[]{"Deutsch","English"};
            languages.SelectedIndex=L.English ? 1 : 0;
            languages.SelectionChanged+=delegate
            {
                if(!Running && !refreshing && languages.SelectedIndex>=0) ChangeLanguage(languages.SelectedIndex==1);
            };
            View.Width = Math.Min(View.Width, SystemParameters.WorkArea.Width);
            View.Height = Math.Min(View.Height, SystemParameters.WorkArea.Height);
            Ui<Grid>("Viewport").SizeChanged += delegate(object sender, SizeChangedEventArgs e) { Fit(e.NewSize); };
            try { Config = Settings.Read(file); }
            catch { Config = Settings.Default(); loadFailed = true; }
            View.SourceInitialized += delegate
            {
                handle = new WindowInteropHelper(View).Handle;
                source = HwndSource.FromHwnd(handle);
                source.AddHook(Hotkey);
                int one = 1;
                Native.DwmSetWindowAttribute(handle,20,ref one,4);
            };
            View.Loaded += delegate
            {
                if (loadFailed) MessageBox.Show(View, L.T("Die gespeicherten Befehle sind nicht lesbar. Die Standardbelegung ist für diese Sitzung aktiv. Die bestehende Datei bleibt erhalten.\n\n","Could not read your commands. Default commands are in use for this session. The original file is unchanged.\n\n")+file, "VoxPad");
            };
            View.Closing += delegate { EndTraining(); Stop(); };
            View.Activated += delegate { if (Running && game) LostTarget(); };
            View.Closed += delegate { if (source != null && !source.IsDisposed) source.RemoveHook(Hotkey); };
            View.PreviewKeyDown += OnKey;
            timer.Tick += Tick;
            Backend.ItemsSource=new[] {"Vosk","Windows"};
            Backend.SelectedIndex=Config.WindowsEngine ? 1 : 0;
            Backend.SelectionChanged+=delegate
            {
                if(Running || refreshing) return;
                Config.WindowsEngine=Backend.SelectedIndex==1;
                Persist(); ResetPreview();
            };
            Devices.SelectionChanged+=delegate
            {
                if(refreshing || Running || Devices.SelectedItem==null) return;
                Config.Device=Devices.SelectedItem.ToString();
                Persist(); ResetPreview();
            };
            RefreshDevices();
            Click("RefreshDevices",RefreshDevices);
            for (int i=0; i<36; i++)
            {
                var bar = new Border { CornerRadius=new CornerRadius(2), Background=inactive, Margin=new Thickness(1,0,1,0) };
                bars.Add(bar);
                Ui<UniformGrid>("Meter").Children.Add(bar);
            }
            KeyList.ItemsSource = Keyboard.Keys.Keys.Select(L.Key).ToList();
            KeyList.SelectionChanged+=delegate { UpdateChord(); };
            foreach(string name in new[]{"ModShift","ModCtrl","ModAlt"})
            {
                var modifier=Ui<CheckBox>(name);
                modifier.Checked+=delegate { UpdateChord(); };
                modifier.Unchecked+=delegate { UpdateChord(); };
            }
            ActionList.ItemsSource = Binding.Actions.Values.ToList();
            ActionList.SelectionChanged += delegate
            {
                Text("ActionHint").Text = ActionList.SelectedIndex==0 ? L.T("Drückt die Taste einmal kurz.","Press and release the key once.") :
                    ActionList.SelectedIndex==1 ? L.T("Wiederhole den Befehl, um diese Taste loszulassen. „Stopp“ gibt alle Tasten frei.","Repeat the command to release this key. Say “stop” to release all keys.") :
                    L.T("Die Taste wird nach der gewählten Zeit oder bei „Stopp“ losgelassen.","The key releases when the timer expires or when you say “stop”.");
            };
            var threshold = Ui<Slider>("Threshold");
            threshold.Value = Config.Threshold;
            Text("ThresholdLabel").Text = Config.Threshold + " %";
            threshold.ValueChanged += delegate
            {
                if(refreshing) return;
                Config.Threshold = (int)Math.Round(threshold.Value);
                Text("ThresholdLabel").Text = Config.Threshold + " %";
                if (!threshold.IsMouseCaptureWithin) Persist();
            };
            threshold.LostMouseCapture += delegate { Persist(); };
            Click("Test", delegate { SetMode(false); });
            Click("Game", delegate { SetMode(true); });
            Click("Prefix", delegate
            {
                if (Running) return;
                Config.Prefix = !Config.Prefix;
                Persist(); RefreshRows(); ResetPreview();
            });
            Click("Reload", RefreshTargets);
            WindowList.SelectionChanged += delegate
            {
                Show("SelectLabel", WindowList.SelectedIndex < 0);
                if(!Running && game && !refreshing) MatchSelectedWindow();
                if (!Running) ResetPreview();
            };
            Click("Start", delegate { if (Running) Stop(L.T("Manuell gestoppt","Stopped manually")); else Start(); });
            SetupTraining();
            SetupProfiles();
            SetupUpdates(autoUpdate);
            SetupBackup();
            Click("New", delegate { Edit(null); });
            Click("Cancel", CloseDialog);
            Click("Save", Save);
            Click("Remove", Remove);
            Click("Help", delegate { Dialog(true); });
            Click("GotIt", CloseDialog);
            RefreshRows();
            SetMode(false);
        }

        internal void Fit(Size size)
        {
            double scale = Math.Min(1, Math.Min(size.Width / 1034.0, size.Height / 765.0));
            if (scale > 0) Ui<Grid>("Surface").LayoutTransform = new ScaleTransform(scale,scale);
        }

        void ChangeLanguage(bool english,bool restored=false)
        {
            if(Running || (!restored && L.English==english)) return;
            string dir=dataDir;
            refreshing=true;
            try
            {
                try
                {
                    if(restored)
                    {
                        L.Load(dir);
                        Ui<ComboBox>("Locale").SelectedIndex=L.English ? 1 : 0;
                        Automatic.IsChecked=File.ReadAllText(UpdateSetting).Trim()!="off";
                        if(Automatic.IsChecked!=true && updateTask!=null) updateTask.Cancel();
                    }
                    else L.Set(dir,english);
                }
                catch(Exception ex)
                {
                    Ui<ComboBox>("Locale").SelectedIndex=L.English ? 1 : 0;
                    MessageBox.Show(View,ex.Message,"VoxPad");
                    return;
                }
                View.Resources.MergedDictionaries[0]=L.Resources();
                string selectedDevice=restored ? "" : Config.Device;
                defaultFile=file=L.Profile(dir);
                loadFailed=false;
                try { Config=Settings.Read(file); }
                catch { Config=Settings.Default();loadFailed=true; }
                if(String.IsNullOrEmpty(Config.Device)) Config.Device=selectedDevice;
                Backend.SelectedIndex=Config.WindowsEngine ? 1 : 0;
                KeyList.ItemsSource=Keyboard.Keys.Keys.Select(L.Key).ToList();
                ActionList.ItemsSource=Binding.Actions.Values.ToList();
                Ui<Slider>("Threshold").Value=Config.Threshold;
                Text("ThresholdLabel").Text=Config.Threshold+" %";
                Text("Held").Text="–";
                WindowList.SelectedIndex=-1;
                ReloadProfiles();
                RefreshUpdateButton();
                RefreshRows();
                SetMode(false);
                SetControls(false);
                RefreshDevices();
                if(loadFailed) MessageBox.Show(View,L.T("Die Belegung ist nicht lesbar. Die Datei bleibt erhalten.",
                    "Could not read the command list. The original file is unchanged."),"VoxPad");
            }
            finally { refreshing=false; }
        }

        void RefreshDevices()
        {
            if(Running) return;
            refreshing=true;
            var mics=Microphone.List();
            Devices.ItemsSource=mics;
            var pick=mics.FirstOrDefault(m=>m.Name==Config.Device);
            if(Config.Device.Length==0)
                pick=mics.FirstOrDefault(m=>m.Name.IndexOf("NVIDIA Broadcast",StringComparison.OrdinalIgnoreCase)>=0) ?? mics.FirstOrDefault();
            Devices.SelectedItem=pick;
            if(pick!=null) Config.Device=pick.Name;
            refreshing=false;
            Text("Signal").Text=pick==null ? L.T("Wähle ein verfügbares Mikrofon.","Select an available microphone.") : L.T("Mikrofon bereit","Microphone ready");
            Text("Signal").Foreground=pick==null ? warn : soft;
        }

        void Persist()
        {
            if (loadFailed) return;
            try { Config.Save(file); }
            catch (Exception ex)
            {
                loadFailed = true;
                Stop();
                MessageBox.Show(View, L.T("Die Änderungen gelten nur für diese Sitzung. Speichern war nicht möglich.\n\n","Could not save your changes. They will only apply to this session.\n\n") + ex.Message, "VoxPad");
            }
        }

        void SetMode(bool useGame)
        {
            if (Running) return;
            game = useGame;
            Btn("Game").Background = game ? selected : Brushes.Transparent;
            Btn("Game").Foreground = game ? pale : soft;
            Btn("Test").Background = !game ? selected : Brushes.Transparent;
            Btn("Test").Foreground = !game ? pale : soft;
            Show("TestHint", !game); Show("TargetBox",game);
            if (game) RefreshTargets();
            ResetPreview();
        }

        void RefreshTargets()
        {
            if (Running) return;
            Target old = WindowList.SelectedItem as Target;
            var windows = Target.List();
            WindowList.ItemsSource = windows;
            if (old != null)
                WindowList.SelectedItem = windows.FirstOrDefault(t => t.Handle == old.Handle && t.ProcessId == old.ProcessId);
            Show("SelectLabel", WindowList.SelectedIndex < 0);
            ResetPreview();
            if (windows.Count == 0) Status(L.T("Öffne dein Spiel und aktualisiere die Fensterliste.","Open your game and refresh the window list."),warn);
        }

        void ResetPreview()
        {
            if(Config.Commands.Count==0)
            {
                Text("LastWord").Text="–"; Text("LastWord").ToolTip=null; Text("LastKey").Text="–";
                Text("Confidence").Text=""; Text("ResultLabel").Text=L.T("LEERES PROFIL","EMPTY PROFILE");
                Status(L.T("Lege mit „Neuer Befehl“ die erste Taste fest.","Choose “New command” to assign your first key."),soft);
                return;
            }
            var example = Config.Commands.FirstOrDefault(b => b.Word == L.T("vier","four")) ?? Config.Commands[0];
            Preview(example, null);
            Status(game ? (WindowList.SelectedIndex < 0 ? L.T("Wähle zuerst ein Spielfenster.","Select a game window first.") : L.T("Die Taste geht nur ans aktive Spielfenster.","Only the active game window receives keys."))
                        : L.T("Starte das Mikrofon und sag „","Start the microphone and say “") + example.Phrase(Config.Prefix) + L.T("“.","”."), soft);
        }

        void Preview(Binding b, float? confidence)
        {
            Text("LastWord").Text = L.Quote(b.Phrase(Config.Prefix));
            Text("LastWord").ToolTip = b.Phrase(Config.Prefix);
            Text("LastWord").FontSize = b.Phrase(Config.Prefix).Length > 11 || b.Key.Contains("+") ? 18 : 24;
            Text("LastKey").Text = L.Key(b.Key);
            Text("ResultLabel").Text = confidence.HasValue ? L.T("ZULETZT ERKANNT","LAST MATCH") : L.T("VORSCHAU","PREVIEW");
            Text("Confidence").Text = confidence.HasValue ? Math.Round(confidence.Value*100)+" %" : "";
            Text("Confidence").Foreground = confidence.HasValue && Math.Round(confidence.Value*100)<Config.Threshold ? warn : soft;
        }

        void Status(string message, Brush tone) { Text("Result").Text = message; Text("Result").Foreground = tone; }

        void RefreshRows()
        {
            var list = Ui<StackPanel>("Rows");
            list.Children.Clear(); rows.Clear();
            Text("Count").Text = Config.Commands.Count.ToString();
            Show("EmptyList",Config.Commands.Count==0);
            Btn("Start").IsEnabled=Config.Commands.Count>0;
            Btn("Train").IsEnabled=!Running && Config.Commands.Count>0;
            Ui<Border>("Track").Background = Config.Prefix ? green : ColorOf("#455165");
            Ui<Ellipse>("Knob").HorizontalAlignment = Config.Prefix ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            Ui<Ellipse>("Knob").Fill = Config.Prefix ? dark : Brushes.White;
            var keyWidth=new GridLength(Math.Min(208,Math.Max(112,Config.Commands.Select(b=>L.Key(b.Key).Length*7+40).DefaultIfEmpty(0).Max())));
            Ui<ColumnDefinition>("KeyColumn").Width=keyWidth;
            foreach (var b in Config.Commands)
            {
                string aliases=Config.Prefix ? "" : String.Join(" / ",Settings.Alternatives(b.Word).Where(a=>!Config.Commands.Any(x=>String.Equals(x.Word,a,StringComparison.OrdinalIgnoreCase))));
                var row = new Button { Height=44, Padding=new Thickness(0), Background=Brushes.Transparent,
                    HorizontalContentAlignment=HorizontalAlignment.Stretch, VerticalContentAlignment=VerticalAlignment.Stretch,
                    FontWeight=FontWeights.Normal, ToolTip=L.T("Bearbeiten · ","Edit · ")+b.Phrase(Config.Prefix)+"   →   "+L.Key(b.Key)
                        +(aliases=="" ? "" : L.T("\nAuch möglich · ","\nAlso works · ")+aliases) };
                var grid = new Grid { Margin=new Thickness(13,0,9,0) };
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width=keyWidth });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(120) });
                var word = new TextBlock { Text=b.Phrase(Config.Prefix), FontSize=16, TextTrimming=TextTrimming.CharacterEllipsis,
                    VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(0,0,44,0) };
                grid.Children.Add(word);
                var arrow = Glyph("\uE72A", 14, 19, ColorOf("#6F829B"));
                grid.Children.Add(arrow);
                var cap = new Border { Style=(Style)View.FindResource("Cap"), MaxWidth=keyWidth.Value-10,
                    Child=new Viewbox { StretchDirection=StretchDirection.DownOnly, HorizontalAlignment=HorizontalAlignment.Center, Child=new TextBlock {
                    Text=L.Key(b.Key), FontWeight=FontWeights.SemiBold, FontSize=14, HorizontalAlignment=HorizontalAlignment.Center,
                    Foreground=pale, VerticalAlignment=VerticalAlignment.Center } } };
                Grid.SetColumn(cap,1); grid.Children.Add(cap);
                var action = new TextBlock { Text=b.ActionName, Foreground=b.Duration==0 ? soft : green, VerticalAlignment=VerticalAlignment.Center, FontSize=14 };
                Grid.SetColumn(action,2); grid.Children.Add(action);
                var edit = Glyph("\uE70F",15,5,soft);
                Grid.SetColumn(edit,2); grid.Children.Add(edit);
                row.Content = new Border { BorderBrush=ColorOf("#252E3D"), BorderThickness=new Thickness(0,0,0,1), Child=grid };
                row.Click += delegate { Edit(b); };
                rows.Add(b,row);
                list.Children.Add(row);
            }
            Btn("New").IsEnabled = !Running && Config.Commands.Count < Settings.MaxCount;
        }
        static TextBlock Glyph(string glyph, int size, int right, Brush tone)
        {
            return new TextBlock { FontFamily=new FontFamily("Segoe MDL2 Assets"), Text=glyph, FontSize=size, Foreground=tone,
                Margin=new Thickness(0,0,right,0), VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=HorizontalAlignment.Right };
        }

        void Dialog(bool help)
        {
            Ui<Grid>("Page").IsEnabled = false;
            Show("Overlay",true); Show("HelpPanel",help); Show("EditPanel",!help); Show("TrainPanel",false);
            if (help) Btn("GotIt").Focus();
        }
        void CloseDialog()
        {
            if(backupBusy) return;
            pendingBackup=null; Show("BackupPanel",false);
            EndTraining(); pendingPatterns=null; captureFactory=null; storedPatterns=null;
            Show("ProfilePanel",false); Show("UpdatePanel",false);
            Show("TrainPanel",false); Show("Overlay",false);
            Ui<Grid>("Page").IsEnabled = true; editing = null; Btn("Start").Focus();
        }
        void Edit(Binding b)
        {
            if (Running) return;
            editing = b; deleting = false;
            Text("EditTitle").Text = b == null ? L.T("Neuer Befehl","New command") : L.T("Befehl bearbeiten","Edit command");
            Text("EditHint").Text = Config.Prefix ? L.T("„Taste“ wird beim Sprechen vorangestellt.","Start each spoken command with “key”.") : L.T("Schreib Zahlen als Wort, z. B. „vier“.","Spell out numbers, such as “four”.");
            Text("Error").Text = "";
            Btn("Remove").Content = L.T("Löschen","Delete");
            Show("Remove", b != null && (Config.IsGameProfile || Config.Commands.Count > 1));
            Input.Text = b == null ? "" : b.Word;
            string key=b==null ? "1" : b.Key;
            KeyList.SelectedItem=L.Key(Keyboard.MainKey(key));
            Ui<CheckBox>("ModCtrl").IsChecked=key.Contains("Ctrl+");
            Ui<CheckBox>("ModShift").IsChecked=key.Contains("Shift+");
            Ui<CheckBox>("ModAlt").IsChecked=key.Contains("Alt+");
            UpdateChord();
            ActionList.SelectedItem = Binding.Actions[b == null ? 0 : b.Duration];
            Dialog(false);
            Input.Focus(); Input.SelectAll();
        }
        string SelectedChord()
        {
            return Keyboard.Chord(L.KeyId(KeyList.SelectedItem as string ?? ""),
                Ui<CheckBox>("ModCtrl").IsChecked==true,Ui<CheckBox>("ModShift").IsChecked==true,Ui<CheckBox>("ModAlt").IsChecked==true);
        }
        void UpdateChord()
        {
            Text("ChordPreview").Text=KeyList.SelectedIndex<0 ? "" : L.Key(SelectedChord());
        }
        void Save()
        {
            var duration = Binding.Actions.First(x=>x.Value==(string)ActionList.SelectedItem).Key;
            var cmd = new Binding(Binding.Clean(Input.Text), SelectedChord(), duration);
            string error = Config.Check(cmd, editing);
            if (error != null) { Text("Error").Text = error; return; }
            if (editing == null) Config.Commands.Add(cmd);
            else Config.Commands[Config.Commands.IndexOf(editing)] = cmd;
            Persist(); CloseDialog(); RefreshRows(); ResetPreview();
            rows[cmd].BringIntoView();
        }
        void Remove()
        {
            if (editing == null || (!Config.IsGameProfile && Config.Commands.Count <= 1)) return;
            if (!deleting) { deleting = true; Btn("Remove").Content = L.T("Ja, löschen","Yes, delete"); Text("Error").Text = L.T("Diesen Sprachbefehl wirklich löschen?","Delete this voice command?"); return; }
            Config.Commands.Remove(editing);
            Persist(); CloseDialog(); RefreshRows(); ResetPreview();
        }
        void OnKey(object obj, KeyEventArgs e)
        {
            if(e.Key==Key.F8 && trainingInput!=null) { e.Handled=true; CloseDialog(); return; }
            if (e.Key==Key.F8 && Running) { e.Handled = true; Stop("F8"); return; }
            if (!Ui<Grid>("Overlay").IsVisible || KeyList.IsDropDownOpen || ActionList.IsDropDownOpen || Ui<ComboBox>("ProfileWindow").IsDropDownOpen) return;
            if(e.Key==Key.Escape && Ui<Border>("UpdatePanel").IsVisible) { e.Handled=true; CloseUpdates(); return; }
            if (e.Key==Key.Escape) { e.Handled = true; CloseDialog(); }
            else if (e.Key==Key.Enter && Input.IsKeyboardFocusWithin) { e.Handled = true; Save(); }
        }
        IntPtr Hotkey(IntPtr hwnd, int msg, IntPtr id, IntPtr more, ref bool handled)
        {
            if (msg==0x312 && id.ToInt32()==Keyboard.HotkeyId && Running)
            {
                handled = true;
                Stop(alternate ? L.T("Strg + F8","Ctrl + F8") : "F8");
            }
            return IntPtr.Zero;
        }

        void SetControls(bool on)
        {
            foreach (var name in new[] {"Game","Test","Prefix","Reload","Windows","Help","Device","EngineKind","RefreshDevices","Locale","Train","ProfileList","ProfileNew","Updates","BackupMenu"})
                Ui<UIElement>(name).IsEnabled = !on;
            Btn("ProfileEdit").IsEnabled=!on && Config.IsGameProfile;
            Btn("Train").IsEnabled=!on && Config.Commands.Count>0;
            Btn("New").IsEnabled = !on && Config.Commands.Count < Settings.MaxCount;
            foreach (var row in rows.Values)
            {
                row.Focusable = !on; row.IsHitTestVisible = !on;
                row.Background = Brushes.Transparent;
            }
            Btn("Start").Background = on ? ColorOf("#FFD0C3") : green;
            Text("StartIcon").Text = on ? "\uE71A" : "\uE720";
            Text("StartText").Text = on ? L.T("Mikrofon stoppen","Stop microphone") : L.T("Mikrofon starten","Start microphone");
            Text("StopHint").Text = on && !registered ? L.T("F8 belegt · Stopp mit „Mikrofon aus“","F8 in use · Say “microphone off”") : L.T("Stopp mit ","Stop with ") + (on && alternate ? L.T("Strg + F8","Ctrl + F8") : "F8") + L.T(" oder „Mikrofon aus“"," or “microphone off”");
            Text("StopHint").Foreground = on && !registered ? warn : soft;
            State();
        }

        void State()
        {
            bool idle = Running && game && (target == null || !target.IsActive);
            var brush = !Running ? soft : idle || reconnecting ? warn : green;
            var state = !Running ? L.T("Mikrofon aus","Microphone off") : reconnecting ? L.T("Verbinde erneut …","Reconnecting …") :
                idle ? L.T("Warte auf Spielfenster","Waiting for game") : game ? L.T("Spielmodus aktiv","Game mode active") : L.T("Testmodus aktiv","Test mode active");
            if (Text("State").Text == state) return;
            Text("State").Text = state;
            Text("State").Foreground = brush;
            Ui<Ellipse>("StateLed").Fill = brush;
        }

        void Start()
        {
            if (Running) return;
            if(Config.Commands.Count==0) { ResetPreview();return; }
            if (!keys.ReleaseAll()) { Status(L.T("Tastenfreigabe fehlgeschlagen. Prüfe die Tastatur.","Key release failed. Check your keyboard."),warn); return; }
            var microphone=Devices.SelectedItem as Microphone;
            if(microphone==null) { RefreshDevices(); Status(L.T("Wähle oben den gewünschten Eingang.","Select an input at the top."),warn); return; }
            var chosen = game ? WindowList.SelectedItem as Target : null;
            if (game && (chosen == null || !chosen.Exists || !Config.Matches(chosen)))
            {
                RefreshTargets(); Status(L.T("Bitte wähle ein geöffnetes Spielfenster.","Choose an open game window."),warn); return;
            }
            try
            {
                var patterns=ReadPatterns();
                var current = new Listener(Config,!Config.WindowsEngine,patterns);
                if(!String.IsNullOrEmpty(current.Missing))
                {
                    string words=current.Missing;
                    current.Dispose();
                    MessageBox.Show(View,L.T("Diese Befehle fehlen im Vosk-Modell. Nutze das Stimmtraining ohne Vorsatz, wähle andere Wörter oder wechsle zur Windows-Erkennung.\n\n","Vosk does not know these commands. Try voice training with the prefix off, change the commands or select Windows speech recognition.\n\n")+words,"VoxPad");
                    return;
                }
                registered = Native.RegisterHotKey(handle, Keyboard.HotkeyId, 0x4000, 0x77);
                alternate = !registered;
                if (alternate) registered = Native.RegisterHotKey(handle, Keyboard.HotkeyId, 0x4002, 0x77);
                BeginListening(current,delegate {current.Start(microphone);},chosen,next=>
                {
                    var devices=Microphone.List();
                    var restored=SameInput(devices,microphone.Name);
                    next.Start(restored);
                    Devices.ItemsSource=devices;
                    Devices.SelectedItem=restored;
                },patterns);
            }
            catch (Exception ex)
            {
                Stop();
                Status(L.T("Start fehlgeschlagen. Prüfe Eingang und Erkennung.","Could not start. Check the input and engine."),warn);
                MessageBox.Show(View, L.T("Die Erkennung konnte nicht starten. Prüfe das ausgewählte Mikrofon oder wechsle die Erkennung.\n\n","Could not start speech recognition. Check your microphone or try another engine.\n\n")+ex.GetBaseException().Message, "VoxPad", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        const int MaxRetries=3;
        bool reconnecting;
        int retries;
        long retryAt,openedAt;
        Action<Listener> reopen;
        WordPatterns sessionPatterns;

        internal static Microphone SameInput(IEnumerable<Microphone> devices,string name)
        {
            // A virtual device can return with a different numeric ID. Never
            // fall back to a different source or guess between duplicate names.
            var matches=devices.Where(m=>m.Name==name).Take(2).ToArray();
            if(matches.Length!=1) throw new InputLostException(L.T("Eingang nicht eindeutig verfügbar.","Input unavailable or ambiguous."));
            return matches[0];
        }

        void InputEnded(Exception error)
        {
            if(!(error is InputLostException) || reopen==null)
            {
                Stop(error is InputLostException ? L.T("Audioverbindung unterbrochen","Input disconnected") :
                    L.T("Spracherkennung beendet","Speech engine stopped"));
                if(error!=null && !keys.Any) Status(error.GetBaseException().Message,warn);
                return;
            }
            // Invalidate queued recognition callbacks before disposing the input.
            // F8, the stop button and the target guard stay active throughout.
            reconnecting=true;
            var old=listener;
            listener=null; repeat=null; canSend=false; flashEnd=DateTime.MinValue;
            bool released=keys.ReleaseAll();
            try { old.Dispose(); }
            catch(Exception) { Stop(L.T("Audiofehler","Audio error"));return; }
            if(!released) { Stop(L.T("Fehler bei der Tastenfreigabe","Key release error"));return; }
            RefreshHeld(); level=0; Meter(0);
            ScheduleRetry();
        }

        void ScheduleRetry()
        {
            if(retries>=MaxRetries)
            {
                Stop(L.T("Audioverbindung unterbrochen","Input disconnected"));
                Status(L.T("Drei Versuche erfolglos. Prüfe den Eingang und starte das Mikrofon neu.",
                    "Three attempts failed. Check the input and restart the microphone."),warn);
                return;
            }
            retryAt=clock.ElapsedMilliseconds+1000*(retries+1);
            State();
            Text("Signal").Text=L.T("Audio unterbrochen · Versuch ","Input disconnected · attempt ")+(retries+1)+" / "+MaxRetries;
            Text("Signal").Foreground=warn;
            Status(L.T("Tasten frei. Verbinde denselben Eingang erneut …","Keys released. Reconnecting to the same input …"),warn);
        }

        internal void RetryInput()
        {
            if(!reconnecting || reopen==null) return;
            if(game && (!target.Exists || !Config.Matches(target))) { Stop(L.T("Spielfenster geschlossen","Game window closed"));return; }
            retries++;
            Listener next=null;
            try
            {
                next=new Listener(Config,!Config.WindowsEngine,sessionPatterns);
                BeginListening(next,()=>reopen(next),target);
            }
            catch(Exception)
            {
                listener=null;
                try { if(next!=null) next.Dispose(); }
                catch(Exception) { Stop(L.T("Audiofehler","Audio error"));return; }
                ScheduleRetry();
            }
        }

        internal void BeginListening(Listener current, Action startAudio, Target chosen=null, Action<Listener> retry=null, WordPatterns patterns=null)
        {
            if(chosen!=null && !Config.Matches(chosen)) throw new InvalidOperationException(L.T("Dieses Fenster gehört nicht zum Profil.","This window does not match the game profile."));
            bool resumed=reconnecting;
            if(!resumed)
            {
                hits=0; retries=0;
                reopen=retry;
                sessionPatterns=patterns;
            }
            target=chosen;
            game=chosen!=null;
            listener = current;
            canSend = false;
            repeat=null;
            lastSound=clock.ElapsedMilliseconds;
            lastAdvice=0;
            current.Level += v => Post(current, delegate { level = Math.Max(level, v); if(v>6) lastSound=clock.ElapsedMilliseconds; });
            current.Began += delegate { Post(current, delegate { canSend = game && target != null && target.IsActive; }); };
            current.Rejected += candidate => Post(current, delegate
            {
                canSend = false;
                lastAdvice=clock.ElapsedMilliseconds+3500;
                bool isolated=!String.IsNullOrEmpty(candidate) && candidate.Length<=15 && !candidate.Contains(" ") && candidate!="[unk]";
                Text("Signal").Text=Config.Prefix ? L.T("Sag zuerst „Taste“, dann den Befehl.","Say “key” before the command.") :
                    (isolated && !game ? L.T("„","“")+candidate+L.T("“ gehört · kein Befehl","” heard · no matching command") : L.T("Ton gehört · kein passender Befehl","Speech detected · no matching command"));
                Text("Signal").Foreground=warn;
            });
            current.Recognized += h => Post(current, delegate { ProcessWord(h); },
                h.Stop ? DispatcherPriority.Send : DispatcherPriority.Background);
            current.Ended += error => Post(current, delegate { InputEnded(error); },
                error is InputLostException ? DispatcherPriority.Send : DispatcherPriority.Background);
            startAudio();
            reconnecting=false;
            if(resumed)
            {
                openedAt=clock.ElapsedMilliseconds;
                Status(L.T("Audioeingang wieder verbunden. Sag einen neuen Befehl.","Input reconnected. Say a new command."),green);
                Text("Signal").Text=L.T("Warte auf Sprache …","Listening …");
                Text("Signal").Foreground=soft;
                State();
                return;
            }
            ResetPreview();
            string example=Text("LastWord").ToolTip.ToString();
            Text("LastWord").Text=L.T("Bereit","Ready");Text("LastWord").ToolTip=null;Text("LastKey").Text="–";
            Text("ResultLabel").Text=L.T("NOCH KEIN TREFFER","NO MATCH YET");
            Text("Signal").Text=L.T("Warte auf Sprache …","Listening …");
            Text("Signal").Foreground=soft;
            Status(game ? L.T("Wechsle ins gewählte Spiel, um Tasten zu senden.","Switch to your game to send keys.") : L.T("Sag „","Say “")+example+L.T("“ und mach kurz Pause.","” and pause briefly."), green);
            SetControls(true); timer.Start();
        }

        void Post(Listener session, Action action,DispatcherPriority priority=DispatcherPriority.Background)
        {
            if (View.Dispatcher.HasShutdownStarted) return;
            View.Dispatcher.BeginInvoke(priority, new Action(delegate
            {
                if (listener == session) action();
            }));
        }
        internal void ProcessWord(Heard word)
        {
            bool ok = canSend && target != null && target.IsActive;
            canSend = false;
            ApplyWord(word,ok);
        }
        void ApplyWord(Heard word,bool ok)
        {
            repeat=null;
            var outcome = Decision.Evaluate(word, Config.Threshold, game, ok && Config.Matches(target), k => keys.Apply(word.Command,clock.ElapsedMilliseconds,target.SendDown));
            if (outcome == Outcome.Stop) { Stop(L.T("Sprachbefehl „Mikrofon aus“","Voice command “microphone off”")); return; }
            lastAdvice=0;
            if (outcome == Outcome.Release)
            {
                if (!keys.ReleaseAll()) { Stop(L.T("Fehler bei der Tastenfreigabe","Key release error")); return; }
                Preview(new Binding(Settings.ReleaseWord,"–"),word.Confidence);
                Text("LastWord").Text = L.Quote(Settings.ReleaseWord);
                Text("LastWord").ToolTip = Settings.ReleaseWord;
                Status(L.T("Alle Tasten frei · Mikrofon bleibt an","All keys released · still listening"),green);
                flashEnd = DateTime.MinValue;
                RefreshHeld();
                return;
            }
            if (outcome == Outcome.Preview)
                outcome = keys.Apply(word.Command,clock.ElapsedMilliseconds,HeldKeys.Simulate);
            Preview(word.Command,word.Confidence);
            bool hit = outcome == Outcome.Preview || outcome == Outcome.Delivered;
            if(hit || outcome==Outcome.Released)
            {
                hits++;
                if(word.Repetitions>1)
                {
                    // Space distinct spoken repeats past key-up. Each still goes
                    // through normal input checks. Never queue across a focus loss.
                    repeat=new Heard {Command=word.Command,Phrase=word.Phrase,Confidence=word.Confidence,Repetitions=word.Repetitions-1,Personal=word.Personal};
                    repeatDue=clock.ElapsedMilliseconds+155;
                }
                Text("ResultLabel").Text=L.T("TREFFER ","MATCH ")+hits;
                if(word.Personal)
                {
                    lastAdvice=clock.ElapsedMilliseconds+1900;
                    Text("Signal").Text=L.T("Mit deinem Sprachmuster erkannt","Matched your voice pattern");
                    Text("Signal").Foreground=green;
                }
            }
            if(outcome==Outcome.Weak) Text("ResultLabel").Text=L.T("UNTER SCHWELLE","BELOW THRESHOLD");
            flashEnd = hit && word.Command.Duration==0 ? DateTime.UtcNow.AddMilliseconds(550) : DateTime.MinValue;
            RefreshHeld(flashEnd == DateTime.MinValue ? null : word.Command);
            string hold = word.Command.Duration==-1 ? L.T("Gehalten bis „Stopp“ oder Wiederholung","Held until “stop” or a repeat command") : L.T("Halten für ","Hold for ") + word.Command.ActionName;
            switch (outcome)
            {
                case Outcome.Weak: Status(L.T("Erkannt mit ","Matched at ")+Math.Round(word.Confidence*100)+L.T(" % · benötigt "," % · required ")+Config.Threshold+" %",warn); break;
                case Outcome.Preview: Status(word.Command.Duration==0 ? L.T("Im Test erkannt · keine Eingabe","Test match · no keys sent") : "Test · "+hold,green); break;
                case Outcome.Inactive: Status(L.T("Spielfenster nicht aktiv · keine Eingabe","Game window inactive · no keys sent"),warn); break;
                case Outcome.Blocked: Status(L.T("Taste belegt oder andere Zusatztaste aktiv.","Key already held or conflicting modifier active."),warn); break;
                case Outcome.Delivered: Status(word.Command.Duration==0 ? L.T("Tastendruck an Windows gesendet.","Key press sent to Windows.") : hold,green); break;
                case Outcome.Released: Status(L.Key(word.Command.Key) + L.T(" losgelassen"," released"),green); break;
                default: Stop(L.T("Tasteneingabe blockiert","Key input blocked")); Status(L.T("Windows hat die Eingabe blockiert. Mikrofon aus.","Windows blocked input. Microphone off."),warn); break;
            }
        }

        void RefreshHeld(Binding flash=null)
        {
            var held = keys.Held.ToList();
            var label = held.Count==0 ? "–" : String.Join(" + ",held.Select(b=>L.Key(b.Key)));
            Text("Held").Text=label;
            Text("Held").ToolTip=label;
            foreach (var row in rows)
                row.Value.Background = row.Key==flash || held.Contains(row.Key) ? highlight : Brushes.Transparent;
        }

        void LostTarget()
        {
            canSend=false; repeat=null;
            if (!keys.Any) return;
            if (!keys.ReleaseAll()) { Stop(L.T("Fehler bei der Tastenfreigabe","Key release error")); return; }
            RefreshHeld();
            Status(L.T("Fenster gewechselt · Tasten losgelassen","Window changed · keys released"),soft);
        }

        void Meter(int amount)
        {
            if (amount == shown) return;
            shown = amount;
            for (int i=0; i<bars.Count; i++) bars[i].Background = i < amount ? green : inactive;
        }
        void Tick(object sender, EventArgs e)
        {
            if (!Running)
            {
                if (keys.ReleaseAll()) { timer.Stop(); RefreshHeld(); }
                return;
            }
            // A held shortcut can turn the registered F8 hotkey into Shift+F8,
            // Ctrl+F8, etc. Keep the stop key available during the whole hold.
            if (handle!=IntPtr.Zero && (!registered || keys.HasModifiers) && Keyboard.StopPressed) { Stop("F8"); return; }
            if (game)
            {
                if (!target.Exists) { Stop(L.T("Spielfenster geschlossen","Game window closed")); RefreshTargets(); Status(L.T("Spielfenster geschlossen. Mikrofon aus.","Game window closed. Microphone off."),soft); return; }
                if (!target.IsActive) LostTarget();
                if (!Running) return;
                State();
            }
            long now = clock.ElapsedMilliseconds;
            if(reconnecting) { if(now>=retryAt) RetryInput(); return; }
            if(retries>0 && now-openedAt>=10000) retries=0;
            bool expired;
            if (keys.Any)
            {
                if (!keys.Tick(now,out expired)) { Stop(L.T("Fehler bei der Tastenfreigabe","Key release error")); return; }
                if (expired) { RefreshHeld(); Status(L.T("Zeit abgelaufen · Taste losgelassen","Timer ended · key released"),soft); }
            }
            if(repeat!=null && now>=repeatDue)
            {
                ApplyWord(repeat,!game || (target!=null && target.IsActive));
                if(!Running) return;
            }
            if (now >= nextLevel)
            {
                if(now>lastAdvice)
                {
                    bool quiet=now-lastSound>4800;
                    Text("Signal").Text=quiet ? L.T("Kein Pegel · Eingang prüfen oder sprechen","No signal · check input or speak") :
                        (now-lastSound<420 ? L.T("Mikrofonsignal erkannt","Microphone signal detected") : L.T("Warte auf Sprache …","Listening …"));
                    Text("Signal").Foreground=quiet ? warn : (now-lastSound<420 ? green : soft);
                }
                Meter((int)Math.Round(Math.Sqrt(level / 100.0) * bars.Count));
                level = (int)(level * .62);
                nextLevel = now + 60;
            }
            if (flashEnd != DateTime.MinValue && DateTime.UtcNow >= flashEnd)
            {
                RefreshHeld();
                flashEnd = DateTime.MinValue;
            }
        }
        internal void Stop(string reason=null)
        {
            bool wasRunning=Running;
            var old = listener;
            reconnecting=false; reopen=null; sessionPatterns=null; retries=0;
            listener = null; canSend = false; repeat=null;
            bool released = keys.ReleaseAll();
            if (released) timer.Stop();
            else timer.Start();
            if (registered) Native.UnregisterHotKey(handle, Keyboard.HotkeyId);
            registered = false;
            if (wasRunning)
            {
                SetControls(false);
                RefreshHeld();
                level=0; Meter(0);
                Text("Signal").Text=DateTime.Now.ToString("HH:mm:ss")+"   ·   "+(reason??L.T("Mikrofon aus","Microphone off")); Text("Signal").Foreground=soft;
                if (released) Status(L.T("Mikrofon aus · ","Microphone off · ")+(reason??L.T("alle Tasten frei","all keys released")),soft);
                else Status(L.T("Windows blockiert das Loslassen. Drücke die betroffene Taste kurz selbst.","Windows blocked a key release. Tap the affected key manually."),warn);
                try { if(old!=null) old.Dispose(); } catch (Exception) { Status(L.T("Erkennung wurde unterbrochen.","Speech recognition was interrupted."),warn); }
            }
        }
    }
}
