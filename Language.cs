using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;

namespace VoxPad
{
    // One active language per session. Switching is only allowed while stopped.
    internal static class L
    {
        internal static bool English;
        internal static string T(string de,string en) { return English ? en : de; }
        internal static string Code { get { return T("de","en"); } }
        internal static CultureInfo SpeechCulture { get { return CultureInfo.GetCultureInfo(T("de-DE","en-US")); } }
        internal static string Quote(string text) { return T("„","“")+text+T("“","”"); }
        internal static string Profile(string dir) { return Path.Combine(dir,T("Befehle.xml","Commands.en.xml")); }
        internal static void Load(string dir)
        {
            string pref=Path.Combine(dir,"language.txt");
            English=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName!="de" &&
                !File.Exists(Path.Combine(dir,"Befehle.xml"));
            if(File.Exists(pref))
            {
                string choice=File.ReadAllText(pref).Trim();
                if(choice=="de" || choice=="en") English=choice=="en";
            }
        }
        internal static void Set(string dir,bool english)
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir,"language.txt"),english ? "en" : "de");
            English=english;
        }
        internal static ResourceDictionary Resources()
        {
            using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream("Strings."+Code+".xaml"))
                return (ResourceDictionary)XamlReader.Load(src);
        }

        // Stable key IDs keep old bindings compatible regardless of UI language.
        static readonly Dictionary<string,string> KeyLabels=new Dictionary<string,string>
        {
            {"Leertaste","Space"},{"Rücktaste","Backspace"},{"Bild auf","Page Up"},{"Bild ab","Page Down"},
            {"Ende","End"},{"Pos 1","Home"},{"Links","Left"},{"Oben","Up"},{"Rechts","Right"},{"Unten","Down"}
        };
        internal static string Key(string value)
        {
            if(value.IndexOf('+')>=0) return String.Join(" + ",Array.ConvertAll(value.Split('+'),Key));
            if(value=="Ctrl") return T("Strg","Ctrl");
            string label;
            return English && KeyLabels.TryGetValue(value,out label) ? label : value;
        }
        internal static string KeyId(string value)
        {
            if(English) foreach(var kv in KeyLabels) if(kv.Value==value) return kv.Key;
            return value;
        }
    }
}
