using System;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
class Probe {
    static void Main() { Read().GetAwaiter().GetResult(); }
    static async Task Read() {
        Console.WriteLine("Supported LE disconnect: "+VioLink.Native.HasLeDisconnect); Console.WriteLine("Battery sources: "+VioLink.BatteryCache.Read().Count); Console.WriteLine("Audio endpoints (read only): "+VioLink.Native.Audio(Guid.Empty,false,true)); foreach (var radio in await Radio.GetRadiosAsync()) if (radio.Kind == RadioKind.Bluetooth) Console.WriteLine(radio.State);
        foreach (var q in new []{BluetoothDevice.GetDeviceSelectorFromPairingState(true),BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)}) {
            var results = await DeviceInformation.FindAllAsync(q,new []{"System.Devices.Aep.IsConnected","System.Devices.Aep.ContainerId","System.Devices.Aep.SignalStrength","System.Devices.Aep.Bluetooth.Le.Appearance","System.Devices.Aep.IsPresent","System.Devices.Aep.Bluetooth.Cod.Major","System.Devices.Aep.DeviceAddress","System.Devices.BatteryLife","System.Devices.Aep.IsPaired","System.Devices.Aep.CanPair"},DeviceInformationKind.AssociationEndpoint);
            Console.WriteLine("Paired=" + results.Count);
            foreach(var d in results) {
                Console.WriteLine("Address available: "+(d.Properties.ContainsKey("System.Devices.Aep.DeviceAddress") && Convert.ToString(d.Properties["System.Devices.Aep.DeviceAddress"]).Length>=12));
                foreach(var kv in d.Properties) if(kv.Value!=null && !kv.Key.Contains("Address") && !kv.Key.Contains("Id")) Console.WriteLine(kv.Key+" "+kv.Value);
                Console.WriteLine("Has container: "+(d.Properties.ContainsKey("System.Devices.Aep.ContainerId")&&d.Properties["System.Devices.Aep.ContainerId"]!=null));
            }
        }
    }
}




