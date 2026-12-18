using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace VoxPad
{
    // SavedVariables are Lua source. Read only the small literal table written
    // by this add-on. Never execute it or copy Lua source out of an archive.
    internal sealed class WowCharacter
    {
        internal readonly string Account,Realm,Name;
        internal readonly Dictionary<string,string> Values=new Dictionary<string,string>();
        internal readonly Dictionary<string,string> Approved=new Dictionary<string,string>();
        internal const int Limit=1024*1024;
        static readonly CultureInfo Culture=CultureInfo.InvariantCulture;
        static readonly Regex Profile=new Regex(@"\A(?:de|en)[0-9a-f]{32}\z");

        static string Segment(string s)
        {
            if(String.IsNullOrWhiteSpace(s) || s.Length>128 || s!=s.Trim() || s.EndsWith(".",StringComparison.Ordinal)
                || s.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || s.Contains("~") ||
                Regex.IsMatch(s,@"\A(?:con|prn|aux|nul|conin\$|conout\$|com[0-9¹²³]|lpt[0-9¹²³]) *(?:\.|\z)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
                throw new InvalidDataException();
            return s;
        }

        internal WowCharacter(string account,string realm,string name)
        {
            Account=Segment(account);Realm=Segment(realm);Name=Segment(name);
        }
        internal string Identity {get {return Account+"\t"+Realm+"\t"+Name;}}
        internal static string Hash(string revision)
        {
            using(var sha=SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(revision))).Replace("-","");
        }
        void Add(string key,string value)
        {
            if(value==null || value.Length>64 || Values.ContainsKey(key)) throw new InvalidDataException();
            bool valid=false;
            switch(key)
            {
                case "selected":valid=Profile.IsMatch(value);break;
                case "disabled":valid=value=="true" || value=="false";break;
                case "display":valid=value=="off" || value=="last";break;
                case "iconSize":valid=new[]{"48","64","80","96"}.Contains(value);break;
                case "iconX":case "iconY":
                    double number;
                    valid=Double.TryParse(value,NumberStyles.Float,Culture,out number) && Math.Abs(number)<=100000;
                    if(valid) value=number.ToString("R",Culture);
                    break;
            }
            if(!valid) throw new InvalidDataException();
            Values.Add(key,value);
        }
        void Approval(string id,string digest)
        {
            if(!Profile.IsMatch(id??"") || !Regex.IsMatch(digest??"",@"\A[0-9A-F]{64}\z") ||
                Approved.ContainsKey(id) || Approved.Count>=4096) throw new InvalidDataException();
            Approved.Add(id,digest);
        }
        internal XElement Export()
        {
            return new XElement("Character",new XAttribute("account",Account),new XAttribute("realm",Realm),
                new XAttribute("name",Name),Values.Select(v=>new XAttribute(v.Key,v.Value)),
                Approved.Select(p=>new XElement("Approval",new XAttribute("profile",p.Key),new XAttribute("hash",p.Value))));
        }
        internal static WowCharacter Import(XElement node)
        {
            if(node.Name!="Character" || node.Nodes().Any(x=>!(x is XElement))) throw new InvalidDataException();
            var value=new WowCharacter((string)node.Attribute("account"),(string)node.Attribute("realm"),(string)node.Attribute("name"));
            foreach(var attr in node.Attributes())
            {
                if(attr.Name=="account" || attr.Name=="realm" || attr.Name=="name") continue;
                value.Add(attr.Name.ToString(),attr.Value);
            }
            foreach(var p in node.Elements())
            {
                if(p.Name!="Approval" || p.Nodes().Any() || p.Attributes().Count()!=2) throw new InvalidDataException();
                value.Approval((string)p.Attribute("profile"),(string)p.Attribute("hash"));
            }
            return value;
        }

        // Recreate approvals solely from the validated rows of the matching
        // profile, including its language-wide automatic shortcut set.
        internal bool NeedsReview(Dictionary<string,string> revisions)
        {
            string id,hash,revision;
            return Values.TryGetValue("selected",out id) && !(Values.ContainsKey("disabled") && Values["disabled"]=="true") &&
                (!Approved.TryGetValue(id,out hash) || !revisions.TryGetValue(id,out revision) || Hash(revision)!=hash);
        }
        static string Quote(string s)
        {
            return "\""+s.Replace("\\","\\\\").Replace("\"","\\\"").Replace("\n","\\n").Replace("\t","\\t")+"\"";
        }
        internal byte[] Render(Dictionary<string,string> revisions)
        {
            var result=new StringBuilder("VoxPadCharacter = {\n");
            foreach(var v in Values)
            {
                string literal=v.Key=="display" || v.Key=="selected" ? Quote(v.Value) : v.Value;
                result.Append("[").Append(Quote(v.Key)).Append("] = ").Append(literal).Append(",\n");
            }
            result.Append("[\"approved\"] = {\n");
            foreach(var p in Approved)
            {
                string revision;
                if(!revisions.TryGetValue(p.Key,out revision) || Hash(revision)!=p.Value) continue;
                result.Append("[").Append(Quote(p.Key)).Append("] = ").Append(Quote(revision)).Append(",\n");
                if(result.Length>Limit) throw new InvalidDataException();
            }
            var bytes=Encoding.UTF8.GetBytes(result.Append("},\n}\n").ToString());
            if(bytes.Length>Limit) throw new InvalidDataException();
            return bytes;
        }

        internal void Read(byte[] data)
        {
            var reader=new LiteralReader(new UTF8Encoding(false,true).GetString(data).TrimStart('\uFEFF'));
            reader.Expect("VoxPadCharacter");reader.Expect("=");reader.Expect("{");
            bool approvals=false;
            while(!reader.Take("}"))
            {
                string key=reader.Key();
                if(key=="approved")
                {
                    if(approvals) throw new InvalidDataException();
                    approvals=true;
                    reader.Expect("{");
                    while(!reader.Take("}"))
                    {
                        string id=reader.Key();
                        Approval(id,Hash(reader.Quoted()));
                        if(!reader.Take(",")) {reader.Expect("}");break;}
                    }
                }
                else Add(key,key=="display" || key=="selected" ? reader.Quoted() : reader.Value());
                if(!reader.Take(",")) {reader.Expect("}");break;}
            }
            reader.Finish();
        }

        sealed class LiteralReader
        {
            readonly string text;
            int pos;
            internal LiteralReader(string data){text=data;}
            void Skip(){while(pos<text.Length && Char.IsWhiteSpace(text[pos])) pos++;}
            internal bool Take(string token)
            {
                Skip();
                if(text.Length-pos<token.Length || String.CompareOrdinal(text,pos,token,0,token.Length)!=0) return false;
                pos+=token.Length;return true;
            }
            internal void Expect(string token){if(!Take(token)) throw new InvalidDataException();}
            internal string Key(){Expect("[");string key=Quoted();Expect("]");Expect("=");return key;}
            internal string Value()
            {
                Skip();int start=pos;
                while(pos<text.Length && !Char.IsWhiteSpace(text[pos]) && text[pos]!=',' && text[pos]!='}') pos++;
                return text.Substring(start,pos-start);
            }
            internal string Quoted()
            {
                Expect("\"");
                var value=new StringBuilder();
                while(pos<text.Length)
                {
                    char c=text[pos++];
                    if(c=='"') return value.ToString();
                    if(c=='\\')
                    {
                        if(pos>=text.Length) break;
                        switch(c=text[pos++])
                        {
                            case 'n':c='\n';break;
                            case 'r':c='\r';break;
                            case 't':c='\t';break;
                            case '"':case '\\':break;
                            default:throw new InvalidDataException();
                        }
                    }
                    value.Append(c);
                }
                throw new InvalidDataException();
            }
            internal void Finish(){Skip();if(pos!=text.Length) throw new InvalidDataException();}
        }
    }
}
