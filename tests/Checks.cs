using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Collections.Generic;
using System.Threading;
using PairKind=Windows.Devices.Enumeration.DevicePairingKinds;
using PairStatus=Windows.Devices.Enumeration.DevicePairingResultStatus;

namespace VioLink {
    static class Checks {
        static int code=1;
        static string folder;
        static int total;
        static void Check(bool ok,string name) {
            if(!ok)throw new Exception("Failed: "+name);
            Console.WriteLine("PASS "+name);total++;
        }
        internal static void Capture(Window w,string name) {
            w.UpdateLayout();
            var bmp=new RenderTargetBitmap((int)w.ActualWidth,(int)w.ActualHeight,96,96,PixelFormats.Pbgra32);
            bmp.Render(w);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using(var s=File.Create(Path.Combine(folder,name+".png")))png.Save(s);
        }
        static void Click(Button b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
        static void CheckControllers(Desktop desk,string dir) {
            Check(ControllerModels.Hardware(@"HID\VID_057E&PID_2009&REV_0001")=="switch-pro" &&
                  ControllerModels.Hardware(@"BTHENUM\{00001124}_VID&0002057e_PID&2009\1")=="switch-pro","Switch Pro HID and Bluetooth IDs");
            Check(ControllerModels.Hardware(@"HID\VID_054C&PID_09CC")=="dualshock4" &&
                  ControllerModels.Hardware(@"HID\VID&0002054c_PID&0ce6")=="dualsense","PlayStation generation by product ID");
            Check(ControllerModels.Hardware(@"HID\VID_045E&PID_0B13")=="xbox" &&
                  ControllerModels.Hardware(@"HID\VID_1111&PID_0B13")==null,"verify vendor before assigning Xbox");
            Check(ControllerModels.ByName("Pro Controller")=="switch-pro" && ControllerModels.ByName("Nintendo Switch Pro Controller")=="switch-pro" &&
                  ControllerModels.ByName("Mando Pro de Switch")=="switch-pro","recognize Switch Pro names");
            Check(ControllerModels.ByName("Joy-Con (L)")=="joycon-l" && ControllerModels.ByName("Joy-Con (R)")=="joycon-r","left and right Joy-Con");
            Check(ControllerModels.ByName("DualSense Wireless Controller")=="dualsense" && ControllerModels.ByName("DUALSHOCK®4 Wireless Controller")=="dualshock4","PlayStation family names");
            Check(Accessory.Identify("Xbox Wireless Headset",0,4,6)=="Audífonos","Xbox headset is not a controller");
            Check(Accessory.Identify("JoyCon (R)",0,0,0)=="Mando" && Accessory.Identify("Switch Pro",0,0,0)=="Mando","recognize controller without class data");
            var pro=new Accessory{Id="switch1",Name="Pro Controller",Kind="Mando",Connected=true};
            var xbox=new Accessory{Id="xbox1",Name="Xbox Wireless Controller",Kind="Mando",Le=true};
            var sony=new Accessory{Id="sony1",Name="Wireless Controller",Kind="Mando",ControllerModel="dualsense"};
            var pad=new Accessory{Id="other1",Name="Wireless Controller",Kind="Mando"};
            Check(Desktop.ResolveArt(pro,"Mando")=="switch-pro" && Desktop.ResolveArt(pro,"")=="switch-pro","legacy controller preference uses model detection");
            Check(Desktop.ResolveArt(pad,"")=="neutral" && Desktop.ResolveArt(sony,"")=="dualsense","ambiguous name uses ID or unbranded fallback");
            Check(Desktop.ResolveArt(sony,"dualshock4")=="dualshock4" && Desktop.ResolveArt(sony,"photo-../outside.png")=="dualsense","explicit override and invalid path handling");
            var pictures=ControllerModels.Names.Keys.Select(desk.Picture).ToArray();
            Check(pictures.All(p=>p!=null && p.IsFrozen && p.PixelWidth>=500) && pictures.Distinct().Count()==pictures.Length,"distinct embedded pictures for all controller choices");
            Check(desk.Picture("joycon-l").PixelWidth*2==desk.Picture("joycon").PixelWidth,"Joy-Con image regions");
            var w=desk.window;w.Width=1120;w.Height=710;
            desk.hub.Saved.Clear();
            desk.hub.Nearby.Clear();
            desk.hub.Nearby[pro.Id]=pro;desk.Discover();
            var result=desk.N<StackPanel>("form").Children.OfType<StackPanel>().Single().Children.OfType<Button>().Single();
            Check(((DockPanel)result.Content).Children.OfType<Image>().Single().Source==desk.Picture("switch-pro"),"Switch Pro scan result thumbnail");
            desk.ClosePanel();desk.hub.Nearby.Clear();
            foreach(var d in new[]{pro,xbox,sony})desk.hub.Saved.Add(d.Id,d);
            desk.Select(pro.Id);Capture(w,"switch-pro");
            var hero=desk.N<Image>("hero");
            Check(hero.Source==desk.Picture("switch-pro") && desk.N<TextBlock>("category").Text.Contains("Switch Pro"),"Switch Pro hero and model label");
            ImageSource Thumb(Accessory device) {
                var alias=desk.prefs.For(device.Id).Alias;
                var row=desk.N<StackPanel>("devices").Children.OfType<Button>().Single(b=>(string)b.ToolTip==(alias==""?device.Display:alias));
                return ((DockPanel)row.Content).Children.OfType<Image>().Single().Source;
            }
            Check(Thumb(xbox)==desk.Picture("xbox") && Thumb(pro)==hero.Source && Thumb(sony)==desk.Picture("dualsense"),"correct thumbnails in mixed device list");
            desk.Select(xbox.Id);Check(hero.Source==Thumb(xbox),"select Xbox");
            desk.Select(sony.Id);
            Check(hero.Source==desk.Picture("dualsense"),"ambiguous Wireless Controller displayed by hardware ID");
            var packet=new byte[78];packet[0]=0x31;packet[54]=7;
            Check(DualSenseCharge.Parse(packet,78).Percent==75 && !DualSenseCharge.Parse(packet,78).Charging,"DualSense discharge midpoint");
            packet[54]=0x17;
            var charge=DualSenseCharge.Parse(packet,78);
            Check(charge.Percent==75 && charge.Charging,"DualSense charging");
            sony.Connected=true;sony.Charging=true;sony.Battery=charge.Percent;desk.Render();
            Check(desk.N<TextBlock>("battery").Text.Contains("75 % · Cargando"),"charge beside connection");
            Capture(w,"dualsense-battery");
            sony.Connected=false;sony.Battery=null;sony.Charging=false;desk.Render();
            Check(!desk.N<TextBlock>("battery").Text.Contains("Cargando"),"clear charge on disconnect");
            packet[54]=0x20;
            Check(DualSenseCharge.Parse(packet,78).Percent==100,"full battery");
            packet[54]=0xA0;
            Check(DualSenseCharge.Parse(packet,78)==null,"temperature fault not empty battery");
            packet[54]=0x03;
            Check(DualSenseCharge.Parse(packet,40)==null,"ignore truncated packets");
            packet[0]=1;
            Check(DualSenseCharge.Parse(packet,78)==null,"ignore basic reports");
            desk.prefs.For(sony.Id).Enhanced=false;desk.prefs.Save();
            Check(!new Preferences(dir).For(sony.Id).Enhanced,"persist extended report setting");
            sony.ControllerModel="dualshock4";desk.Render();
            Check(hero.Source==desk.Picture("dualshock4") && Thumb(sony)==hero.Source,"refresh image after delayed hardware identification");
            desk.Select(pro.Id);
            var form=desk.N<StackPanel>("form");
            UniformGrid Gallery() {
                Click(desk.B("more"));
                var holder=form.Children.OfType<StackPanel>().Single();
                Click(holder.Children.OfType<Button>().Single());
                return holder.Children.OfType<UniformGrid>().Single();
            }
            var gallery=Gallery();
            Check(gallery.IsVisible && gallery.Children.Count>=10,"open artwork gallery");
            Capture(w,"controller-gallery");
            Click(gallery.Children.OfType<Button>().Single(b=>(string)b.Tag=="dualshock4"));
            desk.ClosePanel();desk.Render();
            Check(hero.Source==desk.Picture("switch-pro"),"dismiss gallery without saving");
            gallery=Gallery();
            Click(gallery.Children.OfType<Button>().Single(b=>(string)b.Tag=="dualsense"));
            Click(form.Children.OfType<Button>().First());
            Check(hero.Source==desk.Picture("dualsense") && Thumb(pro)==hero.Source && Thumb(xbox)==desk.Picture("xbox") &&
                new Preferences(dir).For(pro.Id).Art=="dualsense","override persists for only one device");
            gallery=Gallery();Click(gallery.Children.OfType<Button>().Single(b=>(string)b.Tag==""));
            form.Children.OfType<TextBox>().Single().Text="Xbox de prueba";
            Click(form.Children.OfType<Button>().First());
            Check(hero.Source==desk.Picture("switch-pro") && new Preferences(dir).For(pro.Id).Art=="","restore automatic and ignore alias");
            var custom=desk.StorePicture(Desktop.ReadPicture(Path.Combine(folder,"switch-pro.png")));
            desk.prefs.For(pro.Id).Art=custom;desk.prefs.Save();desk.Render();
            var savedPath=Path.Combine(dir,"images",custom+".png");
            Check(File.Exists(savedPath) && Desktop.ReadPicture(savedPath).PixelWidth==1120 &&
                new Preferences(dir).For(pro.Id).Art==custom && hero.Source==Thumb(pro),"local PNG is copied and saved per device");
            var jpeg=new JpegBitmapEncoder();jpeg.Frames.Add(BitmapFrame.Create(desk.Picture("switch-pro")));
            string jpg=Path.Combine(dir,"controller.jpg");
            using(var output=File.Create(jpg))jpeg.Save(output);
            Check(Desktop.ReadPicture(jpg).PixelWidth==1080,"local JPEG import");
            desk.prefs.For(pro.Id).Art="Mouse";desk.Render();
            Check(hero.Source==null && desk.N<TextBlock>("category").Text=="Mouse","manual non-controller categories retain their own icon");
            bool invalid=false;
            try{Desktop.ReadPicture(Path.Combine(dir,"settings.xml"));}catch(Exception){invalid=true;}
            Check(invalid,"reject non-image files");
        }
        static async Task CheckPairing(Desktop desk) {
            var lg=new Accessory {Id="near",Name="LG SJ1(AA)",Address="02:10:20:30:40:AA",CanPair=true,Kind="Parlante"};
            var saved=new Accessory {Id="saved",Name="Otra etiqueta",Address="02-10-20-30-40-aa",Kind="Parlante"};
            var failed=new PairOutcome{Status=PairStatus.Failed};
            var none=CancellationToken.None;
            Check(Accessory.Identify(lg.Name,0,4,6)=="Parlante" && Accessory.IsSj1("LG SJ1 (01)") && !Accessory.IsSj1("LG SJ10"),"LG SJ1 soundbar identification");
            Check(!Native.TryAddress("00:00:00:00:00:00",out _) && !Native.TryAddress("FF:FF:FF:FF:FF:FF",out _),"reject non-device addresses");
            Check(Native.PairWithWizard(IntPtr.Zero,lg.Address)==87,"no pairing wizard without window");
            Check(BluetoothHub.WizardResult(1223)==PairStatus.PairingCanceled && BluetoothHub.WizardResult(259)==PairStatus.AlreadyPaired,"native pairing cancellation and existing bond");
            Check(failed.CanUseWizard(lg) && !failed.CanUseWizard(new Accessory{Address=lg.Address,Le=true}) &&
                !failed.CanUseWizard(new Accessory()) && !new PairOutcome{Status=PairStatus.AccessDenied}.CanUseWizard(lg),"wizard restricted to eligible classic requests");
            using(var h=new BluetoothHub()) {
                h.Saved[saved.Id]=saved;
                Check(h.FindSaved(lg)==saved,"recover paired speaker after id and formatting changes");
                saved.Name=lg.Name;
                Check(h.FindSaved(new Accessory{Id="other",Name=lg.Name,Address="02:10:20:30:40:BB"})==null,"no match by model name");
                Check(h.FindSaved(new Accessory{Id="le",Address=lg.Address,Le=true})==null,"do not mix transports");
                var group=saved.Container=Guid.NewGuid();
                Check(h.FindSaved(new Accessory{Id="new",Container=group})==saved,"unique device container");
                Check(h.FindSaved(new Accessory{Id="new",Container=group,Address="02:10:20:30:40:BB"})==null,"ignore container with conflicting address");
                h.Saved["second"]=new Accessory{Id="second",Container=group,Address="02:10:20:30:40:BB"};
                Check(h.FindSaved(new Accessory{Id="new",Container=group})==null,"reject ambiguous matches");
                h.Saved.Remove("second");
                int sent=0,updates=0;
                Task<PairStatus> Send(){sent++;return Task.FromResult(PairStatus.Failed);}
                Task Refresh(){if(++updates==3)h.Saved[saved.Id]=saved;return Task.CompletedTask;}
                var existing=await BluetoothHub.PairAndCheck(()=>h.FindSaved(lg),()=>Task.CompletedTask,Send,none,1);
                Check(existing.Device==saved && sent==0,"already paired never sends another request");
                h.Saved.Clear();
                var late=await BluetoothHub.PairAndCheck(()=>h.FindSaved(lg),Refresh,Send,none,1);
                Check(late.Device==saved && sent==1 && updates==3,"recover delayed Windows confirmation after Failed");
                var missing=await BluetoothHub.PairAndCheck(()=>null,()=>Task.CompletedTask,()=>Task.FromResult(PairStatus.Paired),none,1);
                Check(!missing.Confirmed && !missing.CanUseWizard(lg),"no false success or retry before registration");
                var failure=await BluetoothHub.PairAndCheck(()=>null,()=>Task.CompletedTask,Send,none,1);
                Check(!failure.Confirmed && failure.Message(lg).Contains("parpadee") && !failure.Message(lg).Contains("Failed") && sent==2,"failed pairing gives LG instructions without automatic retry");
                bool aborted=false;
                try{await BluetoothHub.PairAndCheck(()=>null,()=>Task.CompletedTask,Send,new CancellationToken(true),1);}
                catch(OperationCanceledException){aborted=true;}
                Check(aborted && sent==2,"cancelled pairing sends nothing");
            }
            var form=desk.N<StackPanel>("form");
            desk.BeginPairPanel(lg,false);
            var input=desk.PairPrompt(lg,PairKind.ProvidePin,null,none);
            var field=form.Children.OfType<PasswordBox>().Single();
            var confirm=form.Children.OfType<Button>().First();
            Check(!confirm.IsEnabled && !input.IsCompleted,"no empty or automatic PIN");
            field.Password="0042";
            Capture(desk.window,"pair-pin");
            Click(confirm);
            Check(await input=="0042" && field.Password.Length==0,"PIN keeps leading zeros and is cleared on submit");
            var compare=desk.PairPrompt(lg,PairKind.ConfirmPinMatch,"123456",none);
            Check(!compare.IsCompleted && form.Children.OfType<TextBlock>().Any(t=>t.Text=="123456"),"code comparison waits for user");
            Click(form.Children.OfType<Button>().Last());
            Check(await compare==null,"cancelled code comparison is rejected");
            desk.BeginPairPanel(lg,false);
            var confirmMatch=desk.PairPrompt(lg,PairKind.ConfirmPinMatch,"456789",none);
            Click(form.Children.OfType<Button>().First());
            Check(await confirmMatch=="","explicit code confirmation");
            Check(await desk.PairPrompt(lg,PairKind.DisplayPin,"123123",none)=="" &&
                form.Children.OfType<TextBlock>().Any(t=>t.Text=="123123"),"show code for accessory keyboard");
            desk.PairFailure(lg,failed,false);
            Capture(desk.window,"pair-retry");
            Check(form.Children.OfType<Button>().Any(b=>b.Content.ToString()=="Usar asistente de Windows"),"offer system assistant for failed classic pairing");
            desk.PairFailure(lg,failed,true);
            Check(!form.Children.OfType<Button>().Any(b=>b.Content.ToString()=="Usar asistente de Windows"),"no wizard loop");
            desk.ClosePanel();
        }
        [STAThread] public static int Main(string[] args) {
            folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"checks");
            Directory.CreateDirectory(folder);
            var dir=Path.Combine(folder,Guid.NewGuid().ToString("N"));
            TraceLog.Folder=dir;
            var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
            app.Dispatcher.BeginInvoke(new Action(async ()=>{
                try {
                    using(var desk=new Desktop(app,dir,true)){
                        var w=desk.window;
                        w.ShowActivated=false;w.ShowInTaskbar=false;w.WindowStartupLocation=WindowStartupLocation.Manual;
                        w.Left=-18000;w.Top=-16000;w.Show();
                        if(args.Contains("--hardware")) {
                            await desk.hub.Start();await Task.Delay(1500);desk.Render();
                            Check(desk.hub.Ready,"radio enumeration");
                            bool before=desk.hub.On;
                            await desk.hub.CheckAdapter(false);
                            Check(desk.hub.Ready && desk.hub.On==before,"periodic adapter check preserves power");
                            await desk.hub.CheckAdapter(true);
                            Check(desk.hub.Ready && desk.hub.On==before,"refresh after simulated resume");
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            Check(!desk.hub.On || desk.hub.Saved.Count==0 ||
                                (desk.N<Grid>("details").IsVisible && desk.B("toggle").IsEnabled),
                                "accessory switch available after resume");
                            Console.WriteLine("Radio="+desk.hub.On+", paired="+desk.hub.Saved.Count+", connected="+desk.hub.Saved.Values.Count(v=>v.Connected));
                            Capture(w,"local");
                            Console.WriteLine("Battery readings="+desk.hub.Saved.Values.Count(x=>x.LastBattery.HasValue));
                            if(desk.hub.On) {
                                desk.Discover();desk.hub.Scan();await Task.Delay(6500);desk.Render();Check(!desk.N<FrameworkElement>("toast").IsVisible,"live discovery panel");
                                Check(desk.hub.Searching,"classic + LE watchers started");
                                Console.WriteLine("Nearby="+desk.hub.Nearby.Count+"; pairable="+desk.hub.Nearby.Values.Count(x=>x.CanPair));
                                desk.ClosePanel(); Check(!desk.hub.Searching,"scan stopped");
                            }
                            Check(!File.Exists(Path.Combine(dir,"events.log")),"no hardware exceptions");
                        } else {
                            desk.Fake=true;desk.FakeOn=false;desk.Render();
                            Check(!desk.B("add").IsEnabled,"radio off");Capture(w,"off");
                            desk.FakeOn=true;desk.Render();
                            Check(desk.B("add").IsEnabled,"radio on");Capture(w,"empty");
                            var controller=new Accessory{Id="controller",Name="Xbox Wireless Controller",Le=true,Kind="Mando",Battery=85,Connected=true};
                            var speaker=new Accessory{Id="speaker",Name="JBL Flip 6",Kind="Parlante"};
                            var cans=new Accessory{Id="audio",Name="WH-1000XM5",Kind="Audífonos"};
                            var all=new[]{controller,speaker,cans};
                            foreach(var d in all)desk.hub.Saved[d.Id]=d;
                            desk.Select(controller.Id);
                            desk.FillTray();desk.FillTray();Check(true,"build and refresh tray menu");
                            var start=Path.Combine(dir,"VioLink-test.lnk");
                            Shared.WriteShortcut(start,true);Check(File.Exists(start),"create isolated startup shortcut");
                            Shared.WriteShortcut(start,false);Check(!File.Exists(start),"disable isolated startup shortcut");
                            Shared.RestoreStartup(false,start,Shared.Exe);
                            Check(!File.Exists(start),"upgrade leaves startup disabled when not requested");
                            Shared.RestoreStartup(true,start,Shared.Exe);
                            Check(File.Exists(start),"restore startup setting after upgrade");
                            Shared.WriteShortcut(start,false);
                            using(var resource=Shared.Open("Setup.xaml")){
                                var setup=(Window)System.Windows.Markup.XamlReader.Load(resource);
                                setup.WindowStartupLocation=WindowStartupLocation.Manual; setup.Top=-16000;setup.Left=-18000;setup.ShowActivated=false;setup.ShowInTaskbar=false;
                                ((TextBlock)setup.FindName("target")).Text=@"C:\Users\Usuario\AppData\Local\Programs\VioLink";
                                setup.Show();Capture(setup,"install");setup.Close();Check(true,"installer window");
                            }
                            Click(desk.B("star"));
                            Check(desk.prefs.For(controller.Id).Star,"favorite");
                            Check(desk.N<TextBlock>("battery").Text.Contains("85"),"battery rendering");Capture(w,"main");
                            controller.Connected=false;controller.LastBattery=77;desk.Render();
                            Check(desk.N<TextBlock>("battery").Text.Contains("última lectura"),"cached battery marked");
                            controller.Connected=true;
                            desk.Select(speaker.Id);Capture(w,"speaker");
                            Check(desk.N<TextBlock>("battery").Text=="","no stale battery");
                            Click(desk.B("more"));Capture(w,"options");
                            var form=desk.N<StackPanel>("form");
                            form.Children.OfType<TextBox>().Single().Text="Sala";
                            form.Children.OfType<CheckBox>().Single().IsChecked=true;
                            Click(form.Children.OfType<Button>().First());
                            var saved=new Preferences(dir);
                            Check(saved.For(speaker.Id).Alias=="Sala" && saved.For(speaker.Id).Reconnect && saved.For(controller.Id).Star,"preferences persist");
                            var rule=saved.For(speaker.Id);
                            Check(rule.ShouldTry(DateTime.UtcNow,false),"reconnect when available");
                            rule.Paused=true;Check(!rule.ShouldTry(DateTime.UtcNow,false),"manual disconnect pauses reconnect");
                            rule.Paused=false;rule.NextTry=DateTime.UtcNow.AddMinutes(1);
                            Check(!rule.ShouldTry(DateTime.UtcNow,false),"retry cooldown");
                            saved.Forget(speaker.Id);saved.Save();Check(new Preferences(dir).For(speaker.Id).Alias=="","forget preferences");
                            desk.Select(cans.Id);w.Width=865;w.Height=572;Capture(w,"small");
                            Click(desk.B("settings"));Capture(w,"settings");desk.ClosePanel();
                            desk.hub.Nearby["new"]=new Accessory{Id="new",Name="JBL Go",CanPair=true,Kind="Parlante"};
                            Click(desk.B("add"));Capture(w,"scan");Check(!desk.N<FrameworkElement>("toast").IsVisible && !File.Exists(Path.Combine(dir,"events.log")),"scan card without address");desk.ClosePanel();
                            Check(Accessory.Identify("X",964,0,0)=="Mando","BLE gamepad");
                            Check(Accessory.Identify("JBL Flip 6",0,4,5)=="Parlante","speaker");
                            Check(Accessory.Identify("AirPods",0,4,6)=="Audífonos","headphones");
                            await CheckPairing(desk);
                            bool state=false;
                            Check(await BluetoothHub.Verify(true,()=>state,()=>{state=true;return Task.CompletedTask;},1),"connect after system confirmation");
                            Check(await BluetoothHub.Verify(false,()=>state,()=>{state=false;return Task.CompletedTask;},1),"disconnect after system confirmation");
                            Check(!await BluetoothHub.Verify(true,()=>false,()=>Task.CompletedTask,1),"no false connection on failure");
                            Check(!await BluetoothHub.Verify(false,()=>null,()=>Task.CompletedTask,1),"missing device not marked disconnected");
                            bool expired=false;
                            try{await BluetoothHub.Within(Task.Delay(100),2);}catch(InvalidOperationException){expired=true;}
                            Check(expired,"bounded request timeout");
                            Check(!Native.Link("invalid",false),"invalid target rejected");
                            Check(Native.Audio(Guid.Empty,true)==0,"empty container rejected");
                            var reconnect=Native.AudioRequest(true);
                            var disconnect=Native.AudioRequest(false);
                            var audioSet=new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D");
                            Check(reconnect.Set==audioSet && reconnect.Id==0 && reconnect.Flags==1 &&
                                System.Runtime.InteropServices.Marshal.SizeOf(reconnect)==24,"audio reconnect uses ONESHOT GET");
                            Check(disconnect.Set==audioSet && disconnect.Id==1 && disconnect.Flags==1,"audio disconnect uses ONESHOT GET");
                            var recovery=Path.Combine(dir,"recovery");
                            var primary=Path.Combine(recovery,"settings.xml");
                            var sample=new Preferences(recovery){Last="pad",Alerts=true};
                            sample.For("pad").Star=true;
                            sample.For("pad").Alias="Mando de prueba";
                            Check(sample.Save(),"first durable preference save");
                            sample.Last="other";
                            Check(sample.Save() && File.Exists(primary+".bak"),"atomic backup");
                            File.WriteAllText(primary,"<preferences><accessory");
                            var restored=new Preferences(recovery);
                            Check(restored.Recovered && restored.Last=="pad" && restored.Alerts &&
                                restored.For("pad").Alias=="Mando de prueba" && restored.For("pad").Star,"restore a truncated preference file");
                            Check(restored.Save() && !new Preferences(recovery).Recovered,"repair primary preferences");
                            File.Move(primary,primary+".new");
                            Check(new Preferences(recovery).Last=="pad","restore interrupted first write");
                            File.WriteAllText(primary+".new","<preferences tray='false'><accessory key='bad' star='???'/></preferences>");
                            var invalid=new Preferences(recovery);
                            Check(invalid.InTray && invalid.Last=="pad","reject partially invalid settings");
                            CheckControllers(desk,dir);
                        }
                        w.Close();
                    }
                    Console.WriteLine("OK "+total);code=0;
                } catch(Exception ex){Console.Error.WriteLine(ex);}
                finally {app.Shutdown();}
            }));
            app.Run();return code;
        }
    }
}




