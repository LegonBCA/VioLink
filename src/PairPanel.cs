using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using PairKind=Windows.Devices.Enumeration.DevicePairingKinds;
using Status=Windows.Devices.Enumeration.DevicePairingResultStatus;
using static VioLink.Shared;

namespace VioLink {
    partial class Desktop {
        CancellationTokenSource pairing;
        TaskCompletionSource<string> choice;
        void CancelPair() {
            choice?.TrySetResult(null);
            choice=null;
            pairing?.Cancel();
        }
        void PairHeading(Accessory d,string title) {
            Form.Children.Clear();
            N<ScrollViewer>("scroll").ScrollToTop();
            T("sheetTitle").Text=title;
            Note(d.Display,true);
            Note(d.Protocol);
        }
        void Waiting(Accessory d,bool wizard) {
            PairHeading(d,"Vincular dispositivo");
            Note(wizard?"Completa la vinculación en el asistente de Windows.":"Esperando la respuesta del dispositivo…");
            if(!wizard)ActionButton("Cancelar",ClosePanel);
        }
        internal Task<string> PairPrompt(Accessory d,PairKind kind,string pin,CancellationToken cancel) {
            if(page!="pair" || quitting || cancel.IsCancellationRequested || choice!=null)
                return Task.FromResult<string>(null);
            PairHeading(d,kind==PairKind.ProvidePin?"Introducir PIN":"Confirmar código");
            if(kind==PairKind.DisplayPin) {
                Note("Escribe este código en el accesorio y pulsa Intro.");
                Note(pin,true).FontSize=32;
                ActionButton("Cancelar",ClosePanel);
                return Task.FromResult("");
            }
            var answer=choice=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Submit(string value) {
                if(answer.TrySetResult(value)) {
                    choice=null;
                    Waiting(d,false);
                }
            }
            if(kind==PairKind.ProvidePin) {
                Note(Accessory.IsSj1(d.Name)?"El manual de la barra LG SJ1 indica el PIN 0000.":"Introduce el PIN del accesorio. Puedes consultarlo en su manual.");
                var field=new PasswordBox{MaxLength=16,FontSize=20,Padding=new Thickness(12),Background=Brush("#140F26"),
                    Foreground=Brush("#FFFFFF"),CaretBrush=Brush("#FFFFFF"),BorderBrush=Brush("#AC82EB")};
                AutomationProperties.SetName(field,"PIN de Bluetooth");
                Form.Children.Add(field);
                void SendPin() {
                    var value=field.Password;
                    if(string.IsNullOrWhiteSpace(value))return;
                    field.Clear(); Submit(value);
                }
                var send=ActionButton("Vincular",SendPin,true);
                send.IsEnabled=false;
                field.PasswordChanged+=(s,e)=>send.IsEnabled=!string.IsNullOrWhiteSpace(field.Password);
                field.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;SendPin();}};
                field.Focus();
            } else {
                Note("Comprueba que el código sea el mismo en ambos equipos.");
                Note(pin,true).FontSize=32;
                ActionButton("Los códigos coinciden",()=>Submit(""),true);
            }
            ActionButton("Cancelar",ClosePanel);
            return AwaitAnswer(answer,cancel);
        }
        static async Task<string> AwaitAnswer(TaskCompletionSource<string> answer,CancellationToken token) {
            using(token.Register(()=>answer.TrySetResult(null)))return await answer.Task;
        }
        internal void PairFailure(Accessory d,PairOutcome result,bool wizard) {
            bool delayed=result.Status==Status.Paired || result.Status==Status.AlreadyPaired;
            PairHeading(d,delayed?"Verificando vinculación":"No se pudo vincular");
            Note(result.Message(d));
            if(!wizard && result.CanUseWizard(d))
                ActionButton("Usar asistente de Windows",()=>StartPair(d,true),true);
            if(!delayed)ActionButton("Buscar de nuevo",Discover);
            ActionButton("Volver a Mis dispositivos",ClosePanel);
        }
        internal void BeginPairPanel(Accessory d,bool wizard) {
            Panel("pair","Vincular dispositivo");
            Waiting(d,wizard);
        }
        void StartPair(Accessory d,bool wizard) {
            if(testing || working || !On)return;
            BeginPairPanel(d,wizard);
            _=Run(async ()=>{
                using(var attempt=new CancellationTokenSource()) {
                    pairing=attempt;
                    if(!wizard)attempt.CancelAfter(TimeSpan.FromSeconds(90));
                    PairOutcome outcome;
                    try {
                        var owner=wizard?new WindowInteropHelper(window).Handle:IntPtr.Zero;
                        var token=attempt.Token;
                        outcome=await hub.Pair(d,owner,(kind,pin)=>PairPrompt(d,kind,pin,token),token);
                    } catch(OperationCanceledException) {
                        outcome=new PairOutcome{Status=Status.AuthenticationTimeout};
                    } catch(UnauthorizedAccessException) {
                        outcome=new PairOutcome{Status=Status.AccessDenied};
                    } catch(Exception ex) {
                        TraceLog.Write(ex);
                        outcome=new PairOutcome{Status=Status.Failed};
                    } finally {
                        attempt.Cancel();
                        choice?.TrySetResult(null);
                        choice=null;
                        pairing=null;
                    }
                    if(page!="pair" || quitting)return;
                    if(outcome.Confirmed) {
                        ClosePanel();
                        Select(outcome.Device.Id);
                        Notice(outcome.Device.Connected?"Dispositivo vinculado y conectado.":"Dispositivo vinculado. Usa Conexión para conectarlo.");
                    } else if(outcome.Status==Status.PairingCanceled || outcome.Status==Status.RejectedByHandler) {
                        ClosePanel();
                        Notice("Vinculación cancelada.");
                    } else PairFailure(d,outcome,wizard);
                }
            });
        }
    }
}
