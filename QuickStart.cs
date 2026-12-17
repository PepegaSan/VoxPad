using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace VoxPad
{
    internal static class QuickStart
    {
        // Only the supplied Vosk models need these short alternatives.
        // Keep the actual spell ID so the add-on can resolve the learned rank.
        internal static string Phrase(WowSpell spell,bool windows)
        {
            if(windows) return spell.Word;
            if(!String.IsNullOrEmpty(spell.ShortPhrase)) return spell.ShortPhrase;
            if(spell.Id.StartsWith("Portal: ") || spell.Id.StartsWith("Teleport: "))
            {
                string city=spell.Id.Substring(spell.Id.IndexOf(':')+2);
                string target=null;
                switch(city)
                {
                    case "Darnassus":target=L.T("Wald","forest");break;
                    case "Ironforge":target=L.T("Eisen","iron");break;
                    case "Orgrimmar":target=L.T("Wüste","desert");break;
                    case "Stormwind":target=L.T("Sturm","storm");break;
                    case "Undercity":target=L.T("Schatten","shadow");break;
                    case "Dalaran":target=L.T("Magie","magic");break;
                    case "Moonglade":target=L.T("Mond","moon");break;
                }
                if(target!=null) return (spell.Id.StartsWith("Portal: ")?"Portal ":L.T("Reise ","Travel "))+target;
            }
            if(L.English)
            {
                switch(spell.Id)
                {
                    case "Frostfire Bolt":return "Frost fire bolt";
                    case "Mage Armor":return "Magic armor";
                    case "Faerie Fire":return "Fairy fire";
                    case "Moonkin Form":return "Moon form";
                }
            }
            else
            {
                switch(spell.Id)
                {
                    case "Evocation":return "Energie sammeln";
                    case "Mana Shield":return "Magischer Schild";
                    case "Arcane Wrath":return "Magischer Zorn";
                    case "Conjure Water":return "Wasser holen";
                    case "Conjure Food":return "Essen holen";
                    case "Conjure Mana Agate":return "Stein eins";
                    case "Conjure Mana Jade":return "Stein zwei";
                    case "Conjure Mana Citrine":return "Stein drei";
                    case "Conjure Mana Ruby":return "Stein vier";
                    case "Moonkin Form":return "Mondgestalt";
                    case "Demoralizing Roar":return "Gebrüll";
                }
            }
            return spell.Word;
        }

        internal static Settings Create(Settings source,string name,IEnumerable<WowSpell> selection,IEnumerable<Binding> controls)
        {
            var cfg=GameProfile.From(source,name,"Wow",false);
            var spells=selection.Distinct().ToArray();
            if(spells.Length==0 || spells.Any(s=>s.Class!=spells[0].Class))
                throw new InvalidDataException(L.T("Wähle Zauber einer Klasse.","Choose spells from one class."));
            var phrases=new HashSet<string>(spells.Select(s=>Binding.Spoken(Phrase(s,cfg.WindowsEngine))),StringComparer.OrdinalIgnoreCase);
            foreach(var b in controls)
            {
                if(WowSpell.Match(b)!=null || phrases.Contains(Binding.Spoken(b.Word))) continue;
                if(cfg.Check(b,null)!=null) throw new InvalidDataException(b.Word);
                cfg.Commands.Add(new Binding(b.Word,b.Key,b.Duration){KeyOnly=true});
            }
            var keys=new Queue<string>(WowAuto.Keys(cfg.Commands));
            foreach(var spell in spells)
            {
                if(keys.Count==0) throw new InvalidDataException(L.T("Nicht genügend freie Sprachkombinationen.","No free voice shortcuts."));
                var b=new Binding(Phrase(spell,cfg.WindowsEngine),keys.Dequeue()){Spell=spell,VoiceOnly=true};
                string error=cfg.Check(b,null);
                if(error!=null) throw new InvalidDataException(error);
                cfg.Commands.Add(b);
            }
            return cfg;
        }
    }

    internal sealed partial class App
    {
        readonly HashSet<WowSpell> quickSelected=new HashSet<WowSpell>();
        BookTab quickClass;
        Settings quickConfig;
        string quickFile;
        TextBox QuickSearch {get {return Ui<TextBox>("QuickSearch");}}
        void SetupQuick()
        {
            Click("Quick",delegate
            {
                if(Running) return;
                quickSelected.Clear();
                Ui<CheckBox>("QuickGeneral").IsChecked=true;
                OpenPanel("QuickPanel");
                BuildClassTabs(ProfileClass());
            });
            Click("QuickAll",delegate
            {
                quickSelected.UnionWith(WowSpell.All.Where(s=>s.Class==quickClass));
                if(QuickSearch.Text.Length>0) QuickSearch.Clear(); else QuickRows();
            });
            Click("QuickNone",delegate {quickSelected.RemoveWhere(s=>s.Class==quickClass);QuickRows();});
            QuickSearch.TextChanged+=delegate {QuickRows();};
            Click("QuickCancel",CloseDialog);
            Click("QuickNext",QuickReview);
        }

        void BuildClassTabs(BookTab selected)
        {
            var grid=Ui<Grid>("QuickClasses");
            grid.Children.Clear();grid.ColumnDefinitions.Clear();
            RadioButton active=null;
            foreach(var tab in WowClasses.LocalOrder())
            {
                string label=WowClasses.Label(tab);
                var button=new RadioButton {Tag=tab,Content=label,Style=(Style)View.FindResource("ClassTab")};
                Grid.SetColumn(button,grid.ColumnDefinitions.Count);
                grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(29+label.Length*8,GridUnitType.Star)});
                AutomationProperties.SetAutomationId(button,"Quick"+tab);
                button.Checked+=delegate
                {
                    quickClass=(BookTab)button.Tag;
                    if(QuickSearch.Text.Length>0) QuickSearch.Clear(); else QuickRows();
                };
                grid.Children.Add(button);
                if(tab==selected) active=button;
            }
            active.IsChecked=true;
            active.Focus();
        }
        void QuickCount()
        {
            int n=quickSelected.Count(s=>s.Class==quickClass);
            int total=WowSpell.All.Count(s=>s.Class==quickClass);
            Text("QuickCount").Text=n+" / "+total+L.T(" gewählt"," selected");
            Btn("QuickNext").IsEnabled=n>0;
            Btn("QuickNone").IsEnabled=n>0;
            Btn("QuickAll").IsEnabled=n!=total;
            var hint=Text("QuickInfo");
            hint.Foreground=soft;
            hint.Text=L.T("Sprich den Text unter „Sprachbefehl“. Nur gelernte Zauber funktionieren.",
                "Say the words in the voice column. Only learned spells work in WoW.");
        }
        void QuickRows()
        {
            var list=Ui<StackPanel>("QuickRows");
            list.Children.Clear();
            string query=BookRow.Fold(QuickSearch.Text);
            Show("QuickPlaceholder",query=="");
            foreach(var spell in WowSpell.All.Where(s=>s.Class==quickClass).OrderBy(s=>s.Name))
            {
                var phrase=QuickStart.Phrase(spell,Config.WindowsEngine);
                string say=(Config.Prefix?L.T("Taste ","key "):"")+phrase;
                if(query!="" && !BookRow.Fold(spell.Name+"|"+spell.English+"|"+spell.German+"|"+say+"|"+spell.Group).Contains(query)) continue;
                var row=new CheckBox {IsChecked=quickSelected.Contains(spell),Tag=spell,MinHeight=42,
                    Padding=new Thickness(18,5,4,5),Margin=new Thickness(12,0,9,0),
                    HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Center};
                var grid=new Grid {Background=Brushes.Transparent};
                Columns(grid,new[]{0,282,140});
                Cell(grid,0,BookLabel(spell.Name,pale,true));
                Cell(grid,1,BookLabel(say,green));
                Cell(grid,2,BookLabel(spell.Group,soft));
                row.Content=grid;
                row.ToolTip=spell.Name+"  ·  "+L.Quote(say);
                AutomationProperties.SetName(row,spell.Name+", "+L.T("Sprachbefehl ","voice command ")+say);
                row.Checked+=delegate {quickSelected.Add(spell);QuickCount();};
                row.Unchecked+=delegate {quickSelected.Remove(spell);QuickCount();};
                list.Children.Add(row);
            }
            Text("QuickEmpty").Text=L.T("Keine Treffer","No matches");
            Show("QuickEmpty",list.Children.Count==0);
            QuickCount();
            Ui<ScrollViewer>("QuickScroll").ScrollToTop();
        }
        IEnumerable<Binding> QuickControls()
        {
            if(Ui<CheckBox>("QuickGeneral").IsChecked!=true) return Enumerable.Empty<Binding>();
            var existing=profiles.Where(p=>p.ForProgram("Wow")).Select(p=>Settings.Read(p.FileName))
                .Where(c=>c.Commands.Any(b=>WowSpell.Match(b)!=null)).ToList();
            if(existing.Count==0)
                return Settings.Default().Commands.Where(b=>b.Duration==-1 || b.Key=="Leertaste" || b.Key=="M");
            return existing[0].Commands.Where(b=>WowSpell.Match(b)==null && existing.All(c=>c.Commands.Any(
                x=>x.Key==b.Key && x.Duration==b.Duration && x.Word.Equals(b.Word,StringComparison.OrdinalIgnoreCase) && WowSpell.Match(x)==null)));
        }
        void QuickReview()
        {
            if(Running || !quickSelected.Any(s=>s.Class==quickClass)) return;
            try
            {
                var label=L.T("Schnellstart · ","Quick start · ")+WowClasses.Label(quickClass);
                var name=label;
                for(int n=2;profiles.Any(p=>p.ForProgram("Wow") && p.Name.Equals(name,StringComparison.OrdinalIgnoreCase));n++) name=label+" "+n;
                quickConfig=QuickStart.Create(Config,name,WowSpell.All.Where(s=>s.Class==quickClass && quickSelected.Contains(s)),QuickControls());
                quickFile=Path.Combine(ProfileDirectory,Guid.NewGuid().ToString("N")+".xml");
                ReviewTransfer();
            }
            catch(Exception e)
            {
                quickConfig=null;quickFile=null;
                Text("QuickInfo").Text=e.Message;
                Text("QuickInfo").Foreground=warn;
            }
        }
        void SaveQuickTransfer()
        {
            if(File.Exists(quickFile)) throw new IOException(L.T("Profilname bereits belegt.","Profile already exists."));
            quickConfig.Save(quickFile);
            try {pendingWow.Write(wowDirectory);}
            catch
            {
                // The new profile exists only for this pending transfer.
                File.Delete(quickFile);
                throw;
            }
            var next=quickConfig;
            file=quickFile;
            quickFile=null;quickConfig=null;
            ActivateProfile(next);
            ReloadProfiles();
            RememberProfile();
        }
    }
}
