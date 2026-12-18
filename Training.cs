using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace VoxPad
{
    internal sealed partial class App
    {
        readonly DispatcherTimer trainingTimeout=new DispatcherTimer {Interval=TimeSpan.FromSeconds(60)};
        readonly List<CheckBox> choices=new List<CheckBox>();
        IDisposable trainingInput;
        Func<Action<byte[]>,Action<Exception>,IDisposable> captureFactory;
        int trainingSession, wordIndex, exampleIndex;
        bool eraseConfirmed;
        string trainingLoadError;
        WordPatterns storedPatterns,pendingPatterns;
        Binding[] selectedWords;
        string PatternFile { get { return WordPatterns.Filename(dataDir,Config.Prefix); } }

        WordPatterns ReadPatterns()
        {
            if(Config.WindowsEngine) return null;
            try { return WordPatterns.Load(PatternFile,ListeningConfig); }
            catch(Exception ex)
            {
                MessageBox.Show(View,L.T("Die Sprachmuster konnten nicht geladen werden. Vosk startet ohne Training.\n\n",
                    "Could not read your voice patterns. Vosk will start without training.\n\n")+ex.Message,"VoxPad");
                return null;
            }
        }

        void SetupTraining()
        {
            Click("Train",ChooseTraining);
            Click("TrainCancel",CloseDialog);
            Click("TrainAll",delegate { SelectTraining(true); });
            Click("TrainNone",delegate { SelectTraining(false); });
            Click("TrainErase",EraseTraining);
            Click("TrainAgain",RetryTraining);
            Click("TrainMore",delegate { SaveTraining(true); });
            Click("TrainAction",delegate
            {
                if(pendingPatterns!=null) SaveTraining(false);
                else
                {
                    var mic=Devices.SelectedItem as Microphone;
                    BeginTraining((receive,error)=>new AudioInput(mic,receive,error));
                }
            });
            trainingTimeout.Tick+=delegate { InterruptTraining(L.T("Eine Minute ohne Beispiel. Mikrofon aus.","One minute without a sample. Microphone off.")); };
            View.Deactivated+=delegate
            {
                if(trainingInput!=null) InterruptTraining(L.T("Fenster gewechselt. Mikrofon aus.","Window changed. Microphone off."));
            };
        }

        void TrainingHint(string hint,bool warning=false)
        {
            Text("TrainHint").Foreground=warning ? warn : pale;
            Text("TrainHint").Text=hint;
        }

        void ChooseTraining()
        {
            if(Running || trainingInput!=null) return;
            Ui<Grid>("Page").IsEnabled=false;
            Show("Overlay",true); Show("HelpPanel",false); Show("EditPanel",false); Show("TrainPanel",true);
            Show("TrainPicker",true); Show("TrainPrompt",false); Show("TrainAgain",false); Show("TrainAction",true);
            Show("TrainMore",false);
            pendingPatterns=null; captureFactory=null;
            storedPatterns=null;
            trainingLoadError=null;
            try { storedPatterns=WordPatterns.ReadAll(PatternFile,Config.Prefix); }
            catch(Exception ex) { trainingLoadError=ex.Message; }
            if(storedPatterns==null) storedPatterns=new WordPatterns { Prefix=Config.Prefix };
            Text("TrainDevice").Text=L.T("Mikrofon aus   ·   ","Microphone off   ·   ")+(Devices.SelectedItem ?? "–").ToString();
            var list=Ui<StackPanel>("TrainList");
            list.Children.Clear(); choices.Clear();
            var suggested=L.T("vier fünf sechs rechts","four five six right").Split(' ');
            foreach(var b in Config.Commands)
            {
                string word=WordPatterns.Id(b,Config.Prefix);
                int examples=storedPatterns.Count(word);
                string countLabel=examples+L.T(" Beispiele"," samples");
                string other=WowSpell.OtherStarfireName(Config,b);
                int shared=other==null ? 0 : storedPatterns.Count((Config.Prefix?"taste ":"")+other.ToLowerInvariant());
                if(shared>0) countLabel=(examples>0 ? examples+" + " : "")+shared+" von „"+other+"“";
                var row=new DockPanel {LastChildFill=true};
                var key=new TextBlock {Text=L.Key(b.Key),Foreground=pale,FontWeight=FontWeights.SemiBold,MinWidth=54,Margin=new Thickness(10,0,0,0),TextAlignment=TextAlignment.Right};
                DockPanel.SetDock(key,Dock.Right);row.Children.Add(key);
                if(examples>0 || shared>0)
                {
                    var tag=new TextBlock {Text=countLabel,Foreground=green,FontSize=12,Margin=new Thickness(10,0,0,0)};
                    DockPanel.SetDock(tag,Dock.Right);row.Children.Add(tag);
                }
                row.Children.Add(new TextBlock {Text=b.Phrase(Config.Prefix),Foreground=pale,TextTrimming=TextTrimming.CharacterEllipsis});
                var box=new CheckBox { Content=row, Tag=b, Height=34, Padding=new Thickness(10,0,0,0), Margin=new Thickness(10,0,12,0),
                    VerticalContentAlignment=VerticalAlignment.Center, HorizontalContentAlignment=HorizontalAlignment.Stretch,
                    ToolTip=b.Phrase(Config.Prefix)+"   →   "+L.Key(b.Key),
                    IsChecked=storedPatterns.Words.Count==0 && suggested.Contains(b.Word.ToLowerInvariant()) };
                System.Windows.Automation.AutomationProperties.SetName(box,b.Phrase(Config.Prefix)+" "+L.Key(b.Key)+" "+countLabel);
                box.Click+=delegate { TrainingSelection(); };
                choices.Add(box);list.Children.Add(box);
            }
            Ui<ScrollViewer>("TrainScroll").ScrollToTop();
            TrainingSelection();
            Btn("TrainCancel").Focus();
        }

        void SelectTraining(bool all)
        {
            foreach(var choice in choices) choice.IsChecked=all;
            TrainingSelection();
        }

        void TrainingSelection()
        {
            selectedWords=choices.Where(c=>c.IsChecked==true).Select(c=>(Binding)c.Tag).ToArray();
            int count=selectedWords.Length;
            eraseConfirmed=false;
            Btn("TrainErase").Content=L.T("Muster löschen","Delete patterns");
            Show("TrainErase",selectedWords.Any(b=>storedPatterns.Words.ContainsKey(WordPatterns.Id(b,Config.Prefix))));
            Btn("TrainAction").Content=L.T("Training starten","Start training");
            Btn("TrainAction").IsEnabled=trainingLoadError==null && count>0 && !Config.WindowsEngine && Devices.SelectedItem!=null;
            Text("TrainBadge").Text=count+L.T(" ausgewählt"," selected");
            if(trainingLoadError!=null) TrainingHint(L.T("Sprachmuster nicht lesbar. Die Datei bleibt unverändert. ","Could not read the voice patterns. Your file is unchanged. ")+trainingLoadError,true);
            else if(Config.WindowsEngine) TrainingHint(L.T("Wähle oben Vosk, um das Stimmtraining zu verwenden.","Choose Vosk in the main window to use voice training."),true);
            else if(Devices.SelectedItem==null) TrainingHint(L.T("Wähle zuerst ein Mikrofon aus.","Select a microphone first."),true);
            else TrainingHint(L.T("Jede Runde ergänzt drei Beispiele pro ausgewähltem Befehl. Deine bisherigen Sprachmuster bleiben erhalten.",
                "Each round adds three samples per selected command. VoxPad keeps all your earlier samples."));
        }

        void EraseTraining()
        {
            if(trainingLoadError!=null) return;
            if(!eraseConfirmed)
            {
                eraseConfirmed=true;
                Btn("TrainErase").Content=L.T("Ja, löschen","Confirm delete");
                int total=selectedWords.Sum(b=>storedPatterns.Count(WordPatterns.Id(b,Config.Prefix)));
                TrainingHint(L.T("Alle "+total+" Beispiele der Auswahl für alle Profile löschen? Die Belegungen bleiben erhalten.",
                    "Delete all "+total+" samples for these commands across all profiles? Key bindings stay in place."),true);
                return;
            }
            try
            {
                foreach(var b in selectedWords) storedPatterns.Words.Remove(WordPatterns.Id(b,Config.Prefix));
                if(storedPatterns.Words.Count==0) File.Delete(PatternFile);
                else storedPatterns.Save(PatternFile);
                ChooseTraining();
                TrainingHint(L.T("Ausgewählte Muster gelöscht.","Selected patterns deleted."));
            }
            catch(Exception ex) { ChooseTraining(); TrainingHint(ex.Message,true); }
        }

        // Capture is isolated from Listener, target selection and keyboard input.
        internal void BeginTraining(Func<Action<byte[]>,Action<Exception>,IDisposable> open)
        {
            if(Running || trainingInput!=null || trainingLoadError!=null || Config.WindowsEngine || selectedWords.Length==0) return;
            int session=++trainingSession;
            captureFactory=open;
            pendingPatterns=new WordPatterns { Prefix=Config.Prefix };
            wordIndex=exampleIndex=0;
            Action<Action> post=action=>{
                if(!View.Dispatcher.HasShutdownStarted) View.Dispatcher.BeginInvoke(new Action(delegate {
                    if(trainingInput!=null && trainingSession==session) action();
                }));
            };
            var detector=new SpeechSegments(delegate {},pcm=>{
                var sample=pcm==null ? null : WordSound.Extract(pcm);
                post(()=>TrainingExample(sample));
            },Config.QuietSpeech);
            try
            {
                trainingInput=open(block=>detector.Push(block,Listener.Rms(block)),ex=>post(()=>InterruptTraining(ex.Message)));
                Show("TrainPicker",false); Show("TrainErase",false); Show("TrainPrompt",true); Show("TrainAction",false); Show("TrainAgain",true); Show("TrainMore",false);
                Text("TrainDevice").Text=L.T("Mikrofon an   ·   ","Microphone on   ·   ")+(Devices.SelectedItem ?? "–").ToString();
                var bars=Ui<UniformGrid>("TrainProgress");
                bars.Children.Clear();
                for(int i=0;i<WordPatterns.Examples;i++)
                    bars.Children.Add(new Border { CornerRadius=new CornerRadius(2), Margin=new Thickness(3,0,3,0) });
                TrainingPrompt();
                Btn("TrainCancel").Focus();
            }
            catch(Exception ex) { InterruptTraining(ex.Message); }
        }

        void TrainingPrompt()
        {
            trainingTimeout.Stop(); trainingTimeout.Start();
            var b=selectedWords[wordIndex];
            Text("TrainBadge").Text=L.T("Befehl ","Command ")+(wordIndex+1)+" / "+selectedWords.Length;
            Text("TrainStep").Text=L.T("JETZT SPRECHEN   ·   ","SAY NOW   ·   ")+(exampleIndex+1)+" / "+WordPatterns.Examples;
            Text("TrainWord").Text=L.Quote(Binding.Spoken(b.Phrase(Config.Prefix)));
            int round=1+storedPatterns.Count(WordPatterns.Id(b,Config.Prefix))/WordPatterns.Examples;
            Text("TrainKey").Text=L.Key(b.Key)+"   ·   "+b.ActionName+L.T("   ·   Runde ","   ·   Round ")+round;
            int i=0;
            foreach(Border bar in Ui<UniformGrid>("TrainProgress").Children) bar.Background=i++<exampleIndex ? green : inactive;
            TrainingHint(L.T("Sprich den angezeigten Befehl einmal in normaler Lautstärke. Warte, bis die Anzeige wechselt. F8 bricht ab.",
                "Say the command once at your usual volume. Wait for the prompt to change. Press F8 to cancel."));
        }

        void RetryTraining()
        {
            if(trainingInput==null) return;
            pendingPatterns.Words.Remove(WordPatterns.Id(selectedWords[wordIndex],Config.Prefix));
            exampleIndex=0; TrainingPrompt();
        }

        void TrainingExample(float[][] sample)
        {
            string word=WordPatterns.Id(selectedWords[wordIndex],Config.Prefix);
            if(!pendingPatterns.Add(word,sample))
            {
                TrainingHint(L.T("Das klang anders oder war zu kurz. Sprich den Befehl noch einmal. Mit „Wort wiederholen“ beginnst du ihn von vorn.",
                    "That sounded different or too short. Try again, or use “Retry this command” to start this word over."),true);
                return;
            }
            if(++exampleIndex==WordPatterns.Examples) { wordIndex++; exampleIndex=0; }
            if(wordIndex<selectedWords.Length) { TrainingPrompt(); return; }
            EndTraining();
            Text("TrainBadge").Text=L.T("Mikrofon aus","Microphone off");
            Text("TrainDevice").Text=(Devices.SelectedItem ?? "–").ToString();
            Text("TrainStep").Text=L.T("TRAINING ABGESCHLOSSEN","TRAINING COMPLETE");
            Text("TrainWord").Text=selectedWords.Length==1 ? L.Quote(selectedWords[0].Phrase(Config.Prefix))
                : selectedWords.Length+L.T(" Befehle"," commands");
            int added=selectedWords.Length*WordPatterns.Examples;
            int total=added+selectedWords.Sum(b=>storedPatterns.Count(WordPatterns.Id(b,Config.Prefix)));
            Text("TrainKey").Text=L.T(added+" neue Beispiele   ·   "+total+" insgesamt nach dem Speichern",
                added+" new samples   ·   "+total+" total after saving");
            foreach(Border bar in Ui<UniformGrid>("TrainProgress").Children) bar.Background=green;
            Show("TrainAgain",false); Show("TrainAction",true); Show("TrainMore",true);
            Btn("TrainAction").Content=L.T("Speichern","Save");
            Btn("TrainAction").IsEnabled=true;
            TrainingHint(L.T("„Speichern und weiter“ sichert diese Runde und startet das Mikrofon erneut für dieselben Befehle.",
                "“Save and repeat” saves this round and turns the microphone back on for the same commands."));
            Btn("TrainAction").Focus();
        }

        void SaveTraining(bool repeatSelection)
        {
            if(trainingInput!=null || pendingPatterns==null || wordIndex!=selectedWords.Length) return;
            try
            {
                storedPatterns=pendingPatterns.AppendTo(PatternFile);
                pendingPatterns=null;
                if(repeatSelection) { BeginTraining(captureFactory); return; }
                CloseDialog();
                Status(L.T("Training gespeichert · jetzt im Testmodus ausprobieren","Training saved · try it in test mode"),green);
            }
            catch(Exception ex) { TrainingHint(ex.Message,true); }
        }

        void InterruptTraining(string reason)
        {
            EndTraining(); ChooseTraining(); TrainingHint(reason,true);
        }

        void EndTraining()
        {
            trainingTimeout.Stop(); trainingSession++;
            var input=trainingInput; trainingInput=null;
            if(input!=null) input.Dispose();
        }
    }
}
