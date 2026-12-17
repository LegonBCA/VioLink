using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace VioLink {
    // Propiedades PnP que Windows puede conservar aunque el accesorio esté apagado.
    static class BatteryCache {
        [StructLayout(LayoutKind.Sequential,Pack=4)] struct Key { public Guid Set; public uint Property; }
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,EntryPoint="CM_Get_Device_ID_List_SizeW")]
        static extern uint Count(out int length,string filter,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,EntryPoint="CM_Get_Device_ID_ListW")]
        static extern uint List(string filter,[Out] char[] data,int length,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,EntryPoint="CM_Locate_DevNodeW")]
        static extern uint Locate(out uint instance,string id,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,EntryPoint="CM_Get_DevNode_PropertyW")]
        static extern uint Property(uint instance,ref Key key,out uint type,[Out] byte[] data,ref int length,uint flags);
        // Correlacionar el ID de producto con el mismo contenedor que anuncia Bluetooth.
        // Leer solo metadatos PnP. Un equipo desconectado también puede tener nodos guardados.
        public static Dictionary<Guid,string> ReadControllers() {
            var models=new Dictionary<Guid,string>();
            var container=new Key{Set=new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"),Property=2};
            foreach(string bus in new[]{"HID","BTHENUM","BTHLEDEVICE"}) {
                int n;
                if(Count(out n,bus,1)!=0 || n<2 || n>16777216)continue;
                var data=new char[n];
                if(List(bus,data,n,1)!=0)continue;
                foreach(var id in new string(data).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries)) {
                    string model=ControllerModels.Hardware(id);
                    if(model==null)continue;
                    uint node,type;
                    if(Locate(out node,id,1)!=0)continue;
                    var raw=new byte[16];int length=raw.Length;
                    if(Property(node,ref container,out type,raw,ref length,0)!=0 || type!=13 || length!=16)continue;
                    var key=new Guid(raw);
                    if(key==Guid.Empty || key==new Guid("00000000-0000-0000-ffff-ffffffffffff"))continue;
                    string previous;
                    models[key]=models.TryGetValue(key,out previous) && previous!=model?null:model;
                }
            }
            return models;
        }
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern uint CM_Get_Device_Interface_List_SizeW(out int size,ref Guid guid,string id,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern uint CM_Get_Device_Interface_ListW(ref Guid guid,string id,[Out] char[] buffer,int size,uint flags);
        internal static IEnumerable<string> DualSensePaths(Guid target) {
            if(target==Guid.Empty || target==new Guid("00000000-0000-0000-ffff-ffffffffffff"))yield break;
            int n;
            if(Count(out n,"HID",1)!=0 || n<2 || n>16777216)yield break;
            var ids=new char[n];
            if(List("HID",ids,n,1)!=0)yield break;
            var container=new Key{Set=new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"),Property=2};
            var hid=new Guid("4D1E55B2-F16F-11CF-88CB-001111000030");
            foreach(var id in new string(ids).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries)) {
                uint node,type;
                if(ControllerModels.Hardware(id)!="dualsense" || Locate(out node,id,0)!=0)continue;
                var bytes=new byte[16];int length=16;
                if(Property(node,ref container,out type,bytes,ref length,0)!=0 || type!=13 || length!=16 || new Guid(bytes)!=target)continue;
                if(CM_Get_Device_Interface_List_SizeW(out n,ref hid,id,0)!=0 || n<2 || n>65536)continue;
                var paths=new char[n];
                if(CM_Get_Device_Interface_ListW(ref hid,id,paths,n,0)!=0)continue;
                foreach(var path in new string(paths).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries))yield return path;
            }
        }
        public static Dictionary<string,int> Read() {
            var levels=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            var key=new Key{Set=new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"),Property=2};
            foreach(string bus in new[]{"BTHENUM","BTHLE"}) {
                int n;
                if(Count(out n,bus,1)!=0 || n<2 || n>16777216)continue;
                var data=new char[n];
                if(List(bus,data,n,1)!=0)continue;
                var prefix=bus+@"\DEV_";
                foreach(var id in new string(data).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries)){
                    if(!id.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) || id.Length<prefix.Length+12)continue;
                    uint inst,type;
                    if(Locate(out inst,id,0)!=0)continue;
                    var b=new byte[4];int length=b.Length;
                    if(Property(inst,ref key,out type,b,ref length,0)!=0 || length!=1 || type!=3 || b[0]>100)continue;
                    levels[id.Substring(prefix.Length,12)]=b[0];
                }
            }
            return levels;
        }
        public static string Normalize(string address) => (address??"").Replace(":","").Replace("-","");
    }
    sealed class DualSenseCharge {
        public int Percent;
        public bool Charging;
        internal static DualSenseCharge Parse(byte[] report,int count) {
            // Bluetooth 0x31 tiene dos bytes de cabecera antes del bloque de estado.
            if(report==null || count!=78 || report.Length<count || report[0]!=0x31)return null;
            int state=report[54]>>4,level=report[54]&15;
            if(state==2)return new DualSenseCharge{Percent=100};
            if(state>1 || level>10)return null;
            return new DualSenseCharge{Percent=Math.Min(100,10*level+5),Charging=state==1};
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern SafeFileHandle CreateFileW(string name,uint access,uint share,IntPtr security,uint mode,uint flags,IntPtr template);
        [DllImport("kernel32.dll")] static extern bool CancelIoEx(SafeFileHandle handle,IntPtr overlapped);
        [DllImport("hid.dll")] [return:MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_GetFeature(SafeFileHandle handle,[In,Out] byte[] data,int length);
        internal static async Task<DualSenseCharge> Read(Guid container,bool enhanced) {
            foreach(var path in BatteryCache.DualSensePaths(container)) {
                try {
                    using(var handle=CreateFileW(path,0x80000000,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero)) {
                        if(handle.IsInvalid)continue;
                        using(var stream=new FileStream(handle,FileAccess.Read,1,true)) {
                            var report=new byte[78];
                            var timeout=Task.Delay(1300);
                            for(int i=0;i<40;i++) {
                                var read=stream.ReadAsync(report,0,report.Length);
                                if(await Task.WhenAny(read,timeout)!=read) {
                                    CancelIoEx(handle,IntPtr.Zero);
                                    try{await read;}catch(OperationCanceledException){}
                                    break;
                                }
                                int count=await read;
                                if(count==0)break;
                                if(report[0]==0x31)return Parse(report,count);
                                if(report[0]!=1 || !enhanced)break;
                                // La lectura de calibración habilita los informes completos hasta desconectar.
                                if(i==0) {
                                    var feature=new byte[41];feature[0]=5;
                                    if(!HidD_GetFeature(handle,feature,feature.Length))break;
                                }
                            }
                        }
                    }
                } catch(IOException){} catch(UnauthorizedAccessException){}
            }
            return null;
        }
    }
}
