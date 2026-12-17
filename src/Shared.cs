using System;
using System.IO;
using System.Reflection;

using System.Windows.Media;
using System.Windows.Media.Imaging;

[assembly: AssemblyVersion("1.0.6.0")]
[assembly: AssemblyFileVersion("1.0.6.0")]
[assembly: AssemblyProduct("VioLink")]
[assembly: AssemblyTitle("VioLink · Bluetooth")]

namespace VioLink {
    static class Shared {
        public const string Version = "1.0.6";
        public static readonly string Exe = Assembly.GetExecutingAssembly().Location;
        public static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        public static readonly string Home = Path.Combine(Local,"VioLink");
        public static readonly string Install = Path.Combine(Local,"Programs","VioLink");

        public static Stream Open(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        public static BitmapFrame Icon() {
            using (var s = Open("VioLink.ico")) return BitmapFrame.Create(s,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
        }
        public static SolidColorBrush Brush(string hex) {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b;
        }
        internal static string StartLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"VioLink.lnk");
        public static bool Startup {
            get => File.Exists(StartLink);
            set => WriteShortcut(StartLink,value);
        }
        internal static void RestoreStartup(bool wasActive,string link,string installedApp) {
            if(wasActive && !File.Exists(link))WriteShortcut(link,true,installedApp);
        }
        internal static void WriteShortcut(string path, bool value, string target=null) {
                if(!value) {File.Delete(path);return;}
                target=target??Exe;
                var cls=Type.GetTypeFromProgID("WScript.Shell",true);
                object shell=Activator.CreateInstance(cls);
                try {
                    var link=cls.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
                    try {
                        var type=link.GetType();
                        type.InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{target});
                        type.InvokeMember("Arguments",BindingFlags.SetProperty,null,link,new object[]{"--tray"});
                        type.InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,link,new object[]{Path.GetDirectoryName(target)});
                        type.InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
                    } finally {System.Runtime.InteropServices.Marshal.ReleaseComObject(link);}
                } finally {System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);}
        }
    }
    static class TraceLog {
        public static string Folder = Shared.Home;
        public static void Write(Exception e) {
            try {
                Directory.CreateDirectory(Folder);
                var f=Path.Combine(Folder,"events.log");
                if(File.Exists(f) && new FileInfo(f).Length>128000) File.Delete(f);
                File.AppendAllText(f,DateTime.Now.ToString("s")+" "+e.GetType().Name+" "+e.HResult.ToString("X")+" "+e.TargetSite?.Name+Environment.NewLine);
            } catch {}
        }
    }
}



