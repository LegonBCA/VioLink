using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static VioLink.Shared;

namespace VioLink {
    partial class Desktop {
        internal async Task Start() {
            if(working || testing)return;
            working=true; Dismiss();Render();timer.Start();
            try { await hub.Start(); nextPoll=DateTime.UtcNow.AddSeconds(Available?25:5); }
            catch(Exception ex){TraceLog.Write(ex);Notice("No pudimos consultar Bluetooth. Comprueba el adaptador e intenta actualizar.");}
            finally {working=false;Render();}
        }

        async Task Run(Func<Task> body,string key="",string description="",bool silent=false) {
            if(working)return;
            working=true;busyKey=key;busyText=description;
            if(!silent)Dismiss();
            Render();
            try {await body();}
            catch(Exception ex) {
                TraceLog.Write(ex);
                if(!silent)Notice(ex is InvalidOperationException?ex.Message:"Windows no pudo completar la acción. Comprueba el dispositivo y vuelve a intentar. ("+ex.HResult.ToString("X")+")");
            } finally {working=false;busyKey="";busyText="";if(!quitting) Render();}
        }
        void Power() {
            if(working || testing)return;
            bool desired=!On;
            if(!desired && !Confirm("¿Desactivar Bluetooth en el PC?","Se desconectarán todos los accesorios Bluetooth, incluidos teclados y mouse. Se conservarán las vinculaciones."))return;
            _=Run(async ()=>{await hub.SetPower(desired); await hub.Start();});
        }
        bool Confirm(string question,string info)=>MessageBox.Show(window,question+"\n\n"+info,"VioLink",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
        async Task Link(Accessory a,bool desired,bool auto) {
            if(working || !On || testing || !hub.Saved.ContainsKey(a.Id))return;
            if(!auto && !desired && (a.Kind=="Mouse" || a.Kind=="Teclado") &&
                !Confirm("¿Desconectar "+Label(a)+"?","Asegúrate de tener otra forma de controlar el PC."))return;
            var f=prefs.For(a.Id);
            f.Paused=!desired; f.NextTry=DateTime.UtcNow.AddSeconds(70);
            await Run(async ()=>{
                bool done=await hub.Link(a,desired);
                if(done && !desired && a.Kind=="Mando" && a.Name.IndexOf("Xbox",StringComparison.OrdinalIgnoreCase)>=0)
                    Notice("Mando desconectado. Para volver a usarlo, pulsa el botón Xbox.");
                if(!done && !auto) {
                    string hint=desired?(a.Kind=="Mando"?"Enciende el mando con su botón central y vuelve a intentarlo.":"Enciéndelo, acércalo y revisa si está conectado a otro equipo."):
                        "Windows o el dispositivo mantienen el enlace. Cierra las apps que lo usan o apágalo desde su botón.";
                    Notice((desired?"No se confirmó la conexión. ":"Sigue conectado. ")+hint);
                } else if(done && !auto && !window.IsVisible && (desired || a.Kind!="Mando"))Balloon(Label(a),desired?"Conectado":"Desconectado");
            },a.Id,desired?"Conectando…":"Desconectando…",auto);
        }
        async Task ReadBattery(Accessory d) {
            if(!reading.Add(d.Id))return;
            int version=d.ConnectionVersion;
            batteryDue[d.Id]=DateTime.UtcNow.AddSeconds(d.IsDualSense?30:120);
            try {
                if(d.IsDualSense) {
                    var container=d.Container;
                    bool enhanced=prefs.For(d.Id).Enhanced;
                    var charge=await Task.Run(()=>DualSenseCharge.Read(container,enhanced));
                    if(quitting || !d.Connected || !On || version!=d.ConnectionVersion || container!=d.Container)return;
                    d.Charging=charge!=null && charge.Charging;
                    d.Battery=charge?.Percent;
                    Schedule();
                    if(charge!=null)return;
                }
                var value=await hub.Battery(d);
                if(!quitting && d.Connected && On && version==d.ConnectionVersion && value.HasValue){d.Battery=value;Schedule();}
            } catch(Exception ex) {TraceLog.Write(ex);}
            finally{reading.Remove(d.Id);}
        }
        void Tick() {
            if(quitting || testing)return;
            var now=DateTime.UtcNow;
            if(page=="scan" && !working) RenderScan();
            if(!Ready || working || mutating)return;
            if(now>=nextPoll && page=="") {_=Poll();return;}
            if(resumed)return;
            foreach(var d in hub.Saved.Values.ToArray()) {
                bool online=On && d.Connected;
                bool old;
                if(previous.TryGetValue(d.Id,out old) && online!=old && prefs.Alerts)
                    Balloon(Label(d),online?"Conectado":"Desconectado");
                previous[d.Id]=online;
                if(!online){batteryDue.Remove(d.Id);continue;}
                DateTime due;
                if(!batteryDue.TryGetValue(d.Id,out due)||due<now)_=ReadBattery(d);
                if(!d.Battery.HasValue)continue;
                if(d.Battery>25)warned.Remove(d.Id);
                if(prefs.Battery && !d.Charging && d.Battery<=20 && warned.Add(d.Id))Balloon("Batería baja",Label(d)+" · "+d.Battery+" %");
            }
            if(!On || page!="" || !window.IsEnabled)return;
            var next=Ordered().FirstOrDefault(d=>prefs.For(d.Id).ShouldTry(now,d.Connected));
            if(next!=null)_=Link(next,true,true);
        }
        async Task Poll() {
            mutating=true;
            bool retry=false;
            try {
                bool reconnectMonitor=resumed;
                resumed=false;
                await hub.CheckAdapter(reconnectMonitor);
                if(reconnectMonitor)batteryDue.Clear();
            }
            catch(Exception ex){TraceLog.Write(ex);retry=true;}
            finally{nextPoll=DateTime.UtcNow.AddSeconds(retry || !Available?5:30);mutating=false;}
        }
        StackPanel Form=>N<StackPanel>("form");
        void Panel(string id,string title) {
            ClosePanel();page=id;Dismiss();
            V("shade").Visibility=Visibility.Visible;T("sheetTitle").Text=title;
            N<ScrollViewer>("scroll").ScrollToTop();
            var root=N<Grid>("root");
            ((UIElement)root.Children[0]).IsEnabled=false;
            B("power").IsEnabled=false;B("back").Focus();
            if(!testing && SystemParameters.ClientAreaAnimation) {
                var panel=V("sheet");panel.RenderTransform=new TranslateTransform();
                panel.RenderTransform.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(44,0,TimeSpan.FromMilliseconds(210)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
            }
        }
        internal void ClosePanel() {
            CancelPair();
            hub.EndScan();page="";V("shade").Visibility=Visibility.Collapsed;
            ((UIElement)N<Grid>("root").Children[0]).IsEnabled=true;
            Form.Children.Clear();lastScan="";
            B("power").IsEnabled=Ready && Available && !working;
        }
        TextBlock Note(string content,bool heading=false) {
            var t=Text(content,heading?16:14,heading?"#FFFFFF":"#CDC0E0",heading);
            t.TextWrapping=TextWrapping.Wrap;t.Margin=new Thickness(0,heading?16:0,0,10);
            Form.Children.Add(t);return t;
        }
        Button ActionButton(string text,Action onClick,bool primary=false,bool danger=false) {
            var b=new Button {Content=text,Padding=new Thickness(10,11,10,11),Margin=new Thickness(0,7,0,3),
                FontWeight=FontWeights.SemiBold,Background=Brush(primary?"#7741D7":"#3B2B54"),
                Foreground=Brush(danger?"#FFABBA":"#FFFFFF")};
            b.Click+=(s,e)=>onClick();Form.Children.Add(b);return b;
        }
        CheckBox Switch(string label,bool value,Action<bool> update) {
            var c=new CheckBox {IsChecked=value,Content=new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap}};
            AutomationProperties.SetName(c,label);
            c.Click+=(s,e)=>update(c.IsChecked==true);Form.Children.Add(c);return c;
        }
        void Settings() {
            Panel("settings","Ajustes");
            Note("Inicio y ventana",true);
            Switch("Iniciar con Windows",!testing && Startup,v=>{
                try {if(!testing)Startup=v;}
                catch(Exception ex){TraceLog.Write(ex);Settings();Notice("Windows no permitió cambiar el inicio automático.");}
            });
            Switch("Cerrar en la bandeja del sistema",prefs.InTray,v=>{prefs.InTray=v;Save();});
            Note("Desde el icono de la bandeja puedes conectar y desconectar accesorios o salir de VioLink.");
            Note("Notificaciones",true);
            Switch("Cambios de conexión",prefs.Alerts,v=>{prefs.Alerts=v;Save();});
            Switch("Batería baja (20 % o menos)",prefs.Battery,v=>{prefs.Battery=v;Save();});
            Note("El nivel depende de los datos disponibles en cada accesorio.");
            Note("Atajos",true);Note("Ctrl + N    Añadir dispositivo\nF5              Actualizar la lista\nEsc            Cerrar el panel");
            Note("VioLink   ·   "+Shared.Version+"   ·   Windows x64",true);
            Note("Las preferencias se guardan localmente. VioLink no envía datos a Internet.");
            ActionButton("Salir de VioLink",()=>{if(!testing)Quit();});
        }
        internal void Options(Accessory a) {
            Panel("options","Opciones del dispositivo");
            var f=prefs.For(a.Id);
            Note(a.Display);
            Note(a.Protocol+(string.IsNullOrEmpty(a.Address)?"":"   ·   "+a.Address));
            Note("Nombre en VioLink",true);
            var alias=new TextBox{Text=f.Alias,MaxLength=44,FontSize=16,Background=Brush("#140F26"),Foreground=Brush("#FFFFFF"),BorderBrush=Brush("#8A71B2"),CaretBrush=Brush("#FFFFFF"),Padding=new Thickness(12,10,12,10)};
            AutomationProperties.SetName(alias,"Nombre en VioLink");
            Form.Children.Add(alias);Note("Déjalo vacío para usar el nombre de Windows.");
            Note("Imagen del dispositivo",true);
            var saveArt=ArtworkPicker(a,f.Art);
            CheckBox enhanced=null;
            if(a.IsDualSense) {
                enhanced=Switch("Lectura ampliada de batería",f.Enhanced,v=>{});
                Note("Activa los informes completos del DualSense. Si un juego deja de reconocerlo, desactiva esta opción y vuelve a conectar el mando.");
            }
            var reconnect=Switch("Reconectar automáticamente",f.Reconnect,v=>{});
            Note("Reintenta mientras VioLink esté abierto. Si desconectas el accesorio, se pausa hasta que vuelvas a conectarlo o reinicies la app.");
            ActionButton("Guardar cambios",()=>{
                try { f.Art=saveArt(); }
                catch(Exception ex){TraceLog.Write(ex);Notice("No se pudo guardar la imagen. Comprueba el espacio disponible.");return;}
                f.Alias=alias.Text.Trim();
                if(enhanced!=null){f.Enhanced=enhanced.IsChecked==true;batteryDue.Remove(a.Id);}
                if(f.Reconnect!=(reconnect.IsChecked==true))f.Paused=false;
                f.Reconnect=reconnect.IsChecked==true;Save();ClosePanel();Render();
            },true);
            ActionButton("Quitar vinculación",()=>{
                if(testing || working || !Confirm("¿Quitar la vinculación de "+Label(a)+"?","Se eliminará de Windows. Para volver a usarlo tendrás que vincularlo de nuevo."))return;
                ClosePanel();
                _=Run(async ()=>{await hub.Remove(a);prefs.For(a.Id).Paused=true;prefs.For(a.Id).Reconnect=false;prefs.Forget(a.Id);Save();Notice("Vinculación eliminada.");},a.Id,"Quitando…");
            },false,true);
        }
        DateTime scanEnd;
        StackPanel hits;
        TextBlock scanStatus;
        Button retry;
        string lastScan="";
        internal void Discover() {
            if(working || !On)return;
            Panel("scan","Añadir dispositivo");
            Note("Si ya está en Mis dispositivos, usa su interruptor de Conexión. Para añadir uno nuevo, activa el modo de emparejamiento.");
            scanStatus=Note("Buscando…",true);
            hits=new StackPanel();Form.Children.Add(hits);
            retry=ActionButton("Buscar de nuevo",()=>{if(hub.Searching){hub.EndScan();RenderScan();}else Discover();});
            scanEnd=DateTime.UtcNow.AddSeconds(45);
            try { if(!testing)hub.Scan();RenderScan(); }
            catch(Exception ex){TraceLog.Write(ex);hub.EndScan();RenderScan();Notice("No se pudo iniciar la búsqueda. Comprueba el adaptador.");}
        }
        void RenderScan() {
            if(hits==null || page!="scan")return;
            var left=(int)Math.Ceiling((scanEnd-DateTime.UtcNow).TotalSeconds);
            if(left<=0 || !On) hub.EndScan();
            bool active=hub.Searching || (testing && left>0);
            var results=hub.Nearby.Values.Where(v=>hub.FindSaved(v)==null && (v.CanPair || !string.IsNullOrWhiteSpace(v.Name)))
                .OrderByDescending(v=>v.CanPair).ThenBy(v=>v.Display).ToList();
            scanStatus.Text=!On?"Bluetooth desactivado":working?"Esperando la vinculación…":active?"Buscando cerca de ti   ·   "+left+" s":results.Count==0?"No se encontraron dispositivos":"Búsqueda finalizada";
            retry.Visibility=Vis(!working);retry.Content=active?"Detener búsqueda":"Buscar de nuevo";
            retry.IsEnabled=On;
            string key=On+"|"+working+"|"+string.Join("|",results.Select(v=>v.Id+v.Display+v.CanPair+v.Kind+v.ControllerModel));
            if(lastScan==key)return;lastScan=key;hits.Children.Clear();
            foreach(var d in results) {
                var b=new Button {Margin=new Thickness(0,4,0,5),Padding=new Thickness(13),HorizontalContentAlignment=HorizontalAlignment.Stretch,Background=Brush("#392954"),IsEnabled=!working && d.CanPair && On};
                var dock=new DockPanel();
                var verb=Text(d.CanPair?"Vincular":"Sin acceso",13,"#D7BEFF",true);
                verb.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(verb,Dock.Right);dock.Children.Add(verb);
                if(d.Kind=="Mando") {
                    var icon=Miniature(Picture(ResolveArt(d,"")),d.Kind,42);
                    icon.Margin=new Thickness(0,0,10,0);dock.Children.Add(icon);
                }
                var stack=new StackPanel();stack.Children.Add(Text(d.Display,15,"#FFFFFF",true));
                stack.Children.Add(Text(d.Protocol+(!string.IsNullOrEmpty(d.Address) && d.Address.Length>=5?"  ·  "+d.Address.Substring(d.Address.Length-5):""),12,"#CCBFE3"));
                dock.Children.Add(stack);b.Content=dock;b.ToolTip=d.Display+" "+d.Address;
                AutomationProperties.SetName(b,"Vincular "+d.Display);
                b.Click+=(s,e)=>{
                    if(testing || working)return;
                    StartPair(d,false);
                };
                hits.Children.Add(b);
            }
        }
    }
}




