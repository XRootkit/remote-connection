using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace RemoteDesktopList {
    internal static class NativeRdp {
        static string SessionFolder { get {return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RemoteDesktopList","Sessions");} }
        internal static void Prune() {
            try {
                string dir=SessionFolder;
                if(!Directory.Exists(dir) || (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return;
                foreach(string path in Directory.EnumerateFiles(dir,"*.rdp")) {
                    if(Regex.IsMatch(Path.GetFileName(path),@"\A[a-f0-9]{32}\.rdp\z")&&File.GetLastWriteTimeUtc(path)<DateTime.UtcNow.AddDays(-1))TryDelete(path);
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal static string Arguments(string path,bool admin,bool small){return "\""+path+"\""+(admin?" /admin":"")+(small?" /w:800 /h:600":" /f");}
        internal static bool Open(Entry entry,string password,bool admin,bool small,bool localDrives){
            string mstsc=Path.Combine(Environment.SystemDirectory,"mstsc.exe");
            if(!File.Exists(mstsc))throw new InvalidDataException("找不到 Windows 远程桌面客户端（mstsc.exe）。");
            string dir=SessionFolder;Directory.CreateDirectory(dir);
            if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException("Invalid session directory");
            Prune();
            string path=Path.Combine(dir,Guid.NewGuid().ToString("N")+".rdp");Process proc=null;bool reused=!string.IsNullOrEmpty(password);
            try {
                try{Config.WriteSessionRdp(path,entry,password,small,localDrives);}
                catch(CryptographicException){reused=false;Config.WriteSessionRdp(path,entry,null,small,localDrives);}
                proc=Process.Start(new ProcessStartInfo{FileName=mstsc,Arguments=Arguments(path,admin,small),UseShellExecute=false});
                if(proc==null)throw new InvalidOperationException();
                var started=proc;started.Exited+=delegate{TryDelete(path);started.Dispose();};started.EnableRaisingEvents=true;return reused;
            }catch{TryDelete(path);if(proc!=null)proc.Dispose();throw;}
        }
        static void TryDelete(string path){try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
}
