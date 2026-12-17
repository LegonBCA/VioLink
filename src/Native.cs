using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Windows;
using System.Windows.Interop;

namespace VioLink {
    // Las operaciones de conexión nunca eliminan la vinculación.
    static class Native {
        const int WM_GETMINMAXINFO=0x0024;
        const uint MONITOR_DEFAULTTONEAREST=2;
        [StructLayout(LayoutKind.Sequential)] struct NativePoint { public int X,Y; }
        [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left,Top,Right,Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MinMaxInfo {
            public NativePoint Reserved,MaxSize,MaxPosition,MinTrackSize,MaxTrackSize;
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Auto)] struct MonitorInfo {
            public int Size;
            public NativeRect Monitor,Work;
            public uint Flags;
        }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Auto)] static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);

        // Las ventanas WPF sin borde pueden maximizarse detrás de la barra de tareas.
        // Indica a Windows el rectángulo de trabajo del monitor para el tamaño maximizado.
        internal static void UseWorkAreaForMaximize(Window window) {
            window.SourceInitialized+=(sender,args)=>{
                var source=HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
                if(source==null)return;
                source.AddHook((IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam,ref bool handled)=>{
                    if(message!=WM_GETMINMAXINFO || lParam==IntPtr.Zero)return IntPtr.Zero;
                    var monitor=MonitorFromWindow(hwnd,MONITOR_DEFAULTTONEAREST);
                    var info=new MonitorInfo {Size=Marshal.SizeOf(typeof(MonitorInfo))};
                    if(monitor==IntPtr.Zero || !GetMonitorInfo(monitor,ref info))return IntPtr.Zero;
                    var bounds=(MinMaxInfo)Marshal.PtrToStructure(lParam,typeof(MinMaxInfo));
                    bounds.MaxPosition=new NativePoint {X=info.Work.Left-info.Monitor.Left,Y=info.Work.Top-info.Monitor.Top};
                    bounds.MaxSize=new NativePoint {X=info.Work.Right-info.Work.Left,Y=info.Work.Bottom-info.Work.Top};
                    Marshal.StructureToPtr(bounds,lParam,false);
                    return IntPtr.Zero;
                });
            };
        }

        [DllImport("bthprops.cpl")] static extern IntPtr BluetoothFindFirstRadio(ref int size, out IntPtr radio);
        [DllImport("bthprops.cpl")] static extern bool BluetoothFindNextRadio(IntPtr find, out IntPtr radio);
        [DllImport("bthprops.cpl")] static extern bool BluetoothFindRadioClose(IntPtr find);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool DeviceIoControl(IntPtr radio, uint ioctl, ref ulong address, int bytes, IntPtr output, int size, out int written, IntPtr overlapped);

        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct DeviceInfo {
            public int Size;
            public ulong Address;
            public uint Class;
            public int Connected, Remembered, Authenticated;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst=16)] public ushort[] Times;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=248)] public string Name;
        }
        [DllImport("bthprops.cpl")] static extern uint BluetoothGetDeviceInfo(IntPtr radio,ref DeviceInfo info);
        [DllImport("bthprops.cpl")] static extern uint BluetoothAuthenticateDeviceEx(IntPtr parent,IntPtr radio,ref DeviceInfo info,IntPtr outOfBand,int requirements);
        internal static bool TryAddress(string value,out ulong address) {
            address=0;
            var raw=BatteryCache.Normalize(value);
            return raw.Length==12 && ulong.TryParse(raw,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out address)
                && address!=0 && address!=0xffffffffffffUL;
        }
        // El usuario elige el asistente de Windows exclusivamente para el equipo clásico seleccionado.
        internal static uint PairWithWizard(IntPtr owner,string value) {
            ulong address;
            if(owner==IntPtr.Zero || !TryAddress(value,out address))return 87;
            var info=new DeviceInfo {Size=Marshal.SizeOf(typeof(DeviceInfo)),Address=address,Times=new ushort[16],Name=""};
            const int generalBonding=4; // BLUETOOTH_MITM_ProtectionNotRequiredGeneralBonding
            return BluetoothAuthenticateDeviceEx(owner,IntPtr.Zero,ref info,IntPtr.Zero,generalBonding);
        }
        [DllImport("bthprops.cpl")] static extern uint BluetoothSetServiceState(IntPtr radio, ref DeviceInfo info, ref Guid service, uint flags);
        [DllImport("bthprops.cpl")] static extern uint BluetoothEnumerateInstalledServices(IntPtr radio,ref DeviceInfo info,ref int count,[Out] Guid[] services);

        [StructLayout(LayoutKind.Sequential)] struct LeRequest {
            public uint Transport, Reserved;
            public ulong Address;
        }
        [DllImport("kernel32.dll",SetLastError=true,EntryPoint="DeviceIoControl")]
        static extern bool DisconnectLowEnergy(IntPtr radio,uint ioctl,ref LeRequest request,int bytes,IntPtr output,int size,out int written,IntPtr overlapped);
        // La solicitud extendida no es una API pública. Se limita a la versión de BthPort comprobada.
        static readonly Lazy<bool> SupportedLe=new Lazy<bool>(()=>{
            try {
                string path=System.IO.Path.Combine(Environment.SystemDirectory,"drivers","bthport.sys");
                using(var s=System.IO.File.OpenRead(path))
                using(var sha=System.Security.Cryptography.SHA256.Create()) {
                    return BitConverter.ToString(sha.ComputeHash(s)).Replace("-","")=="05A928CA6C072FB324B637A924C7C5F377FD897918D63854C2E646F7D0D62852";
                }
            } catch(Exception ex){TraceLog.Write(ex);return false;}
        });
        public static bool HasLeDisconnect => SupportedLe.Value;
        public static bool Link(string value,bool connect,bool le=false) {
            ulong address;
            if(!TryAddress(value,out address)) return false;
            int bytes=4;
            IntPtr handle;
            var find=BluetoothFindFirstRadio(ref bytes,out handle);
            if(find==IntPtr.Zero) return false;
            try {
                do {
                    try {
                        if(!connect) {
                            int written;
                            // IOCTL_BTH_DISCONNECT_DEVICE (bthioctl.h)
                            if(le) {
                                if(!SupportedLe.Value)return false;
                                var req=new LeRequest{Transport=0x8000,Address=address};
                                if(DisconnectLowEnergy(handle,0x4100D8,ref req,16,IntPtr.Zero,0,out written,IntPtr.Zero))return true;
                            } else if(DeviceIoControl(handle,0x41000C,ref address,8,IntPtr.Zero,0,out written,IntPtr.Zero)) return true;
                        } else {
                            var info=new DeviceInfo { Size=Marshal.SizeOf(typeof(DeviceInfo)), Address=address, Times=new ushort[16], Name="" };
                            if(BluetoothGetDeviceInfo(handle,ref info)!=0 || info.Authenticated==0) continue;
                            var ids=new Guid[64];
                            int n=ids.Length;
                            if(BluetoothEnumerateInstalledServices(handle,ref info,ref n,ids)!=0) continue;
                            bool requested=false;
                            for(int i=0;i<n;i++) {
                                // Solicitar únicamente perfiles instalados de entrada y audio.
                                var code=ids[i].ToString().ToLowerInvariant();
                                if(code!="00001124-0000-1000-8000-00805f9b34fb" &&
                                   code!="0000110b-0000-1000-8000-00805f9b34fb" &&
                                   code!="0000111e-0000-1000-8000-00805f9b34fb" &&
                                   code!="00001108-0000-1000-8000-00805f9b34fb") continue;
                                requested |= BluetoothSetServiceState(handle, ref info, ref ids[i], 1)==0;
                            }
                            if(requested) return true;
                        }
                    } finally { CloseHandle(handle); }
                } while(BluetoothFindNextRadio(find,out handle));
            } finally {BluetoothFindRadioClose(find);}
            return false;
        }

        // MMDevice -> conector del adaptador -> filtro KS. Solo para el contenedor seleccionado.
        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator {}
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnum {
            void Endpoints(int flow,uint states,out IDevices devices);
            void Default();
            void Device([MarshalAs(UnmanagedType.LPWStr)] string id,out IDevice device);
        }
        [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices { void Count(out uint count); void Item(uint index,out IDevice device); }
        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice {
            void Activate(ref Guid iid,uint context,IntPtr args,[MarshalAs(UnmanagedType.IUnknown)]out object result);
            void Store(uint mode,out IStore store);
        }
        [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IStore { void Count(); void At(); void Value(ref PropertyKey key,out Variant value); }
        [StructLayout(LayoutKind.Sequential,Pack=4)] struct PropertyKey {public Guid Guid; public uint Id;}
        [StructLayout(LayoutKind.Explicit,Size=24)] struct Variant {
            [FieldOffset(0)] public ushort Type;
            [FieldOffset(8)] public IntPtr Ptr;
        }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant v);
        [ComImport,Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITopology { void Count(out uint n); void Connector(uint index,out IConnector connector); }
        [ComImport,Guid("9c2c4058-23f5-41de-877a-df3af236a09e"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IConnector {
            void Type(); void Flow(); void ConnectTo(); void Disconnect(); void IsConnected(); void ConnectedTo(); void ConnectorId();
            void AdapterId([MarshalAs(UnmanagedType.LPWStr)]out string id);
        }
        [ComImport,Guid("28F54685-06FD-11D2-B27A-00A0C9223196"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IKsControl {
            [PreserveSig] int KsProperty(ref KsProperty property,uint length,IntPtr data,uint dataSize,out uint returned);
        }
        [StructLayout(LayoutKind.Sequential)] internal struct KsProperty {public Guid Set; public uint Id,Flags;}
        internal static KsProperty AudioRequest(bool connect) {
            // KSPROPERTY_ONESHOT_RECONNECT y DISCONNECT se invocan como GET sin datos.
            const uint KSPROPERTY_TYPE_GET=1;
            return new KsProperty {
                Set=new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D"),
                Id=connect?0u:1u, Flags=KSPROPERTY_TYPE_GET
            };
        }
        static void Release(object o) {if(o!=null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o);}
        public static int Audio(Guid target,bool connect,bool probe=false) {
            if(!probe && (target==Guid.Empty || target==new Guid("00000000-0000-0000-ffff-ffffffffffff"))) return 0;
            IEnum e=null;
            IDevices collection=null;
            int matches=0;
            try {
                e=(IEnum)new Enumerator();
                e.Endpoints(2,9,out collection); // activos y desconectados
                uint n; collection.Count(out n);
                for(uint i=0;i<n;i++) {
                    IDevice endpoint=null, filter=null;
                    IStore props=null; object topology=null, obj=null;
                    IConnector connector=null;
                    try {
                        collection.Item(i,out endpoint);
                        endpoint.Store(0,out props);
                        var key=new PropertyKey {Guid=new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"),Id=2};
                        Variant value; props.Value(ref key,out value);
                        Guid id;
                        try {
                            if(value.Type!=72 || value.Ptr==IntPtr.Zero) continue;
                            id=(Guid)Marshal.PtrToStructure(value.Ptr,typeof(Guid));
                        } finally {PropVariantClear(ref value);}
                        if(!probe && id!=target) continue;
                        Guid topo=typeof(ITopology).GUID;
                        endpoint.Activate(ref topo,23,IntPtr.Zero,out topology);
                        ((ITopology)topology).Connector(0,out connector);
                        string adapter; connector.AdapterId(out adapter);
                        if(probe) {matches++;continue;}
                        e.Device(adapter,out filter);
                        Guid ks=typeof(IKsControl).GUID;
                        filter.Activate(ref ks,23,IntPtr.Zero,out obj);
                        var request=AudioRequest(connect);
                        uint returned;
                        if(((IKsControl)obj).KsProperty(ref request,(uint)Marshal.SizeOf(request),IntPtr.Zero,0,out returned)>=0) matches++;
                    } catch(COMException) { /* No todos los perfiles exponen el filtro. */ }
                    finally {Release(obj); Release(filter); Release(connector); Release(topology); Release(props); Release(endpoint);}
                }
            } catch(Exception ex) {TraceLog.Write(ex);}
            finally {Release(collection); Release(e);}
            return matches;
        }
    }
}




