using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Threading.Tasks;

namespace VioLink {
    static class ControllerCheck {
        [STAThread] public static int Main(string[] args) {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            int code=1;
            TraceLog.Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"checks");
            app.Dispatcher.BeginInvoke(new Action(async ()=>{
                using(var hub=new BluetoothHub()) {
                    try {
                        await hub.Start();
                        await Task.Delay(700);
                        var a=hub.Saved.Values.SingleOrDefault(d=>d.Name=="Xbox Wireless Controller" && d.Le);
                        if(a==null || !hub.On)throw new Exception("Falta un mando Xbox LE único o el adaptador.");
                        var id=a.Id;
                        Console.WriteLine("Connected at start: "+a.Connected);
                        if(a.Connected)Console.WriteLine("Battery: "+await hub.Battery(a));
                        if(args.Contains("--cycle-xbox") && a.Connected) {
                            Console.WriteLine("Disconnect request...");
                            bool down=await hub.Link(a,false);
                            Console.WriteLine("Confirmed offline: "+down);
                            if(!down) {code=2;return;}
                            await Task.Delay(800);
                        }
                        if(args.Contains("--cycle-xbox") || args.Contains("--connect-xbox")) {
                            if(hub.Saved.ContainsKey(id) && !hub.Saved[id].Connected) {
                                Console.WriteLine("Reconnect request...");
                                bool up=await hub.Link(hub.Saved[id],true);
                                Console.WriteLine("Confirmed online: "+up);
                            }
                        }
                        await Task.Delay(1400);await hub.Refresh();
                        Console.WriteLine("Paired: "+hub.Saved.ContainsKey(id)+"; connected: "+(hub.Saved.ContainsKey(id) && hub.Saved[id].Connected));
                        if(hub.Saved.ContainsKey(id) && hub.Saved[id].Connected)code=0;
                    } catch(Exception e) {Console.WriteLine(e.Message);}
                    finally {app.Shutdown();}
                }
            }));
            app.Run();return code;
        }
    }
}
