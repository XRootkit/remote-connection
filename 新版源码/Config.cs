using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using Microsoft.VisualBasic.FileIO;

namespace RemoteDesktopList {
    public sealed class Entry {
        internal string TagColor;
        public string Name { get; set; }
        public string Host { get; set; }
        public int Port { get; set; }
        public string User { get; set; }
        public string Group { get; set; }
        public string Notes { get; set; }
        public string List { get; set; }
        [ScriptIgnore] public string Address { get { return (Host.Contains(":") ? "[" + Host + "]" : Host) + ":" + Port.ToString(CultureInfo.InvariantCulture); } }
    }
    public sealed class Settings {
        public int Version { get; set; }
        public bool Dark { get; set; }
        public string LastList { get; set; }
        public List<Entry> Servers { get; set; }
        public Dictionary<string,Entry> LocalEdits { get; set; }
        public List<string> HiddenLegacy { get; set; }
    }
    internal sealed class ImportResult {
        public readonly List<Entry> Entries = new List<Entry>();
        public int Skipped, DefaultPorts;
        internal bool AdminSession;
        internal bool DarkTheme=true;
        internal byte[] Revision;
    }
    internal static class Config {
        internal const int DefaultPort = 3389;
        internal const string LegacyList = "旧版服务器";
        const int MaxFile = 4 * 1024 * 1024;
        internal static Settings New() { return new Settings { Version = 1, Dark = false, LastList = "默认列表", Servers = new List<Entry>(), LocalEdits=new Dictionary<string,Entry>(), HiddenLegacy=new List<string>() }; }
        static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = MaxFile, RecursionLimit = 16 }; }
        static byte[] Read(string path) {
            using (var f = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read)) {
                if (f.Length == 0 || f.Length > MaxFile) throw new InvalidDataException("文件为空或超过 4 MB。");
                var b = new byte[(int)f.Length]; int n = 0, k;
                while (n < b.Length && (k = f.Read(b, n, b.Length - n)) > 0) n += k;
                if (n != b.Length) throw new EndOfStreamException("文件读取不完整。");
                return b;
            }
        }
        static string DecodeText(byte[] b) {
            if (b.Length >= 2 && b[0] == 0xff && b[1] == 0xfe) return new UnicodeEncoding(false, true, true).GetString(b, 2, b.Length - 2);
            if (b.Length >= 2 && b[0] == 0xfe && b[1] == 0xff) return new UnicodeEncoding(true, true, true).GetString(b, 2, b.Length - 2);
            try { return new UTF8Encoding(false, true).GetString(b).TrimStart('\uFEFF'); } catch (DecoderFallbackException) { return Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(b); }
        }
        static string Field(string s, int max) {
            s = (s ?? "").Trim();
            if (s.Length > max || s.Any(char.IsControl)) throw new InvalidDataException("配置包含过长字段或控制字符。");
            return s;
        }
        internal static Entry Normalize(Entry e, string fallbackList) {
            if (e == null) throw new InvalidDataException("存在空记录。");
            string host = Field(e.Host, 253);
            if (host.Length > 2 && host[0] == '[' && host[host.Length - 1] == ']') host = host.Substring(1, host.Length - 2);
            IPAddress ip;
            if (IPAddress.TryParse(host, out ip)) {
                if (ip.AddressFamily == AddressFamily.InterNetwork && host.Count(c => c == '.') != 3) throw new InvalidDataException("请输入完整的 IPv4 地址。");
                if (ip.AddressFamily == AddressFamily.InterNetworkV6 && !System.Text.RegularExpressions.Regex.IsMatch(host, @"\A[0-9a-fA-F:.]+(?:%[0-9]+)?\z")) throw new InvalidDataException("IPv6 地址无效。");
                host = ip.ToString();
            } else {
                if (host.Any(c => c > 127)) { try { host = new IdnMapping().GetAscii(host); } catch (ArgumentException) { throw new InvalidDataException("服务器名称无效。"); } }
                if (host.Length == 0 || host.Length > 253 || !host.TrimEnd('.').Split('.').All(label => System.Text.RegularExpressions.Regex.IsMatch(label, @"\A[A-Za-z0-9_](?:[A-Za-z0-9_-]{0,62})\z") && !label.EndsWith("-")) || host.EndsWith("..")) throw new InvalidDataException("请输入有效的主机名或 IP 地址，不要包含端口。");
            }
            if (e.Port < 1 || e.Port > 65535) throw new InvalidDataException("端口必须在 1–65535 之间。");
            string name = Field(e.Name, 120), list = Field(e.List, 80);
            return new Entry { Host = host, Port = e.Port, Name = name.Length == 0 ? host : name, User = Field(e.User, 128), Group = Field(e.Group, 80), Notes = Field(e.Notes, 300), List = list.Length == 0 ? Field(fallbackList, 80) : list };
        }
        internal static Settings Load(string path) {
            Settings x;
            try { x = Json().Deserialize<Settings>(DecodeText(Read(path))); }
            catch (ArgumentException) { throw new InvalidDataException("JSON 配置无效。"); }
            catch (InvalidOperationException) { throw new InvalidDataException("JSON 配置无效。"); }
            if (x == null || x.Version != 1 || x.Servers == null || x.Servers.Count > 10000) throw new InvalidDataException("不是受支持的远程连接 JSON 配置。");
            x.LastList = Field(x.LastList, 80);
            if (x.LastList.Length == 0) x.LastList = "默认列表";
            x.Servers=x.Servers.Select(y=>Normalize(y,x.LastList)).ToList();
            x.LocalEdits=(x.LocalEdits??new Dictionary<string,Entry>()).ToDictionary(kv=>kv.Key,kv=>Normalize(kv.Value,LegacyList));
            x.HiddenLegacy=x.HiddenLegacy??new List<string>();return x;
        }
        internal static void Save(string path, Settings state) {
            var text = Json().Serialize(state);
            if (Encoding.UTF8.GetByteCount(text) > MaxFile) throw new InvalidDataException("配置超过 4 MB。");
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                File.WriteAllText(temp, text, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        static byte[] LegacyTransform(byte[] data) {
            // Fixed format key embedded in the legacy application, not a user's password.
            var key = Encoding.ASCII.GetBytes("9527"); var s = new byte[256];
            for (int i = 0; i < s.Length; i++) s[i] = (byte)i;
            int j = 0;
            for (int i = 0; i < s.Length; i++) { j = (j + s[i] + key[i % key.Length]) & 255; byte t = s[i]; s[i] = s[j]; s[j] = t; }
            var result = new byte[data.Length]; j = 0;
            for (int n = 0, i = 0; n < data.Length; n++) {
                i = (i + 1) & 255; j = (j + s[i]) & 255; byte t = s[i]; s[i] = s[j]; s[j] = t;
                result[n] = (byte)(data[n] ^ s[(s[i] + s[j]) & 255]);
            }
            return result;
        }
        internal static ImportResult ReadLegacy(string path) {var bytes=Read(path);var result=ParseLegacy(bytes);result.Revision=bytes;return result;}
        internal static ImportResult ParseLegacy(byte[] input) { return ParseLegacy(input,null); }
        delegate void LegacyRow(Entry entry,int index,byte[] plain,int lineStart,int lineEnd,int passStart,int passEnd);
        static ImportResult ParseLegacy(byte[] input, LegacyRow visit) {
            var plain = LegacyTransform(input);
            var result = new ImportResult();
            // Split lines/fields by their single-byte separators; never decode the password field or metadata into strings.
            int start = 0; var offsets = new int[3]; bool knownMetadata=false;
            var tagColors=new Dictionary<string,string>(StringComparer.Ordinal);
            try {
                for (int end = 0; end <= plain.Length; end++) {
                    if (end != plain.Length && plain[end] != 10) continue;
                    int limit = end > start && plain[end - 1] == 13 ? end - 1 : end;
                    if (AsciiEquals(plain,start,limit,"#admin:1")) {result.AdminSession=true;knownMetadata=true;}
                    if (AsciiEquals(plain,start,limit,"#admin:0")) knownMetadata=true;
                    ReadColorFooter(plain,start,limit,tagColors);
                    if(AsciiEquals(plain,start,limit,"#RDLTheme:v1:light"))result.DarkTheme=false;
                    if (start < limit && plain[start] != (byte)'#') {
                        int bars = 0;
                        for (int i = start; i < limit && bars < offsets.Length; i++) {
                            if (plain[i] >= 0x81 && plain[i] <= 0xfe && i + 1 < limit) { i++; continue; }
                            if (plain[i] == (byte)'|') offsets[bars++] = i;
                        }
                        try {
                            if (bars < 3) throw new InvalidDataException();
                            var enc = Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
                            string host = enc.GetString(plain, start, offsets[0] - start);
                            string p = enc.GetString(plain, offsets[0] + 1, offsets[1] - offsets[0] - 1).Trim();
                            string user = enc.GetString(plain, offsets[1] + 1, offsets[2] - offsets[1] - 1);
                            int port = DefaultPort;
                            if (p.Length > 0 && !int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out port)) throw new InvalidDataException();
                            int passStart=offsets[2]+1,passEnd=LegacyDelimiter(plain,passStart,limit);
                            string notes="";
                            if(passEnd<limit){
                                int noteStart=passEnd+1,noteEnd=LegacyDelimiter(plain,noteStart,limit);
                                notes=enc.GetString(plain,noteStart,noteEnd-noteStart);
                            }
                            var entry=Normalize(new Entry { Host=host,Port=port,User=user,Notes=notes,List=LegacyList },LegacyList);
                            if(visit!=null)visit(entry,result.Entries.Count,plain,start,limit,passStart,passEnd);
                            result.Entries.Add(entry);
                            if (p.Length == 0) result.DefaultPorts++;
                            if (result.Entries.Count > 10000) throw new OverflowException();
                        } catch (InvalidDataException) { result.Skipped++; } catch (DecoderFallbackException) { result.Skipped++; }
                    }
                    start = end + 1;
                }
            } catch (OverflowException) { throw new InvalidDataException("旧配置记录过多。"); }
            finally { Array.Clear(plain, 0, plain.Length); }
            if (result.Entries.Count==0&&(!knownMetadata||result.Skipped>0)) throw new InvalidDataException("未在文件中找到可读取的旧版服务器记录。");
            if(tagColors.Count>0){var keys=ColorKeys(result.Entries);for(int i=0;i<keys.Count;i++){string color;if(tagColors.TryGetValue(keys[i],out color))result.Entries[i].TagColor=color;}}
            return result;
        }
        static int LegacyDelimiter(byte[] plain,int start,int limit){
            for(int i=start;i<limit;i++){
                if(plain[i]>=0x81&&plain[i]<=0xfe&&i+1<limit){i++;continue;}
                if(plain[i]=='|')return i;
            }
            return limit;
        }
        static bool AsciiEquals(byte[] plain,int start,int limit,string val){
            if(limit-start!=val.Length)return false;
            for(int i=0;i<val.Length;i++)if(plain[start+i]!=(byte)val[i])return false;
            return true;
        }
        internal static string ReadLegacyPassword(string path,int ordinal,Entry expected,out bool adminSession) {
            string password=null; bool matched=false;
            var parsed=ParseLegacy(Read(path), (entry,index,plain,lineStart,lineEnd,start,end) => {
                if(index!=ordinal || !string.Equals(entry.Host,expected.Host,StringComparison.OrdinalIgnoreCase) || entry.Port!=expected.Port || !string.Equals(entry.User,expected.User,StringComparison.Ordinal)) return;
                matched=true;
                int count=end-start;if(count>0&&count<=2048)password=LegacyEncoding().GetString(plain,start,count);
            });
            adminSession=parsed.AdminSession;
            if(!matched)throw new InvalidDataException("旧配置已改变。请重新打开旧配置并确认要连接的服务器。");
            if(password!=null&&password.Any(char.IsControl))throw new InvalidDataException("这条旧密码记录无法用于远程桌面。其余配置未改动。");
            return password;
        }
        static Encoding LegacyEncoding(){return Encoding.GetEncoding(936,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback);}
        static void LegacyText(Stream stream,string value){
            byte[] encoded=null;
            try{encoded=LegacyEncoding().GetBytes(value);stream.Write(encoded,0,encoded.Length);}
            catch(EncoderFallbackException){throw new InvalidDataException("旧配置不支持部分字符，例如表情符号。");}
            finally{if(encoded!=null)Array.Clear(encoded,0,encoded.Length);}
        }
        static string LegacyValue(string value){
            if(value.IndexOf('|')>=0||value.Any(char.IsControl))throw new InvalidDataException("旧配置的字段不能包含竖线 |、换行或控制字符。");
            return value;
        }
        static void WriteLegacyRow(Stream stream,Entry entry,string password,byte[] plain,int passStart,int passEnd){
            var x=Normalize(entry,LegacyList);
            if(x.Host.Contains(":"))throw new InvalidDataException("旧版格式仅支持 IPv4 地址或主机名。");
            LegacyText(stream,LegacyValue(x.Host)+"|"+x.Port.ToString(CultureInfo.InvariantCulture)+"|"+LegacyValue(x.User)+"|");
            if(password!=null){if(password.Length>256)throw new InvalidDataException("密码过长。");LegacyText(stream,LegacyValue(password));}
            else if(plain!=null&&passEnd>passStart)stream.Write(plain,passStart,passEnd-passStart);
            LegacyText(stream,"|"+LegacyValue(x.Notes));
        }
        internal static ImportResult SaveLegacy(string path,byte[] revision,int index,Entry record,string password,IList<Entry> append){
            var existing=File.Exists(path)?Read(path):null;
            if((existing==null)!=(revision==null)||(existing!=null&&!existing.SequenceEqual(revision)))throw new InvalidDataException("配置已变化，请刷新列表后再保存。");
            if(index<0&&record==null&&(append==null||append.Count==0))throw new InvalidDataException("没有要保存的记录。");
            int start=-1,end=-1,passStart=-1,passEnd=-1,tail=-1;ImportResult prior=null;
            if(existing!=null){prior=ParseLegacy(existing,(entry,i,bytes,from,to,p0,p1)=>{if(i==index){start=from;end=to;passStart=p0;passEnd=p1;}tail=to;});if(prior.Skipped>0)throw new InvalidDataException("配置有无法识别的记录，为避免覆盖已停止保存。");}
            if(index>=0&&start<0)throw new InvalidDataException("找不到这条连接，请刷新列表。");
            var plain=existing==null?Encoding.ASCII.GetBytes("#admin:0\r\n#Start:0\r\n#LoadinPass:<>\r\n"):LegacyTransform(existing);
            byte[] output;
            try {
                using(var stream=new MemoryStream()){
                    try {
                        if(index>=0){
                            stream.Write(plain,0,start);
                            if(record!=null){
                                WriteLegacyRow(stream,record,password,plain,passStart,passEnd);
                                if(passEnd<end){int suffix=LegacyDelimiter(plain,passEnd+1,end);if(suffix<end)stream.Write(plain,suffix,end-suffix);}
                            }
                            else{if(end<plain.Length&&plain[end]==13)end++;if(end<plain.Length&&plain[end]==10)end++;}
                            stream.Write(plain,end,plain.Length-end);
                        } else {
                            if(tail<0)tail=0;
                            if(tail<plain.Length&&plain[tail]==13)tail++;
                            if(tail<plain.Length&&plain[tail]==10)tail++;
                            stream.Write(plain,0,tail);
                            if(tail>0&&plain[tail-1]!=10)LegacyText(stream,"\r\n");
                            if(record!=null){WriteLegacyRow(stream,record,password,null,0,0);LegacyText(stream,"\r\n");}
                            if(append!=null)foreach(var item in append){WriteLegacyRow(stream,item,"",null,0,0);LegacyText(stream,"\r\n");}
                            stream.Write(plain,tail,plain.Length-tail);
                        }
                        if(stream.Length>MaxFile)throw new InvalidDataException("配置超过 4 MB。");
                        var clear=stream.ToArray();try{output=LegacyTransform(clear);}finally{Array.Clear(clear,0,clear.Length);}
                    }finally{var buffer=stream.GetBuffer();Array.Clear(buffer,0,buffer.Length);}
                }
            }finally{Array.Clear(plain,0,plain.Length);}
            output=TransferColors(output,prior,colors=>{if(index>=0&&record==null)colors.RemoveAt(index);});
            var result=ParseLegacy(output);result.Revision=output;
            CommitLegacy(path,existing,output);
            return result;
        }
        static readonly byte[] ColorMarker=Encoding.ASCII.GetBytes("#RDLTagColors:v1:");
        internal static readonly string[] TagColors={"indigo","blue","teal","green","orange","pink","gold","deep-indigo","deep-blue","deep-teal","deep-green","deep-orange","deep-pink","deep-gold"};
        static bool IsColorFooter(byte[] bytes,int start,int end){
            if(end-start<ColorMarker.Length)return false;
            for(int i=0;i<ColorMarker.Length;i++)if(bytes[start+i]!=ColorMarker[i])return false;return true;
        }
        static void ReadColorFooter(byte[] bytes,int start,int end,Dictionary<string,string> map){
            if(!IsColorFooter(bytes,start,end))return;
            int from=start+ColorMarker.Length;
            foreach(var pair in Encoding.ASCII.GetString(bytes,from,end-from).Split(',')){
                int sep=pair.IndexOf('=');if(sep<66||sep>70)continue;
                string key=pair.Substring(0,sep),color=pair.Substring(sep+1);
                if(TagColors.Contains(color)&&System.Text.RegularExpressions.Regex.IsMatch(key,@"\A[0-9a-f]{64}:[0-9]{1,5}\z"))map[key]=color;
            }
        }
        static List<string> ColorKeys(IList<Entry> entries){
            var keys=new List<string>(entries.Count);var occurrences=new Dictionary<string,int>(StringComparer.Ordinal);
            using(var sha=SHA256.Create())foreach(var entry in entries){
                var input=Encoding.UTF8.GetBytes(entry.Host.ToLowerInvariant()+"\n"+entry.Port.ToString(CultureInfo.InvariantCulture)+"\n"+entry.User+"\n"+entry.Notes);
                string hash=BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();int ordinal;occurrences.TryGetValue(hash,out ordinal);occurrences[hash]=ordinal+1;keys.Add(hash+":"+ordinal.ToString(CultureInfo.InvariantCulture));
            }return keys;
        }
        static byte[] RewriteColorFooter(byte[] encrypted,IList<Entry> entries){
            var plain=LegacyTransform(encrypted);
            try{using(var stream=new MemoryStream()){
                try{
                    int start=0;
                    for(int i=0;i<=plain.Length;i++){
                        if(i<plain.Length&&plain[i]!=10)continue;int next=i<plain.Length?i+1:i;
                        if(!IsColorFooter(plain,start,i))stream.Write(plain,start,next-start);start=next;
                    }
                    if(entries.Any(x=>x.TagColor!=null)){
                        var keys=ColorKeys(entries);if(stream.Length>0&&stream.GetBuffer()[stream.Length-1]!=10)LegacyText(stream,"\r\n");
                        LegacyText(stream,"#RDLTagColors:v1:"+string.Join(",",keys.Select((k,i)=>entries[i].TagColor==null?null:k+"="+entries[i].TagColor).Where(x=>x!=null))+"\r\n");
                    }
                    if(stream.Length>MaxFile)throw new InvalidDataException("配置超过 4 MB。");
                    var raw=stream.ToArray();try{return LegacyTransform(raw);}finally{Array.Clear(raw,0,raw.Length);}
                }finally{Array.Clear(stream.GetBuffer(),0,stream.Capacity);}
            }}finally{Array.Clear(plain,0,plain.Length);}
        }
        internal static ImportResult SaveTagColor(string path,byte[] revision,int index,string color){
            if(color!=null&&!TagColors.Contains(color))throw new InvalidDataException("未知的标签颜色。");
            var existing=Read(path);if(revision==null||!existing.SequenceEqual(revision))throw new InvalidDataException("配置已改变，请刷新后再修改颜色。");
            var parsed=ParseLegacy(existing);if(parsed.Skipped>0||index<0||index>=parsed.Entries.Count)throw new InvalidDataException("找不到要修改的记录。");
            if(parsed.Entries[index].TagColor==color){parsed.Revision=existing;return parsed;}
            parsed.Entries[index].TagColor=color;var output=RewriteColorFooter(existing,parsed.Entries);
            var result=ParseLegacy(output);result.Revision=output;CommitLegacy(path,existing,output);return result;
        }
        static byte[] TransferColors(byte[] output,ImportResult before,Action<List<string>> change){
            if(before==null||!before.Entries.Any(e=>e.TagColor!=null))return output;
            var colors=before.Entries.Select(e=>e.TagColor).ToList();change(colors);var after=ParseLegacy(output);
            for(int i=0;i<after.Entries.Count;i++)after.Entries[i].TagColor=i<colors.Count?colors[i]:null;
            return RewriteColorFooter(output,after.Entries);
        }
        internal static ImportResult SaveLegacyTheme(string path,byte[] revision,bool dark){
            var existing=File.Exists(path)?Read(path):null;
            if((existing==null)!=(revision==null)||existing!=null&&!existing.SequenceEqual(revision))throw new InvalidDataException("配置已改变，请刷新后再切换主题。");
            if(existing!=null){
                var current=ParseLegacy(existing);
                if(current.Skipped>0)throw new InvalidDataException("配置有无法识别的记录，为避免覆盖已停止保存。");
                if(current.DarkTheme==dark){current.Revision=existing;return current;}
            }else if(dark)return new ImportResult();
            var plain=existing==null?Encoding.ASCII.GetBytes("#admin:0\r\n#Start:0\r\n#LoadinPass:<>\r\n"):LegacyTransform(existing);
            byte[] output;
            try{using(var stream=new MemoryStream()){
                try{
                    int start=0;
                    for(int i=0;i<=plain.Length;i++){
                        if(i<plain.Length&&plain[i]!=10)continue;
                        int limit=i>start&&plain[i-1]==13?i-1:i,next=i<plain.Length?i+1:i;
                        if(!AsciiEquals(plain,start,limit,"#RDLTheme:v1:light"))stream.Write(plain,start,next-start);
                        start=next;
                    }
                    if(!dark){
                        if(stream.Length>0&&stream.GetBuffer()[stream.Length-1]!=10)LegacyText(stream,"\r\n");
                        LegacyText(stream,"#RDLTheme:v1:light\r\n");
                    }
                    if(stream.Length>MaxFile)throw new InvalidDataException("配置超过 4 MB。");
                    var bytes=stream.ToArray();try{output=LegacyTransform(bytes);}finally{Array.Clear(bytes,0,bytes.Length);}
                }finally{Array.Clear(stream.GetBuffer(),0,stream.Capacity);}
            }}finally{Array.Clear(plain,0,plain.Length);}
            var parsed=ParseLegacy(output);parsed.Revision=output;CommitLegacy(path,existing,output);return parsed;
        }
        static void CommitLegacy(string path,byte[] existing,byte[] output){
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllBytes(temp,output);
                if(existing==null)File.Move(temp,path);
                else {
                    if(!Read(path).SequenceEqual(existing))throw new InvalidDataException("另一程序已修改配置，请刷新后再保存。");
                    File.Replace(temp,path,null);
                }
            }finally{if(File.Exists(temp))File.Delete(temp);}

        }
        internal static ImportResult MoveLegacy(string path,byte[] revision,int from,int to){
            if(revision==null)throw new InvalidDataException("配置已改变，请刷新后再排序。");
            var existing=Read(path);
            if(!existing.SequenceEqual(revision))throw new InvalidDataException("配置已改变，请刷新后再排序。");
            var rows=new List<Tuple<int,int>>();
            var before=ParseLegacy(existing,(entry,i,bytes,start,end,p0,p1)=>rows.Add(Tuple.Create(start,end)));
            if(before.Skipped>0||from<0||to<0||from>=rows.Count||to>=rows.Count)throw new InvalidDataException("无法移动此记录，请刷新后重试。");
            if(from==to){before.Revision=existing;return before;}
            var order=new List<Tuple<int,int>>(rows);var source=order[from];order.RemoveAt(from);order.Insert(to,source);
            var plain=LegacyTransform(existing);byte[] output;
            try{
                using(var stream=new MemoryStream(plain.Length)){
                    try{
                        int cursor=0;
                        for(int i=0;i<rows.Count;i++){
                            var slot=rows[i];var data=order[i];stream.Write(plain,cursor,slot.Item1-cursor);
                            stream.Write(plain,data.Item1,data.Item2-data.Item1);cursor=slot.Item2;
                        }
                        stream.Write(plain,cursor,plain.Length-cursor);
                        var clear=stream.ToArray();try{output=LegacyTransform(clear);}finally{Array.Clear(clear,0,clear.Length);}
                    }finally{Array.Clear(stream.GetBuffer(),0,stream.Capacity);}
                }
            }finally{Array.Clear(plain,0,plain.Length);}
            output=TransferColors(output,before,colors=>{var color=colors[from];colors.RemoveAt(from);colors.Insert(to,color);});
            var result=ParseLegacy(output);result.Revision=output;CommitLegacy(path,existing,output);return result;
        }
        internal static ImportResult SaveLegacyNote(string path,byte[] revision,int index,string note){
            if(revision==null)throw new InvalidDataException("配置已改变，请刷新后再修改备注。");
            var existing=Read(path);
            if(!existing.SequenceEqual(revision))throw new InvalidDataException("配置已改变，请刷新后再修改备注。");
            note=Field(note,300);LegacyValue(note);
            int start=-1,end=-1;bool hasDelimiter=false;
            var before=ParseLegacy(existing,(entry,i,bytes,from,to,p0,p1)=>{
                if(i!=index)return;hasDelimiter=p1<to;start=hasDelimiter?p1+1:p1;end=LegacyDelimiter(bytes,start,to);
            });
            if(before.Skipped>0||start<0)throw new InvalidDataException("无法保存该条备注，请刷新后重试。");
            var plain=LegacyTransform(existing);byte[] output;
            try{
                using(var stream=new MemoryStream()){
                    try{
                        stream.Write(plain,0,start);if(!hasDelimiter)LegacyText(stream,"|");LegacyText(stream,note);stream.Write(plain,end,plain.Length-end);
                        if(stream.Length>MaxFile)throw new InvalidDataException("配置超过 4 MB。");
                        var clear=stream.ToArray();try{output=LegacyTransform(clear);}finally{Array.Clear(clear,0,clear.Length);}
                    }finally{Array.Clear(stream.GetBuffer(),0,stream.Capacity);}
                }
            }finally{Array.Clear(plain,0,plain.Length);}
            output=TransferColors(output,before,colors=>{});
            var result=ParseLegacy(output);result.Revision=output;CommitLegacy(path,existing,output);return result;
        }
        static readonly string[] CsvColumns = { "Name", "Host", "Port", "User", "Group", "Notes", "List" };
        internal static ImportResult ReadCsv(string path) {
            var res = new ImportResult();
            using (var reader = new TextFieldParser(new StringReader(DecodeText(Read(path))))) {
                reader.SetDelimiters(","); reader.HasFieldsEnclosedInQuotes = true;
                var headers = reader.ReadFields(); if (headers == null) throw new InvalidDataException("CSV 缺少表头。");
                var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                var aliases = new[] { "名称", "地址", "端口", "账号", "分组", "备注", "列表" };
                for (int i = 0; i < headers.Length; i++) {
                    string h = headers[i].Trim(); int a = Array.IndexOf(aliases, h); if (a >= 0) h = CsvColumns[a];
                    if (!map.ContainsKey(h)) map.Add(h, i);
                }
                if (!map.ContainsKey("Host")) throw new InvalidDataException("CSV 至少需要 Host（地址）列；端口请填在 Port 列。");
                while (!reader.EndOfData) {
                    try {
                        string[] v = reader.ReadFields(); if (v == null) break;
                        Func<string,string> get = k => { int u; string val = map.TryGetValue(k, out u) && u < v.Length ? v[u] : ""; return IsEscapedFormula(val) ? val.Substring(1) : val; };
                        int port = DefaultPort;
                        if (get("Port").Length > 0 && !int.TryParse(get("Port"), NumberStyles.None, CultureInfo.InvariantCulture, out port)) throw new InvalidDataException();
                        res.Entries.Add(Normalize(new Entry { Name=get("Name"), Host=get("Host"), Port=port, User=get("User"), Group=get("Group"), Notes=get("Notes"), List=get("List") }, "CSV 导入"));
                        if (get("Port").Length == 0) res.DefaultPorts++;
                    } catch (InvalidDataException) { res.Skipped++; } catch (MalformedLineException) { res.Skipped++; }
                    if (res.Entries.Count > 10000) throw new InvalidDataException("CSV 记录过多。");
                }
            }
            if (res.Entries.Count == 0) throw new InvalidDataException("CSV 没有可导入的记录。");
            return res;
        }
        static bool IsFormula(string s) { return s.Length > 0 && "=+-@".IndexOf(s[0]) >= 0; }
        static bool IsEscapedFormula(string s) { return s.Length > 1 && s[0] == '\'' && (s[1] == '\'' || IsFormula(s.Substring(1))); }
        static string QuoteCsv(string s) { if (IsFormula(s) || IsEscapedFormula(s)) s = "'" + s; return "\"" + s.Replace("\"", "\"\"") + "\""; }
        internal static void ExportCsv(string path, IEnumerable<Entry> data) {
            var lines = new List<string> { string.Join(",", CsvColumns) };
            foreach (var e in data) lines.Add(string.Join(",", new[] {e.Name,e.Host,e.Port.ToString(CultureInfo.InvariantCulture),e.User,e.Group,e.Notes,e.List}.Select(QuoteCsv)));
            File.WriteAllLines(path, lines, new UTF8Encoding(true));
        }
        internal static void WriteRdp(string path,Entry entry) {
            File.WriteAllLines(path,RdpLines(entry,null,false,false),Encoding.Unicode);
        }
        internal static void WriteSessionRdp(string path,Entry entry,string password,bool small=false,bool localDrives=false) {
            var lines=RdpLines(entry,password,small,localDrives);
            using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var writer=new StreamWriter(file,Encoding.Unicode))foreach(var line in lines)writer.WriteLine(line);
        }
        static List<string> RdpLines(Entry entry,string password,bool small,bool localDrives){
            var e=Normalize(entry,"默认列表");
            bool withPassword=!string.IsNullOrEmpty(password);
            var lines=new List<string> { "full address:s:"+e.Address,"screen mode id:i:"+(small?"1":"2"),"use multimon:i:0","smart sizing:i:0","session bpp:i:32","compression:i:1","displayconnectionbar:i:1","autoreconnection enabled:i:1","allow font smoothing:i:1","videoplaybackmode:i:1","prompt for credentials:i:"+(withPassword?"0":"1"),"enablecredsspsupport:i:1","negotiate security layer:i:1","authentication level:i:2","redirectclipboard:i:1","redirectprinters:i:0","redirectcomports:i:0","redirectsmartcards:i:0","drivestoredirect:s:"+(localDrives?"*":""),"devicestoredirect:s:","gatewayusagemethod:i:0" };
            if(small){lines.Add("desktopwidth:i:800");lines.Add("desktopheight:i:600");}
            if(e.User.Length>0)lines.Add("username:s:"+e.User);
            if(withPassword){
                byte[] clear=Encoding.Unicode.GetBytes(password), blob=null;
                try {blob=ProtectedData.Protect(clear,null,DataProtectionScope.CurrentUser);lines.Add("password 51:b:"+BitConverter.ToString(blob).Replace("-",""));}
                finally {Array.Clear(clear,0,clear.Length);if(blob!=null)Array.Clear(blob,0,blob.Length);}
            }
            return lines;
        }
    }
}
