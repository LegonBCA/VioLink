using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using static VioLink.Shared;

namespace VioLink {
    partial class Desktop : IDisposable {
        readonly Application app;
        internal readonly Window window;
        internal readonly BluetoothHub hub=new BluetoothHub();
        internal readonly Preferences prefs;
        readonly Dictionary<string,BitmapSource> images=new Dictionary<string,BitmapSource>();
        readonly string artworkDirectory;
        readonly DispatcherTimer timer=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
        readonly DispatcherTimer toastTime=new DispatcherTimer { Interval=TimeSpan.FromSeconds(7) };
        Forms.NotifyIcon tray;
        Forms.ContextMenuStrip menu;
        System.Drawing.Icon icon;
        readonly bool testing;
        bool quitting,scheduled,working,mutating,resumed;
        string selected="",shown="",rows="",page="",busyKey="",busyText="";
        readonly Dictionary<string,bool> previous=new Dictionary<string,bool>();
        readonly HashSet<string> warned=new HashSet<string>();
        readonly Dictionary<string,DateTime> batteryDue=new Dictionary<string,DateTime>();
        readonly HashSet<string> reading=new HashSet<string>();
        DateTime nextPoll;
        static readonly string[] Types={"Mando","Parlante","Audífonos","Mouse","Teclado","Teléfono","Accesorio"};

        [STAThread] public static void Main(string[] args) {
            bool owner;
            using(var gate=new Mutex(true,@"Local\VioLink.Desktop.1",out owner))
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\VioLink.Show.1")) {
                if(!owner){signal.Set();return;}
                try {
                    var application=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
                    using(var desk=new Desktop(application,Home,false)) {
                        var wait=ThreadPool.RegisterWaitForSingleObject(signal,(s,t)=>application.Dispatcher.BeginInvoke(new Action(desk.Show)),null,-1,false);
                        application.DispatcherUnhandledException+=(s,e)=> {
                            TraceLog.Write(e.Exception);
                            desk.Notice("No se pudo completar la acción. Actualiza los dispositivos e inténtalo otra vez.");
                            e.Handled=true;
                        };
                        if(!args.Contains("--tray"))desk.Show();
                        application.Dispatcher.BeginInvoke(new Action(async ()=>await desk.Start()));
                        application.Run();
                        wait.Unregister(null);
                    }
                } catch(Exception ex) {
                    TraceLog.Write(ex);
                    MessageBox.Show("No se pudo iniciar VioLink.\n"+ex.GetBaseException().Message,"VioLink");
                }
            }
        }
        internal Desktop(Application a,string directory,bool test) {
            app=a; testing=test; prefs=new Preferences(directory); selected=prefs.Last;
            artworkDirectory=System.IO.Path.Combine(directory,"images");
            using(var stream=Open("Main.xaml"))window=(Window)XamlReader.Load(stream);
            Native.UseWorkAreaForMaximize(window);
            window.Icon=Icon();
            window.Width=Math.Min(window.Width,SystemParameters.WorkArea.Width);
            window.Height=Math.Min(window.Height,SystemParameters.WorkArea.Height);
            if(SystemParameters.WorkArea.Width<window.MinWidth || SystemParameters.WorkArea.Height<window.MinHeight) {
                window.MinWidth=0;window.MinHeight=0;
                double scale=Math.Min(SystemParameters.WorkArea.Width/870,SystemParameters.WorkArea.Height/580);
                N<Grid>("root").LayoutTransform=new ScaleTransform(scale,scale);
            }
            Art();
            window.Closing+=(s,e)=> {
                if(!quitting && !testing && prefs.InTray){e.Cancel=true; Hide();}
                else if(!testing) {quitting=true;app.Shutdown();}
            };
            window.StateChanged+=(s,e)=> {
                bool big=window.WindowState==WindowState.Maximized;
                N<Border>("outer").Margin=new Thickness(big?SystemParameters.ResizeFrameVerticalBorderWidth+4:0);
                B("maximize").Content=big?"\uE923":"\uE922";
            };
            N<Border>("header").MouseLeftButtonDown+=(s,e)=> {
                if(e.ClickCount==2)Maximize();
                else if(e.LeftButton==MouseButtonState.Pressed)window.DragMove();
            };
            window.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape) {if(V("toast").IsVisible)Dismiss();else if(page!="")ClosePanel();e.Handled=true;}
                else if(e.Key==Key.F5 && !working && page=="") {_=Start();e.Handled=true;}
                else if(e.Key==Key.N && Keyboard.Modifiers==ModifierKeys.Control && B("add").IsEnabled && page==""){Discover();e.Handled=true;}
            };
            Bind("minimize",()=>window.WindowState=WindowState.Minimized);
            Bind("maximize",Maximize);Bind("close",()=>window.Close());Bind("dismiss",Dismiss);
            Bind("back",ClosePanel);Bind("settings",()=>{if(page=="settings")ClosePanel();else Settings();});
            Bind("refresh",()=>_=Start());Bind("power",Power);Bind("add",Discover);
            Bind("emptyAction",()=>{if(!Available)_=Start();else if(!On)Power();else Discover();});
            Bind("toggle",()=>{if(Current!=null)_=Link(Current,!Current.Connected,false);});
            Bind("star",()=>{if(Current!=null){var f=prefs.For(selected);f.Star=!f.Star;Save();Render();}});
            Bind("more",()=>{if(Current!=null)Options(Current);});
            V("shade").MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource==s) ClosePanel();};
            foreach(var key in new[]{"refresh","settings","star","more","minimize","maximize","close","back","dismiss","power"}) AutomationProperties.SetName(B(key),(string)B(key).ToolTip);
            hub.Changed+=Schedule; hub.Error+=Notice;
            toastTime.Tick+=(s,e)=>Dismiss();timer.Tick+=(s,e)=>Tick();
            if(!testing) {
                Tray();
                Microsoft.Win32.SystemEvents.PowerModeChanged+=PowerChanged;
            }
            Render();
        }
        void PowerChanged(object sender,Microsoft.Win32.PowerModeChangedEventArgs e) {
            if(e.Mode!=Microsoft.Win32.PowerModes.Resume || window.Dispatcher.HasShutdownStarted)return;
            window.Dispatcher.BeginInvoke(new Action(()=>{
                if(quitting)return;
                resumed=true;
                nextPoll=DateTime.UtcNow.AddSeconds(2);
                if(page=="scan")ClosePanel();
            }));
        }
        internal T N<T>(string name) where T:class => (T)window.FindName(name);
        FrameworkElement V(string name)=>N<FrameworkElement>(name);
        internal Button B(string name)=>N<Button>(name);
        TextBlock T(string name)=>N<TextBlock>(name);
        void Bind(string name,Action action){B(name).Click+=(s,e)=>action();}
        void Maximize(){window.WindowState=window.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
        void Show(){window.Show();if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;window.Activate();Schedule();}
        void Hide(){ClosePanel();window.Hide();}
        void Quit(){quitting=true;app.Shutdown();}
        void Save(){if(!prefs.Save())Notice("No se pudieron guardar las preferencias en este perfil.");}
        void Dismiss(){toastTime.Stop();V("toast").Visibility=Visibility.Collapsed;}
        void Notice(string text) {
            if(!window.IsVisible && !testing){Balloon("VioLink",text);return;}
            T("message").Text=text;V("toast").Visibility=Visibility.Visible;toastTime.Stop();toastTime.Start();
        }
        void Balloon(string title,string text){if(tray!=null)tray.ShowBalloonTip(4000,title,text,Forms.ToolTipIcon.Info);}
        void Tray() {
            menu=new Forms.ContextMenuStrip {ShowImageMargin=false};
            using(var st=Open("VioLink.ico"))icon=new System.Drawing.Icon(st,32,32);
            tray=new Forms.NotifyIcon{Text="VioLink · Bluetooth",Icon=icon,ContextMenuStrip=menu,Visible=true};
            tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)Show();};
            menu.Opening+=(s,e)=>{FillTray();e.Cancel=false;};
            menu.Items.Add("VioLink");
        }
        internal void FillTray() {
                if(menu==null)menu=new Forms.ContextMenuStrip {ShowImageMargin=false};
                while(menu.Items.Count>0){var old=menu.Items[0];menu.Items.RemoveAt(0);old.Dispose();}
                menu.Items.Add("Abrir VioLink",null,(a,b)=>Show());
                menu.Items.Add("Añadir dispositivo",null,(a,b)=>{Show();Discover();}).Enabled=On && !working;
                menu.Items.Add(new Forms.ToolStripSeparator());
                foreach(var d in Ordered()) {
                    var item=menu.Items.Add((d.Connected?"Desconectar   ":"Conectar   ")+Label(d).Replace("&","&&"),null,(a,b)=>{_=Link(d,!d.Connected,false);});
                    item.Enabled=On && !working && page=="";
                }
                menu.Items.Add(new Forms.ToolStripSeparator());
                menu.Items.Add("Salir",null,(a,b)=>Quit());
        }
        void Art() {
            var canvas=N<Canvas>("lines");
            var rng=new Random(732);
            for(int i=0;i<116;i++) {
                var radius=rng.NextDouble()*1.9+.45;
                var dot=new Ellipse {Fill=Brush("#EEE0FF"),Opacity=.1+rng.NextDouble()*.42,Width=radius,Height=radius};
                Canvas.SetLeft(dot,rng.Next(820));Canvas.SetTop(dot,rng.Next(9,474));canvas.Children.Add(dot);
            }
            for(int i=0;i<35;i++) {
                double j=i/34.0;
                var fig=new PathFigure{StartPoint=new Point(-5,302+j*127)};
                fig.Segments.Add(new BezierSegment(new Point(255,510-j*70),new Point(499,124+j*390),new Point(827,228+j*178),true));
                var path=new System.Windows.Shapes.Path{Data=new PathGeometry(new[]{fig}),Stroke=Brush("#D6ABFF"),StrokeThickness=i==0?1.5:.8,Opacity=.055+.17*Math.Pow(1-j,4)};
                canvas.Children.Add(path);
            }
        }
        internal bool Fake=false,FakeOn=true;
        bool Available=>Fake || hub.Available;
        bool On=>Fake?FakeOn:hub.On;
        bool Ready=>Fake || hub.Ready;
        Accessory Current {get{Accessory a;return hub.Saved.TryGetValue(selected,out a)?a:null;}}
        string Label(Accessory d){string alias=prefs.For(d.Id).Alias;return alias==""?d.Display:alias;}
        string Kind(Accessory d)=>ArtworkKind(d,prefs.For(d.Id).Art);
        static string Symbol(string kind) {
            switch(kind) {
                case "Mando":return "\uE7FC"; case "Parlante":return "\uE7F5";
                case "Audífonos":return "\uE7F6"; case "Mouse":return "\uE962";
                case "Teclado":return "\uE765"; case "Teléfono":return "\uE8EA";default:return "\uE702";
            }
        }
        IEnumerable<Accessory> Ordered()=>hub.Saved.Values.OrderByDescending(d=>prefs.For(d.Id).Star).ThenBy(d=>Label(d),StringComparer.CurrentCultureIgnoreCase);
        void Schedule() {
            if(scheduled || quitting)return;scheduled=true;
            window.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{scheduled=false;if(!quitting) Render();}));
        }
        static Visibility Vis(bool v)=>v?Visibility.Visible:Visibility.Collapsed;
        static TextBlock Text(string value,double size=15,string color="#FFFFFF",bool bold=false) {
            return new TextBlock{Text=value,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Foreground=Brush(color),TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
        }
        internal void Select(string id) {selected=id;prefs.Last=id;Save();Render();}
        Button Row(Accessory d) {
            bool active=d.Id==selected, connected=On && d.Connected;
            var item=new Button {Padding=new Thickness(12,15,10,15),Margin=new Thickness(0,0,0,7),HorizontalContentAlignment=HorizontalAlignment.Stretch,ToolTip=Label(d)};
            if(active){item.Background=new LinearGradientBrush(Color.FromArgb(150,104,56,183),Color.FromArgb(100,84,49,139),0);item.BorderBrush=Brush("#A88AF1");}
            var dock=new DockPanel();
            var art=ImageFor(d);
            if(art!=null){
                var thumb=new Image{Source=art,Width=46,Height=44,Margin=new Thickness(0,0,12,0)};
                RenderOptions.SetBitmapScalingMode(thumb,BitmapScalingMode.HighQuality);dock.Children.Add(thumb);
            } else {
                var sym=Text(Symbol(Kind(d)),27,"#E0C9FF");sym.Width=46;sym.Margin=new Thickness(0,0,12,0);sym.TextAlignment=TextAlignment.Center;sym.FontFamily=new FontFamily("Segoe MDL2 Assets");dock.Children.Add(sym);
            }
            if(prefs.For(d.Id).Star) {
                var fav=Text("\uE735",13,"#E6C6FF");fav.FontFamily=new FontFamily("Segoe MDL2 Assets");fav.Margin=new Thickness(5,0,0,0);DockPanel.SetDock(fav,Dock.Right);dock.Children.Add(fav);
            }
            var col=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            col.Children.Add(Text(Label(d),15,"#FFFFFF",true));
            var state=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(0,5,0,0)};
            state.Children.Add(new Ellipse{Width=7,Height=7,Fill=Brush(connected?"#68EDC0":"#A99CBE"),Margin=new Thickness(0,2,7,0)});
            state.Children.Add(Text(connected?"Conectado":"Desconectado",13,"#D5C9E9"));
            col.Children.Add(state);dock.Children.Add(col);item.Content=dock;
            AutomationProperties.SetName(item,Label(d)+(connected?", conectado":", desconectado"));
            item.Click+=(s,e)=>Select(d.Id);return item;
        }
        internal void Render() {
            var all=Ordered().ToArray();
            if(Current==null && all.Length>0)selected=all.Any(x=>x.Id==prefs.Last)?prefs.Last:all[0].Id;
            var a=Current;
            var on=On;var ready=Ready;
            var live=all.Count(x=>x.Connected && on);
            string signature=on+"/"+selected+"|"+string.Join("|",all.Select(x=>x.Id+Label(x)+Kind(x)+ArtKey(x)+x.Connected+prefs.For(x.Id).Star));
            if(signature!=rows) {
                rows=signature;var list=N<StackPanel>("devices");list.Children.Clear();
                foreach(var item in all)list.Children.Add(Row(item));
            }
            T("counter").Text=!ready?"Leyendo dispositivos…":all.Length+" "+(all.Length==1?"vinculado":"vinculados")+"   ·   "+live+" "+(live==1?"conectado":"conectados");
            N<Border>("radioTrack").Background=Brush(on?"#995BFF":"#5D526F");
            V("radioPin").HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left;
            B("power").IsEnabled=ready && Available && !working && page=="";
            B("power").ToolTip=on?"Desactivar Bluetooth del PC":"Activar Bluetooth del PC";
            AutomationProperties.SetName(B("power"),(string)B("power").ToolTip);
            B("add").IsEnabled=ready && on && !working; B("refresh").IsEnabled=!working; B("settings").IsEnabled=!working;
            var valid=ready && on && a!=null;
            V("empty").Visibility=Vis(!valid);V("details").Visibility=Vis(valid);
            if(!valid) {
                T("emptyTitle").Text=!ready?"Preparando Bluetooth":!Available?"Sin adaptador Bluetooth":!on?"Bluetooth desactivado":"Añade tu primer dispositivo";
                T("emptyInfo").Text=!ready?"Consultando los dispositivos de este PC.":!Available?"Conecta el adaptador y vuelve a intentarlo.":!on?"Activa el Bluetooth del PC para usar tus dispositivos.":"Pon tu mando, parlante o audífonos en modo de emparejamiento.";
                B("emptyAction").Content=!Available?"Volver a intentar":!on?"Activar Bluetooth":"Buscar dispositivos";
                B("emptyAction").Visibility=Vis(ready);B("emptyAction").IsEnabled=!working;
            } else {
                var kind=Kind(a);var fav=prefs.For(a.Id);
                T("title").Text=Label(a);T("title").ToolTip=a.Display;
                var key=ArtKey(a);
                T("categoryIcon").Text=Symbol(kind);
                T("category").Text=kind=="Mando" && key!="neutral" && ControllerModels.Names.ContainsKey(key)
                    ? "Mando   ·   "+ControllerModels.Names[key] : kind;
                B("star").Content=fav.Star?"\uE735":"\uE734";
                B("star").ToolTip=fav.Star?"Quitar de favoritos":"Añadir a favoritos";
                AutomationProperties.SetName(B("star"),(string)B("star").ToolTip);
                var hero=N<Image>("hero");
                var visual=a.Id+"|"+kind+"|"+key;
                if(shown!=visual) {
                    shown=visual;hero.Source=ImageFor(a);
                    AutomationProperties.SetName(hero,T("category").Text);
                    T("symbol").Text=hero.Source==null?Symbol(kind):"";
                    if(!testing && SystemParameters.ClientAreaAnimation) {
                        hero.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.15,1,TimeSpan.FromMilliseconds(280)));
                        hero.RenderTransform=new TranslateTransform();
                        hero.RenderTransform.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(13,0,TimeSpan.FromMilliseconds(275)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
                    }
                }
                var going=working && a.Id==busyKey;
                T("linkStatus").Text=going?busyText:a.Connected?"Conectado":"Desconectado";
                T("protocol").Text="   ·   "+a.Protocol;
                T("battery").Text=a.Connected && a.Battery.HasValue?"   ·   "+(a.IsDualSense && a.Battery<100?"≈ ":"")+a.Battery+(a.Charging?" % · Cargando":" % de batería"):!a.Connected && a.LastBattery.HasValue?"   ·   "+a.LastBattery+" % (última lectura)":"";
                N<Ellipse>("led").Fill=Brush(going?"#F0CBFF":a.Connected?"#65E8BF":"#C6B7DB");
                N<Border>("switchTrack").Background=Brush(a.Connected?"#9A58FF":"#615278");
                var knob=V("knob");
                double dest=a.Connected?33:5;
                if(knob.Margin.Left!=dest) {
                    var old=knob.Margin;knob.Margin=new Thickness(dest,0,0,0);
                    if(!testing && SystemParameters.ClientAreaAnimation)knob.BeginAnimation(FrameworkElement.MarginProperty,new ThicknessAnimation(old,knob.Margin,TimeSpan.FromMilliseconds(155)){FillBehavior=FillBehavior.Stop});
                }
                B("toggle").IsEnabled=B("more").IsEnabled=!working;
                bool xbox=kind=="Mando" && a.Name.IndexOf("Xbox",StringComparison.OrdinalIgnoreCase)>=0;
                T("hint").Text=going?(xbox && !a.Connected?"Pulsa el botón Xbox si el mando está apagado.":"Esperando la confirmación de Windows…"):
                    a.Connected?(a.Le && !Native.HasLeDisconnect?"La desconexión depende del controlador de Windows.":"Desconectar sin perder la vinculación"):
                    xbox?"Pulsa el botón Xbox para encender el mando.":kind=="Mando"?"Enciende el mando y activa el interruptor.":"Enciende el dispositivo para conectarlo.";
                AutomationProperties.SetName(B("toggle"),(a.Connected?"Desconectar ":"Conectar ")+Label(a));
            }
            if(page=="scan")RenderScan();
        }
        public void Dispose() {
            CancelPair();
            if(!testing)Microsoft.Win32.SystemEvents.PowerModeChanged-=PowerChanged;
            quitting=true;timer.Stop();toastTime.Stop();hub.Dispose();
            if(tray!=null){tray.Visible=false;tray.Dispose();icon.Dispose();} if(menu!=null)menu.Dispose();
        }
    }
}





