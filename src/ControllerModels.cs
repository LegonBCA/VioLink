using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace VioLink {
    static class ControllerModels {
        internal static readonly Dictionary<string,string> Names=new Dictionary<string,string> {
            {"switch-pro","Switch Pro"}, {"xbox","Xbox"}, {"dualsense","DualSense"},
            {"dualshock4","DualShock 4"}, {"joycon-l","Joy-Con (L)"}, {"joycon-r","Joy-Con (R)"},
            {"joycon","Joy-Con"}, {"neutral","Mando genérico"}
        };
        // Los nodos HID pueden usar VID_057E&PID_2009 o VID&0002057E_PID&2009.
        static readonly Regex IdPattern=new Regex(@"VID[_&](?:000[12])?([0-9A-F]{4})[_&]PID[_&]([0-9A-F]{4})(?![0-9A-F])",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        internal static string Hardware(string id) {
            var m=IdPattern.Match(id??"");
            if(!m.Success)return null;
            switch((m.Groups[1].Value+m.Groups[2].Value).ToUpperInvariant()) {
                case "057E2009":case "057E2069":return "switch-pro";
                case "057E2006":case "057E2067":return "joycon-l";
                case "057E2007":case "057E2066":return "joycon-r";
                case "057E2008":case "057E2068":case "057E200E":return "joycon";
                case "054C05C4":case "054C09CC":return "dualshock4";
                case "054C0CE6":case "054C0DF2":return "dualsense";
                case "045E02E0":case "045E02FD":case "045E0B05":case "045E0B13":case "045E0B20":case "045E0B22":return "xbox";
                default:return null;
            }
        }
        // Comparar siempre el nombre de Windows, nunca el alias elegido por el usuario.
        internal static string ByName(string name) {
            var n=Regex.Replace((name??"").ToLowerInvariant(),@"[^a-z0-9]+"," ").Trim();
            if(n.Length==0 || n.Contains("headset") || n.Contains("headphones") || n.Contains("auriculares"))return null;
            if(n.Contains("dualsense") || n.Contains("dual sense") || n=="ps5" || n.Contains("ps5 controller"))return "dualsense";
            if(n.Contains("dualshock 4") || n.Contains("dualshock4") || n.Contains("dual shock 4") || n=="ds4" || n=="ps4" || n.Contains("ps4 controller"))return "dualshock4";
            if(n.Contains("joy con") || n.Contains("joycon")) {
                if(Regex.IsMatch(n,@"\b(l|left|izquierdo|izq)\b") || n.EndsWith("joyconl"))return "joycon-l";
                if(Regex.IsMatch(n,@"\b(r|right|derecho|der)\b") || n.EndsWith("joyconr"))return "joycon-r";
                return "joycon";
            }
            if(n.Contains("xbox") || n.StartsWith("x box "))return "xbox";
            if(n=="pro controller" || n=="procontroller" || n=="nintendo pro controller" || n=="switch controller" ||
                n=="pro controller nintendo" || n=="pro controller ns" || n=="ns pro" ||
                n=="pro controller bluetooth" || n=="ns pro controller" || n=="nintendo switch pro" ||
                n.StartsWith("switch pro ") || n=="switch pro" || (n.Contains("switch") && Regex.IsMatch(n,@"\bpro\b")))return "switch-pro";
            return null;
        }
    }
}
