using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Storage.Streams;

namespace VioLink {
    sealed class Accessory {
        public DeviceInformation Info;
        public string Id="", Name="", Address="";
        public Guid Container;
        public bool Le, Connected, CanPair;
        public int? Battery, LastBattery;
        public bool Charging;
        public int ConnectionVersion;
        public bool IsDualSense => (ControllerModel??ControllerModels.ByName(Name))=="dualsense" && !Le;
        public string Kind, ControllerModel;
        public string Protocol => Le ? "Bluetooth LE" : "Bluetooth clásico";
        public string Display => string.IsNullOrWhiteSpace(Name) ? "Dispositivo "+(Address.Length>=5?Address.Substring(Address.Length-5):"Bluetooth") : Name;
        public static bool IsSj1(string name) => System.Text.RegularExpressions.Regex.IsMatch(
            name??"", @"^\s*LG\s+SJ1(?:\s*\([0-9A-F]{2}\))?\s*$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        public static string Identify(string name, int appearance, int major,int minor) {
            string n=(name??"").ToLowerInvariant();
            if(Has(n,"headset","headphones","auriculares"))return "Audífonos";
            if(ControllerModels.ByName(n)!=null)return "Mando";
            if(appearance==964 || appearance==963 || (major==5 && ((minor&15)==1 || (minor&15)==2)) || Has(n,"gamepad","dualsense","controller","mando","joystick","xbox","8bitdo","dualshock","joy-con")) return "Mando";
            if(appearance==962 || Has(n,"mouse","ratón","raton","mx master")) return "Mouse";
            if(appearance==961 || Has(n,"teclado","keyboard","keychron")) return "Teclado";
            if(major==2 || Has(n,"iphone","pixel ","galaxy s","redmi","phone de")) return "Teléfono";
            if(IsSj1(n) || Has(n,"soundbar","sound bar","barra de sonido")) return "Parlante";
            if(Has(n,"airpods","headset","buds","audífonos","headphones","auriculares","beats","wh-","wf-","earphones","earbuds") || (major==4 && (minor==1 || minor==2 || minor==6))) return "Audífonos";
            if(major==4 || Has(n,"jbl","speaker","parlante","soundcore","boom","altavoz","flip ","charge ","srs-")) return "Parlante";
            return "Accesorio";
        }
        static bool Has(string text,params string[] parts) => parts.Any(p=>text.Contains(p));
        public void Read(DeviceInformation d, bool le) {
            Info=d; Id=d.Id; Name=d.Name??""; Le=le;
            object Get(string key) { object o; return d.Properties.TryGetValue("System.Devices."+key,out o)?o:null; }
            Address=Get("Aep.DeviceAddress") as string ?? "";
            Guid.TryParse(Convert.ToString(Get("Aep.ContainerId")),out Container);
            bool online=Get("Aep.IsConnected") as bool? ?? false;
            if(Connected!=online){ConnectionVersion++;Charging=false;}
            Connected=online;
            CanPair=d.Pairing.CanPair;
            Kind=Identify(Name,Convert.ToInt32(Get("Aep.Bluetooth.Le.Appearance")),Convert.ToInt32(Get("Aep.Bluetooth.Cod.Major")),Convert.ToInt32(Get("Aep.Bluetooth.Cod.Minor")));
            var b=Get("BatteryLife");
            if (!Connected) { if(Battery.HasValue) LastBattery=Battery; Battery=null; }
            else if (!IsDualSense && b!=null && Convert.ToInt32(b)<=100 && Convert.ToInt32(b)>=0) Battery=Convert.ToInt32(b);
        }
    }

    sealed partial class BluetoothHub : IDisposable {
        static readonly string[] Keys={"System.Devices.Aep.IsConnected","System.Devices.Aep.ContainerId","System.Devices.Aep.DeviceAddress","System.Devices.Aep.CanPair","System.Devices.Aep.IsPaired","System.Devices.Aep.Bluetooth.Le.Appearance","System.Devices.Aep.Bluetooth.Cod.Major","System.Devices.Aep.Bluetooth.Cod.Minor","System.Devices.BatteryLife"};
        public readonly Dictionary<string,Accessory> Saved = new Dictionary<string,Accessory>();
        public readonly Dictionary<string,Accessory> Nearby = new Dictionary<string,Accessory>();
        readonly Dictionary<string,BluetoothLEDevice> leases=new Dictionary<string,BluetoothLEDevice>();
        readonly List<DeviceWatcher> monitors=new List<DeviceWatcher>(), scans=new List<DeviceWatcher>();
        readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
        Radio radio;
        bool closed;
        public bool Ready {get;private set;}
        public bool Available => radio!=null;
        public bool On => radio!=null && radio.State==RadioState.On;
        public bool Searching => scans.Count>0;
        public event Action Changed=delegate{};
        public event Action<string> Error=delegate{};
        void Post(Action work) {
            if(closed || ui.HasShutdownStarted) return;
            ui.BeginInvoke(new Action(()=> {
                if(closed)return;
                try {work();} catch(Exception ex){TraceLog.Write(ex); Error("No se pudo actualizar el estado. Vuelve a intentarlo.");}
            }));
        }
        static string Selector(bool le,bool paired) => le?BluetoothLEDevice.GetDeviceSelectorFromPairingState(paired):BluetoothDevice.GetDeviceSelectorFromPairingState(paired);
        static async Task<Radio> FindRadio() {
            var request=Radio.GetRadiosAsync().AsTask();
            await Within(request,8000);
            return request.Result.Where(r=>r.Kind==RadioKind.Bluetooth)
                .OrderByDescending(r=>r.State==RadioState.On).FirstOrDefault();
        }
        public async Task CheckAdapter(bool resumed) {
            var current=await FindRadio();
            if(closed)return;
            bool changed=(current==null)!=(radio==null) ||
                (current!=null && (current.Name!=radio.Name || current.State!=radio.State));
            if(resumed || changed || monitors.Count<2) await Start();
            else await Refresh();
        }
        public async Task Start() {
            Stop(monitors); EndScan();
            if(radio!=null) radio.StateChanged-=RadioEvent;
            Ready=false;
            try {
                radio=null;
                radio=await FindRadio();
                if(closed)return;
                if(!On) ReleaseAll();
                if(radio!=null) radio.StateChanged+=RadioEvent;
                await Refresh();
                if(closed)return;
                if(radio!=null) {Watch(true,false); Watch(true,true);}
            } finally {Ready=true;Changed();}
        }
        void RadioEvent(Radio r,object args) {Post(()=>{if(!On) {EndScan();ReleaseAll();} Changed();});}
        public async Task SetPower(bool on) {
            if(radio==null) throw new InvalidOperationException("No se encontró un adaptador Bluetooth.");
            if(await Radio.RequestAccessAsync()!=RadioAccessStatus.Allowed ||
                await radio.SetStateAsync(on?RadioState.On:RadioState.Off)!=RadioAccessStatus.Allowed)
                throw new InvalidOperationException("Windows bloqueó el cambio de Bluetooth. Revisa los permisos del adaptador.");
            for(int i=0;i<30 && On!=on;i++) await Task.Delay(150);
            if(On!=on) throw new InvalidOperationException("El adaptador no confirmó el cambio.");
            if(!on) {EndScan(); ReleaseAll();}
            Changed();
        }
        int epoch;
        Dictionary<string,int> cache=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        Dictionary<Guid,string> models=new Dictionary<Guid,string>();
        public async Task Refresh() {
            int version=++epoch;
            var one=DeviceInformation.FindAllAsync(Selector(false,true),Keys,DeviceInformationKind.AssociationEndpoint).AsTask();
            var two=DeviceInformation.FindAllAsync(Selector(true,true),Keys,DeviceInformationKind.AssociationEndpoint).AsTask();
            var power=Task.Run(()=>BatteryCache.Read());
            var controllers=Task.Run(()=>BatteryCache.ReadControllers());
            await Within(Task.WhenAll(one,two,power,controllers),12000);
            if(closed || version!=epoch)return;
            cache=power.Result;
            models=controllers.Result;
            var seen=new HashSet<string>();
            foreach(var job in new[]{one,two}) foreach(var info in job.Result) {
                seen.Add(info.Id); Upsert(Saved,info,job==two);
            }
            foreach(var lost in Saved.Keys.Where(k=>!seen.Contains(k)).ToArray()) {Release(lost);Saved.Remove(lost);}
            Changed();
        }
        void ReadInfo(Accessory item,DeviceInformation d,bool le) {
            item.Read(d,le);
            models.TryGetValue(item.Container,out item.ControllerModel);
            if(item.ControllerModel!=null)item.Kind="Mando";
        }
        void Upsert(Dictionary<string,Accessory> list, DeviceInformation d, bool le) {
            Accessory item;
            if(!list.TryGetValue(d.Id,out item)) list[d.Id]=item=new Accessory();
            ReadInfo(item,d,le);
            if(list==Saved) {
                Nearby.Remove(d.Id);
                int value;
                if(cache.TryGetValue(BatteryCache.Normalize(item.Address),out value)) {
                    item.LastBattery=value;
                    if(item.Connected && !item.IsDualSense && !item.Battery.HasValue)item.Battery=value;
                }
            }
        }
        void Watch(bool paired,bool le) {
            var list=paired?Saved:Nearby;
            var active=paired?monitors:scans;
            var w=DeviceInformation.CreateWatcher(Selector(le,paired),Keys,DeviceInformationKind.AssociationEndpoint);
            active.Add(w);
            w.Added+=(s,d)=>Post(()=> {
                if(!active.Contains(s))return;
                Upsert(list,d,le); Changed();
            });
            w.Updated+=(s,u)=>Post(()=> {
                if(!active.Contains(s))return;
                Accessory item;
                if(list.TryGetValue(u.Id,out item)) {
                    var before=item.Connected;
                    item.Info.Update(u); ReadInfo(item,item.Info,le);
                    if(before && !item.Connected) Release(item.Id);
                    Changed();
                }
            });
            w.Removed+=(s,u)=>Post(()=> {
                if(!active.Contains(s))return;
                if(paired) Release(u.Id);
                list.Remove(u.Id); Changed();
            });
            w.Stopped+=(s,a)=>Post(()=>{if(active.Remove(s) && s.Status==DeviceWatcherStatus.Aborted) Error("Windows interrumpió la detección. Actualiza para reintentar.");});
            try { w.Start(); }
            catch {active.Remove(w);throw;}
        }
        public void Scan() {
            EndScan(); Nearby.Clear();
            if(!On) throw new InvalidOperationException("Activa Bluetooth para buscar dispositivos.");
            Watch(false,false); Watch(false,true); Changed();
        }
        static void Stop(List<DeviceWatcher> list) {
            foreach(var w in list) if(w.Status==DeviceWatcherStatus.Started || w.Status==DeviceWatcherStatus.EnumerationCompleted) {
                try{w.Stop();}catch(Exception ex){TraceLog.Write(ex);}
            }
            list.Clear();
        }
        public void EndScan() {Stop(scans);}
        public async Task Remove(Accessory a) {
            Release(a.Id);
            var result=await a.Info.Pairing.UnpairAsync();
            if(result.Status!=DeviceUnpairingResultStatus.Unpaired && result.Status!=DeviceUnpairingResultStatus.AlreadyUnpaired)
                throw new InvalidOperationException("Windows no pudo quitar la vinculación. ("+result.Status+")");
            Saved.Remove(a.Id); Changed();
        }
        void Release(string id) {
            BluetoothLEDevice device;
            if(leases.TryGetValue(id,out device)) {leases.Remove(id);device.Dispose();}
        }
        void ReleaseAll(){foreach(var id in leases.Keys.ToArray()) Release(id);}
        int generation;
        internal static async Task Within(Task work,int milliseconds) {
            if(await Task.WhenAny(work,Task.Delay(milliseconds))==work) {await work;return;}
            _=work.ContinueWith(t=>TraceLog.Write(t.Exception.GetBaseException()),TaskContinuationOptions.OnlyOnFaulted);
            throw new InvalidOperationException("Windows tardó demasiado en responder. Comprueba el estado antes de reintentar.");
        }
        async Task RequestLe(Accessory a,int attempt) {
            Release(a.Id);
            var d=await BluetoothLEDevice.FromIdAsync(a.Id);
            if(d==null)return;
            bool keep=false;
            try {
                if(closed || attempt!=generation || !On)return;
                var r=await d.GetGattServicesAsync(BluetoothCacheMode.Uncached);
                foreach(var svc in r.Services) svc.Dispose();
                if(!closed && attempt==generation && On && Saved.ContainsKey(a.Id) && d.ConnectionStatus==BluetoothConnectionStatus.Connected) {
                    leases[a.Id]=d; keep=true;
                }
            } finally {if(!keep)d.Dispose();}
        }
        internal static async Task<bool> Verify(bool desired,Func<bool?> actual,Func<Task> refresh,int delayMs=450) {
            // No confundir una petición aceptada con un enlace establecido.
            int consecutive=0;
            for(int i=0;i<14;i++) {
                await Task.Delay(delayMs);
                if(i==4 || i==13) await refresh();
                bool? state=actual();
                if(!state.HasValue)return false;
                consecutive=state.Value==desired?consecutive+1:0;
                if(consecutive>=2 || (i==13 && consecutive==1)) return true;
            }
            return false;
        }
        public async Task<bool> Link(Accessory a,bool desired) {
            if(!On || !Saved.ContainsKey(a.Id))return false;
            int attempt=++generation;
            if(!desired)Release(a.Id);
            var address=a.Address;
            var container=a.Container;
            bool success=false;
            try {
                Task command;
                if(desired && a.Le) command=RequestLe(a,attempt);
                else command=Task.Run(()=> {
                    int sent=Native.Audio(container,desired);
                    if(!desired || sent==0) Native.Link(address,desired,a.Le);
                });
                await Within(command,15000);
                success=await Verify(desired,()=>{
                    Accessory current;
                    if(closed || !On || !Saved.TryGetValue(a.Id,out current))return (bool?)null;
                    return current.Connected;
                },Refresh);
                return success;
            } finally {
                ++generation;
                if(desired && !success) Release(a.Id);
            }
        }
        public async Task<int?> Battery(Accessory a) {
            if(!On || !a.Connected)return null;
            if(a.Container!=Guid.Empty) {
                try {
                    var c=await DeviceInformation.CreateFromIdAsync(a.Container.ToString("B"),new[]{"System.Devices.BatteryLife"},DeviceInformationKind.DeviceContainer);
                    object value;
                    if(c!=null && c.Properties.TryGetValue("System.Devices.BatteryLife",out value) && value!=null && Convert.ToInt32(value)<=100 && Convert.ToInt32(value)>=0) return Convert.ToInt32(value);
                } catch(Exception ex) {TraceLog.Write(ex);}
            }
            if(a.IsDualSense)return null;
            if(!a.Le || !a.Connected) {
                int value;
                return cache.TryGetValue(BatteryCache.Normalize(a.Address),out value)?value:a.Battery;
            }
            using(var d=await BluetoothLEDevice.FromIdAsync(a.Id)) {
                if(d==null || d.ConnectionStatus!=BluetoothConnectionStatus.Connected)return null;
                var found=await d.GetGattServicesForUuidAsync(GattServiceUuids.Battery);
                try {
                    foreach(var service in found.Services) {
                        var chars=await service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel);
                        foreach(var ch in chars.Characteristics) {
                            if(!ch.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Read))continue;
                            var v=await ch.ReadValueAsync(BluetoothCacheMode.Uncached);
                            if(v.Status!=GattCommunicationStatus.Success || v.Value==null || v.Value.Length==0)continue;
                            using(var reader=DataReader.FromBuffer(v.Value)) {
                                var level=reader.ReadByte(); if(level<=100)return level;
                            }
                        }
                    }
                } finally {foreach (var service in found.Services)service.Dispose();}
            }
            return a.Battery;
        }
        public void Dispose() {
            closed=true; ++epoch;
            Stop(monitors); EndScan(); ReleaseAll();
            if(radio!=null)radio.StateChanged-=RadioEvent;
        }
    }
}




