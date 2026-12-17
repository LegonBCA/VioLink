using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;

namespace VioLink {
    sealed class Favorite {
        public string Alias = "", Art = "";
        public bool Star, Reconnect, Enhanced=true;
        public bool Paused=false;
        public DateTime NextTry=DateTime.MinValue;
        public bool ShouldTry(DateTime now, bool online) => Reconnect && !online && !Paused && NextTry <= now;
    }

    sealed class Preferences {
        public bool InTray = true, Battery = true, Alerts = false;
        public string Last = "";
        readonly Dictionary<string, Favorite> entries = new Dictionary<string, Favorite>();
        readonly string file;
        public bool Recovered { get; private set; }
        public Preferences(string directory) {
            file = Path.Combine(directory,"settings.xml");
            foreach (var path in new[]{file,file+".new",file+".bak"}) {
                if (!File.Exists(path)) continue;
                try {
                    Load(path);
                    Recovered = path!=file;
                    return;
                } catch (Exception ex) { TraceLog.Write(ex); }
            }
        }

        void Load(string path) {
                var root = XDocument.Load(path).Root;
                if (root == null || root.Name!="preferences") throw new InvalidDataException();
                var tray = (bool?)root.Attribute("tray") ?? true;
                var battery = (bool?)root.Attribute("battery") ?? true;
                var alerts = (bool?)root.Attribute("alerts") ?? false;
                var last = (string)root.Attribute("last") ?? "";
                var loaded = new Dictionary<string, Favorite>();
                foreach (var e in root.Elements("accessory")) {
                    var key = (string)e.Attribute("key");
                    if (string.IsNullOrEmpty(key)) continue;
                    loaded[key] = new Favorite {
                        Alias = (string)e.Attribute("alias") ?? "",
                        Art = (string)e.Attribute("art") ?? "",
                        Star = (bool?)e.Attribute("star") ?? false,
                        Enhanced = (bool?)e.Attribute("enhanced") ?? true,
                        Reconnect = (bool?)e.Attribute("reconnect") ?? false
                    };
                }
                InTray=tray; Battery=battery; Alerts=alerts; Last=last;
                foreach(var pair in loaded) entries[pair.Key]=pair.Value;
        }
        public Favorite For(string id) {
            Favorite f;
            if (!entries.TryGetValue(id,out f)) entries[id] = f = new Favorite();
            return f;
        }
        public void Forget(string key) { entries.Remove(key); if(Last==key) Last=""; }
        public bool Save() {
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                var root = new XElement("preferences",new XAttribute("tray",InTray),new XAttribute("battery",Battery),
                    new XAttribute("alerts",Alerts),new XAttribute("last",Last));
                foreach(var pair in entries) {
                    var f=pair.Value;
                    if(!f.Star && !f.Reconnect && f.Enhanced && f.Alias=="" && f.Art=="") continue;
                    root.Add(new XElement("accessory",new XAttribute("key",pair.Key),new XAttribute("alias",f.Alias),
                        new XAttribute("art",f.Art),new XAttribute("star",f.Star),new XAttribute("enhanced",f.Enhanced),new XAttribute("reconnect",f.Reconnect)));
                }
                using(var stream=new FileStream(file+".new",FileMode.Create,FileAccess.Write,FileShare.None)) {
                    new XDocument(root).Save(stream);
                    stream.Flush(true);
                }
                if (File.Exists(file)) File.Replace(file+".new",file,Recovered?null:file+".bak");
                else File.Move(file+".new",file);
                Recovered=false;
                return true;
            } catch (Exception ex) {TraceLog.Write(ex); return false;}
        }
    }
}

