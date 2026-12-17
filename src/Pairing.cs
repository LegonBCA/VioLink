using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;
using Status=Windows.Devices.Enumeration.DevicePairingResultStatus;
using Kind=Windows.Devices.Enumeration.DevicePairingKinds;

namespace VioLink {
    sealed class PairOutcome {
        public Accessory Device;
        public Status Status;
        public bool Confirmed => Device!=null;
        public bool CanUseWizard(Accessory target) =>
            !Confirmed && !target.Le && Native.TryAddress(target.Address,out _) &&
            (Status==Status.Failed || Status==Status.RequiredHandlerNotRegistered ||
             Status==Status.NotPaired || Status==Status.NotReadyToPair);
        public string Message(Accessory target) {
            switch(Status) {
                case Status.Paired: case Status.AlreadyPaired:
                    return "Windows informó que se vinculó. Pulsa F5 en Mis dispositivos para comprobar si ya aparece.";
                case Status.PairingCanceled: case Status.RejectedByHandler: return "Vinculación cancelada.";
                case Status.AccessDenied: return "Windows denegó el permiso para vincular este dispositivo.";
                case Status.OperationAlreadyInProgress: return "Hay otra vinculación en curso. Espera a que termine y actualiza la lista.";
                case Status.AuthenticationFailure: case Status.InvalidCeremonyData: return "No se pudo validar el código. Comprueba el PIN y vuelve a intentarlo.";
                case Status.AuthenticationTimeout: return "Se agotó el tiempo para confirmar la vinculación. Vuelve a buscar el dispositivo.";
                case Status.AuthenticationNotAllowed: case Status.ProtectionLevelCouldNotBeMet: return "El equipo y Windows no admiten el mismo método de seguridad.";
                case Status.HardwareFailure: return "Windows informó de un problema con el adaptador Bluetooth.";
                case Status.NoSupportedProfiles: return "Windows no encontró un perfil compatible para este equipo.";
                case Status.TooManyConnections: case Status.RemoteDeviceHasAssociation:
                    return "El accesorio informó de otra vinculación o del límite de conexiones. Revisa el otro equipo.";
                case Status.ConnectionRejected: return "El accesorio rechazó la conexión. Activa su modo de emparejamiento.";
                default: return Accessory.IsSj1(target.Name)
                    ? "Pulsa F en la barra hasta que la luz Bluetooth parpadee. Si está fija, comprueba si ya se conectó a otro equipo."
                    : "Activa el modo de emparejamiento del accesorio y vuelve a buscarlo cerca del PC.";
            }
        }
    }

    sealed partial class BluetoothHub {
        // Nunca asociar por nombre: dos accesorios del mismo modelo pueden anunciarse a la vez.
        internal Accessory FindSaved(Accessory target) {
            Accessory exact;
            if(Saved.TryGetValue(target.Id,out exact))return exact;
            bool hasAddress=Native.TryAddress(target.Address,out var address);
            bool hasContainer=target.Container!=Guid.Empty && target.Container!=new Guid("00000000-0000-0000-ffff-ffffffffffff");
            Accessory match=null;
            foreach(var saved in Saved.Values.Where(x=>x.Le==target.Le)) {
                bool same=hasAddress && Native.TryAddress(saved.Address,out var other)
                    ? address==other : hasContainer && target.Container==saved.Container;
                if(!same)continue;
                if(match!=null)return null;
                match=saved;
            }
            return match;
        }
        internal static Status WizardResult(uint code) {
            switch(code) {
                case 0: return Status.Paired;
                case 259: return Status.AlreadyPaired;
                case 1223: return Status.PairingCanceled;
                case 5: return Status.AccessDenied;
                case 1460: return Status.AuthenticationTimeout;
                default: return Status.Failed;
            }
        }
        // Windows puede publicar el dispositivo con otro ID, incluso tras devolver Failed.
        internal static async Task<PairOutcome> PairAndCheck(Func<Accessory> find,Func<Task> refresh,
            Func<Task<Status>> request,CancellationToken cancel,int delay=450) {
            cancel.ThrowIfCancellationRequested();
            await refresh();
            cancel.ThrowIfCancellationRequested();
            var existing=find();
            if(existing!=null)return new PairOutcome{Device=existing,Status=Status.AlreadyPaired};
            Status status;
            try {status=await request();}
            catch(System.Runtime.InteropServices.COMException ex) {
                TraceLog.Write(ex);
                status=ex.HResult==unchecked((int)0x800704C7)?Status.PairingCanceled:Status.Failed;
            }
            var outcome=new PairOutcome{Status=status};
            int attempts=status==Status.Paired || status==Status.AlreadyPaired ? 7 : status==Status.Failed ? 3 : 1;
            for(int i=0;i<attempts;i++) {
                cancel.ThrowIfCancellationRequested();
                if(i>0)await Task.Delay(delay,cancel);
                if((outcome.Device=find())!=null)break;
                await refresh();
                if((outcome.Device=find())!=null)break;
            }
            return outcome;
        }

        internal Task<PairOutcome> Pair(Accessory target,IntPtr wizardOwner,
            Func<Kind,string,Task<string>> ask,CancellationToken cancel) {
            return PairAndCheck(()=>FindSaved(target),Refresh,async ()=>{
                if(!On || closed)throw new InvalidOperationException("Activa Bluetooth y vuelve a buscar el accesorio.");
                if(wizardOwner!=IntPtr.Zero) {
                    if(target.Le || !Native.TryAddress(target.Address,out _))return Status.NotReadyToPair;
                    return WizardResult(await Task.Run(()=>Native.PairWithWizard(wizardOwner,target.Address),cancel));
                }
                // Consultar de nuevo el extremo después de detener la búsqueda.
                var info=await DeviceInformation.CreateFromIdAsync(target.Id,Keys,DeviceInformationKind.AssociationEndpoint).AsTask(cancel);
                cancel.ThrowIfCancellationRequested();
                if(FindSaved(target)!=null || (info!=null && info.Pairing.IsPaired))return Status.AlreadyPaired;
                if(info==null || !String.Equals(info.Id,target.Id,StringComparison.OrdinalIgnoreCase) || !info.Pairing.CanPair)return Status.NotReadyToPair;
                var custom=info.Pairing.Custom;
                const Kind supported=Kind.ConfirmOnly|Kind.ProvidePin|Kind.ConfirmPinMatch|Kind.DisplayPin;
                async void Requested(DeviceInformationCustomPairing sender,DevicePairingRequestedEventArgs args) {
                    Windows.Foundation.Deferral deferral=null;
                    try {
                        deferral=args.GetDeferral();
                        if(cancel.IsCancellationRequested || !String.Equals(args.DeviceInformation.Id,target.Id,StringComparison.OrdinalIgnoreCase))return;
                        var kind=args.PairingKind;
                        // El clic en Vincular autoriza solo esta solicitud para el dispositivo seleccionado.
                        if(kind==Kind.ConfirmOnly) {args.Accept();return;}
                        if(kind!=Kind.ProvidePin && kind!=Kind.ConfirmPinMatch && kind!=Kind.DisplayPin)return;
                        string pin=kind==Kind.ProvidePin?null:args.Pin;
                        if(kind!=Kind.ProvidePin && string.IsNullOrWhiteSpace(pin))return;
                        string answer=await ui.InvokeAsync(()=>ask(kind,pin)).Task.Unwrap();
                        if(answer==null || cancel.IsCancellationRequested)return;
                        if(kind==Kind.ProvidePin) {
                            if(!string.IsNullOrWhiteSpace(answer))args.Accept(answer);
                        } else args.Accept();
                    } catch(OperationCanceledException) {}
                    catch(Exception ex) {TraceLog.Write(ex);}
                    finally {try{deferral?.Complete();}catch(Exception ex){TraceLog.Write(ex);}}
                }
                custom.PairingRequested+=Requested;
                try {
                    var result=await custom.PairAsync(supported).AsTask(cancel);
                    return result.Status;
                } finally {custom.PairingRequested-=Requested;}
            },cancel);
        }
    }
}
