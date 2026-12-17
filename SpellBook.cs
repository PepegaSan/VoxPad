using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace VoxPad
{
    internal sealed class BookRow
    {
        internal WowSpell Spell;
        internal Binding Command;
        internal int Uses;
        internal string Key { get {return Command==null ? "" : Command.DisplayKey;} }
        internal string Name { get {return Spell==null ? "" : Spell.Name;} }
        internal string Group { get {return Spell==null ? "" : Spell.Group;} }

        internal static List<BookRow> List(Settings cfg,BookTab tab)
        {
            var uses=cfg.Commands.GroupBy(b=>b.Key).ToDictionary(g=>g.Key,g=>g.Count());
            var assigned=cfg.Commands.Select(b=>new BookRow {Command=b,Spell=WowSpell.Match(b),Uses=uses[b.Key]}).ToList();
            if(tab==BookTab.Hotkeys)
                return assigned.OrderBy(r=>Keyboard.Modifiers(r.Command.Key).Length)
                    .ThenBy(r=>Keyboard.Modifiers(r.Command.Key)).ThenBy(r=>KeyRank(r.Command.Key))
                    .ThenBy(r=>r.Command.Word).ToList();
            // The assignment is a view of the current profile, never a second command list.
            var links=assigned.Where(r=>r.Spell!=null).OrderByDescending(r=>r.Command.Spell!=null).ToLookup(r=>r.Spell);
            return WowSpell.All.Where(s=>s.Class==tab).OrderBy(s=>s.Name)
                .Select(s=>links[s].FirstOrDefault() ?? new BookRow {Spell=s}).ToList();
        }

        static int KeyRank(string chord)
        {
            string key=Keyboard.MainKey(chord);
            if(key.Length==1 && Char.IsDigit(key[0])) return key=="0" ? 10 : key[0]-'0';
            return Keyboard.Keys[key]; // numeric function keys instead of F1, F10, F11, F2
        }

        internal static string Fold(string s)
        {
            return s.ToLowerInvariant().Replace(" ","").Replace("+","").Replace(":","")
                .Replace("ä","a").Replace("ö","o").Replace("ü","u").Replace("ß","ss");
        }

        internal bool Matches(string query)
        {
            if(query.Length==0) return true;
            return (Spell!=null && Fold(Spell.German+"|"+Spell.English+"|"+Spell.Alternative+"|"+Group+"|"+Spell.Word).Contains(query))
                || (Command!=null && Fold(Key+"|"+Command.Key+"|"+Command.Word).Contains(query));
        }
    }

    internal sealed partial class App
    {
        ComboBox BookProfile {get {return Ui<ComboBox>("BookProfile");}}
        ComboBox BookClass {get {return Ui<ComboBox>("BookClass");}}
        BookTab[] bookClasses;
        ComboBox BookGroup {get {return Ui<ComboBox>("BookGroup");}}
        ComboBox BookFilter {get {return Ui<ComboBox>("BookFilter");}}
        TextBox BookSearch {get {return Ui<TextBox>("BookSearch");}}
        BookTab bookTab;
        bool bookBusy,returnToBook;
        WowSpell editingSpell;
        double bookOffset;
        internal string BookText {get; private set;}

        void SetupBook()
        {
            Input.TextChanged+=delegate {if(editingSpell!=null) EditWordHint();};
            Ui<ScrollViewer>("BookScroll").ScrollChanged+=delegate
            {
                var viewer=Ui<ScrollViewer>("BookScroll");
                Ui<Grid>("BookHead").Margin=new Thickness(0,0,viewer.ComputedVerticalScrollBarVisibility==Visibility.Visible ? 0 : -SystemParameters.VerticalScrollBarWidth,0);
            };
            Click("Book",delegate {if(!Running) OpenBook(ProfileClass());});
            Click("Hotkeys",delegate {OpenBook(BookTab.Hotkeys);});
            BookClass.SelectionChanged+=delegate
            {
                if(!Running && !bookBusy && BookClass.SelectedIndex>=0) OpenBook(bookClasses[BookClass.SelectedIndex]);
            };
            Click("BookKeys",delegate {OpenBook(BookTab.Hotkeys);});
            Click("BookClose",CloseDialog);
            Click("BookClear",delegate {BookSearch.Clear(); BookSearch.Focus();});
            Click("BookCopy",CopyBook);
            BookGroup.SelectionChanged+=delegate {RenderBook();};
            BookFilter.SelectionChanged+=delegate {RenderBook();};
            BookSearch.TextChanged+=delegate {RenderBook();};
            BookProfile.SelectionChanged+=delegate
            {
                if(bookBusy || Running || BookProfile.SelectedItem==null) return;
                ProfileList.SelectedItem=BookProfile.SelectedItem;
                OpenBook(bookTab==BookTab.Hotkeys ? bookTab : ProfileClass());
            };
        }

        void EditWordHint()
        {
            var hint=Text("EditHint");
            hint.Foreground=soft;
            hint.Text=Config.Prefix ? L.T("„Taste“ wird beim Sprechen vorangestellt.","Start each spoken command with “key”.") :
                editingSpell==null ? L.T("Schreib Zahlen als Wort, z. B. „vier“.","Spell out numbers, such as “four”.") :
                L.T("Sprich den Namen oder wähle ein eigenes Kürzel.","Say the name or enter a shorter command.");
            if(editingSpell==null || Config.WindowsEngine || String.IsNullOrWhiteSpace(Input.Text)) return;
            string phrase=Binding.Spoken((Config.Prefix ? L.T("Taste ","key ") : "")+Input.Text);
            try
            {
                string form=Offline.SpokenForm(phrase);
                if(form!=null && (String.Equals(phrase,form,StringComparison.OrdinalIgnoreCase) ||
                    !Config.Commands.Any(b=>b!=editing && WordPatterns.Id(b,Config.Prefix)==form))) return;
                hint.Foreground=warn;
                hint.Text=Config.Prefix ? L.T("Vosk kennt diesen Namen nicht. Kürze ihn oder trainiere ihn ohne „Taste“ davor.",
                    "Vosk needs a different command or training with the prefix off.") :
                    L.T("Für diesen Namen braucht Vosk Stimmtraining. Du kannst auch ein kürzeres Wort wählen.",
                        "Vosk needs voice training for this name. You can also use a shorter word.");
            }
            catch(Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
        }

        BookTab? KnownClass()
        {
            var linked=Config.Commands.Select(WowSpell.Match).Where(s=>s!=null)
                .GroupBy(s=>s.Class).OrderByDescending(g=>g.Count()).FirstOrDefault();
            if(linked!=null) return linked.Key;
            var words=System.Text.RegularExpressions.Regex.Split(Config.ProfileName??"",@"[^\p{L}]+");
            foreach(var tab in WowClasses.All)
                if(words.Any(w=>w.Equals(WowClasses.Label(tab,false),StringComparison.OrdinalIgnoreCase) ||
                    w.Equals(WowClasses.Label(tab,true),StringComparison.OrdinalIgnoreCase))) return tab;
            return null;
        }
        BookTab ProfileClass() {return KnownClass()??BookTab.Mage;}

        void OpenBook(BookTab tab)
        {
            bool keysOnly=tab==BookTab.Hotkeys;
            if(Running && !keysOnly) return;
            bookBusy=true;
            try
            {
                bookTab=tab;
                BookProfile.ItemsSource=ProfileList.ItemsSource;
                BookProfile.SelectedItem=ProfileList.SelectedItem;
                BookProfile.IsEnabled=!Running;
                Text("BookTitle").Text=keysOnly ? L.T("Aktuelle Belegung","Current bindings") : "WoW Forever  ·  1.60";
                bookClasses=WowClasses.LocalOrder();
                BookClass.ItemsSource=bookClasses.Select(c=>WowClasses.Label(c)).ToArray();
                BookClass.SelectedIndex=Array.IndexOf(bookClasses,tab);
                BookClass.IsEnabled=!Running;
                Show("BookPrompt",keysOnly);
                Btn("BookKeys").Background=keysOnly ? highlight : ColorOf("#263041");
                Btn("BookKeys").Foreground=keysOnly ? green : pale;
                Show("BookGroup",!keysOnly);
                BookGroup.ItemsSource=new[]{L.T("Alle Bereiche","All categories")}.Concat(
                    WowSpell.All.Where(s=>s.Class==tab).Select(s=>s.Group).Distinct()).ToArray();
                BookGroup.SelectedIndex=0;
                BookFilter.ItemsSource=keysOnly ?
                    new[]{L.T("Alle Befehle","All commands"),L.T("Nur Zauber","Spells only"),L.T("Mehrfach belegt","Shared keys")} :
                    new[]{L.T("Alle Zauber","All spells"),L.T("Nicht belegt","Unassigned"),L.T("Belegt","Assigned")};
                BookFilter.SelectedIndex=0;
                BookSearch.Clear();
                OpenPanel("BookPanel");
            }
            finally {bookBusy=false;}
            RenderBook();
            BookSearch.Focus();
        }

        void RenderBook(bool restore=false)
        {
            if(bookBusy || Ui<Border>("BookPanel").Visibility!=Visibility.Visible) return;
            bool keysOnly=bookTab==BookTab.Hotkeys;
            string search=BookRow.Fold(BookSearch.Text);
            Show("SearchHint",BookSearch.Text.Length==0); Show("BookClear",BookSearch.Text.Length!=0);
            var all=BookRow.List(Config,bookTab);
            int filter=BookFilter.SelectedIndex;
            var visible=all.Where(r=>r.Matches(search) &&
                (keysOnly ? (filter==0 || (filter==1 ? r.Spell!=null : r.Uses>1)) :
                (BookGroup.SelectedIndex==0 || (string)BookGroup.SelectedItem==r.Group) &&
                (filter==0 || (filter==1 ? r.Command==null : r.Command!=null)))).ToList();

            int voice=all.Count(r=>r.Command!=null && r.Command.VoiceOnly);
            var manual=all.Where(r=>r.Command!=null && !r.Command.VoiceOnly);
            int distinct=manual.Select(r=>r.Key).Distinct().Count();
            int shared=manual.Where(r=>r.Uses>1).Select(r=>r.Key).Distinct().Count();
            string count=keysOnly ? distinct+L.T(" Tasten"," keys")+(shared==0?"":"  ·  "+shared+L.T(" mehrfach belegt"," shared")) :
                all.Count(r=>r.Command!=null)+L.T(" von "," of ")+all.Count+L.T(" belegt"," assigned");
            if(keysOnly && voice>0) count+="  ·  "+voice+L.T(" nur Sprache"," voice only");
            Text("BookCount").Text=(visible.Count==all.Count?"":visible.Count+L.T(" Treffer  ·  "," results  ·  "))+count;
            Text("BookHint").Text=Running ? L.T("Mikrofon aktiv. Zum Bearbeiten zuerst das Mikrofon stoppen.","Listening. Stop the microphone to edit bindings.") :
                voice>0 ? L.T("„Nur Sprache“ braucht keine eigene Taste. „An WoW übertragen“ zeigt die dafür reservierten Kombinationen.",
                    "Voice-only spells need no manual key. Use Send to WoW to see their reserved shortcuts.") :
                WowTransfer.ForWow(Config) ? L.T("„An WoW übertragen“ zeigt alle verknüpften Zauber im Profil. In WoW mit /reload laden und bestätigen.",
                    "Send to WoW previews all linked spells in this profile. Use /reload in game and confirm.") :
                keysOnly ? L.T("Übertrage die Tasten in WoW auf die passenden Aktionsleistenplätze. Orange markiert mehrfach belegte Tasten.",
                    "Set these keys on the matching action bar slots in WoW. Orange indicates shared keys.") :
                L.T("Zauber anklicken und Taste zuweisen. Nur gespeicherte Befehle sind im ausgewählten Profil aktiv.",
                    "Pick a spell and assign a key. Only saved commands are active in the selected profile.");
            Text("BookHint").Foreground=soft;
            Text("BookEmpty").Text=visible.Count!=0 ? "" : all.Count==0 ?
                L.T("Dieses Profil hat noch keine Belegungen.","This profile has no bindings yet.") :
                L.T("Keine Treffer. Ändere die Suche oder die Filter.","No results. Try a different search or filter.");
            Show("BookCopy",keysOnly);
            Show("BookSend",WowTransfer.ForWow(Config));
            Btn("BookSend").IsEnabled=!Running;
            Btn("BookCopy").IsEnabled=visible.Count!=0;

            var headings=keysOnly ? new[]{"Hotkey",L.T("Zauber","Spell"),L.T("Sprachbefehl","Voice command"),L.T("Aktion","Action")} :
                new[]{L.T("Zauber","Spell"),L.T("Bereich","Category"),"Hotkey"};
            int[] widths=keysOnly ? new[]{193,235,0,108} : new[]{0,207,220};
            var head=Ui<Grid>("BookHead");
            head.Children.Clear(); head.ColumnDefinitions.Clear();
            Columns(head,widths);
            for(int i=0;i<headings.Length;i++)
                Cell(head,i,new TextBlock {Text=headings[i].ToUpper(L.SpeechCulture),Style=(Style)View.FindResource("Small")});
            var list=Ui<StackPanel>("BookRows");
            list.Children.Clear();
            var export=new StringBuilder();
            export.AppendLine("VoxPad  ·  "+ProfileList.SelectedItem).AppendLine(String.Join("\t",headings));
            foreach(var r in visible)
            {
                list.Children.Add(MakeBookButton(r,widths,keysOnly));
                if(keysOnly) export.AppendLine(String.Join("\t",r.Key,r.Name,r.Command.Phrase(Config.Prefix),r.Command.ActionName));
            }
            BookText=keysOnly ? export.ToString() : "";
            Ui<ScrollViewer>("BookScroll").ScrollToVerticalOffset(restore ? bookOffset : 0);
        }

        static void Columns(Grid grid,int[] widths)
        {
            foreach(int width in widths)
                grid.ColumnDefinitions.Add(new ColumnDefinition {Width=width==0 ? new GridLength(1,GridUnitType.Star) : new GridLength(width)});
        }
        static void Cell(Grid grid,int col,UIElement item)
        {
            Grid.SetColumn(item,col); grid.Children.Add(item);
        }

        TextBlock BookLabel(string value,Brush tone,bool bold=false)
        {
            return new TextBlock {Text=value,Foreground=tone,FontSize=14,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,0,9,0)};
        }

        Button MakeBookButton(BookRow row,int[] widths,bool keysOnly)
        {
            var cmd=row.Command;
            var grid=new Grid {Margin=new Thickness(12,0,6,0)};
            Columns(grid,widths);
            int keyColumn=keysOnly ? 0 : 2;
            string description=row.Name;
            if(cmd==null)
            {
                string free=L.T("Nicht belegt","Unassigned");
                description+=" · "+free;
                Cell(grid,keyColumn,BookLabel(free,soft));
            }
            else
            {
                string phrase=cmd.Phrase(Config.Prefix);
                description+=" · "+phrase+"  →  "+row.Key+" · "+cmd.ActionName;
                var label=BookLabel(row.Key,row.Uses>1 ? warn : green,true);
                label.Margin=new Thickness(0);
                if(row.Uses>1) description+=L.T(" · Mehrfach belegt"," · Shared key");
                var cap=new Border {Style=(Style)View.FindResource("Cap"),MaxWidth=widths[keyColumn]-33,
                    Child=new Viewbox {StretchDirection=StretchDirection.DownOnly,Child=label}};
                Cell(grid,keyColumn,cap);
                if(row.Uses>1)
                {
                    var n=BookLabel(row.Uses+"×",warn,true);
                    n.HorizontalAlignment=HorizontalAlignment.Right;
                    Cell(grid,keyColumn,n);
                }
            }
            if(keysOnly)
            {
                if(row.Spell!=null && row.Spell.Druid && WowTransfer.ForWow(Config))
                {
                    var descriptionPanel=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
                    descriptionPanel.Children.Add(BookLabel(row.Name,pale,true));
                    var form=BookLabel(WowForms.Label(WowForms.Resolve(cmd,row.Spell)),soft);
                    form.FontSize=12;
                    descriptionPanel.Children.Add(form);
                    Cell(grid,1,descriptionPanel);
                }
                else Cell(grid,1,BookLabel(row.Name=="" ? "–" : row.Name,row.Name=="" ? soft : pale,true));
                Cell(grid,2,BookLabel(cmd.Phrase(Config.Prefix),pale));
                Cell(grid,3,BookLabel(cmd.ActionName,soft));
            }
            else
            {
                var title=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
                title.Children.Add(BookLabel(row.Name,pale,true));
                if(cmd!=null && (Config.Prefix || !String.Equals(cmd.Word,row.Spell.Word,StringComparison.OrdinalIgnoreCase)))
                {
                    var alias=BookLabel(L.Quote(cmd.Phrase(Config.Prefix)),soft);
                    alias.FontSize=12;
                    title.Children.Add(alias);
                }
                Cell(grid,0,title);
                Cell(grid,1,BookLabel(row.Group,soft));
                if(row.Uses<=1) Cell(grid,2,Glyph(cmd==null?"\uE710":"\uE70F",14,9,cmd==null?green:soft));
            }
            var button=new Button {Tag=row, ToolTip=description, Height=46, Padding=new Thickness(0),
                HorizontalContentAlignment=HorizontalAlignment.Stretch, VerticalContentAlignment=VerticalAlignment.Stretch,
                Background=Brushes.Transparent, FontWeight=FontWeights.Normal, IsHitTestVisible=!Running, Focusable=!Running,
                Content=new Border {BorderBrush=(Brush)View.FindResource("Hair"),BorderThickness=new Thickness(0,0,0,1),Child=grid}};
            AutomationProperties.SetName(button,description);
            button.Click+=delegate
            {
                if(Running) return;
                bookOffset=Ui<ScrollViewer>("BookScroll").VerticalOffset;
                returnToBook=true;
                Edit(cmd,row.Spell);
            };
            return button;
        }

        void CopyBook()
        {
            if(bookTab!=BookTab.Hotkeys || BookText.Length==0 || !Btn("BookCopy").IsEnabled) return;
            try
            {
                Clipboard.SetText(BookText);
                Text("BookHint").Text=L.T("Sichtbare Belegungen kopiert. Mit Strg + V in eine Tabelle oder Notiz einfügen.",
                    "Visible bindings copied. Press Ctrl + V to paste into a spreadsheet or note.");
                Text("BookHint").Foreground=green;
            }
            catch(System.Runtime.InteropServices.ExternalException)
            {
                Text("BookHint").Text=L.T("Zwischenablage belegt. Bitte noch einmal versuchen.","Clipboard busy. Please try again.");
                Text("BookHint").Foreground=warn;
            }
        }
    }
}
