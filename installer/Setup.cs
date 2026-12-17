using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using Microsoft.Win32;
using static VioLink.Shared;

namespace VioLink {
    static class Setup {
        [STAThread] public static void Main() {
            try {
                var app=new Application();
                Window win;
                using(var stream=Open("Setup.xaml")) win=(Window)XamlReader.Load(stream);
                win.Icon=Icon();
                var install=(Button)win.FindName("install");
                var cancel=(Button)win.FindName("cancel");
                var shortcuts=(CheckBox)win.FindName("desktop");
                var status=(TextBlock)win.FindName("status");
                var title=(TextBlock)win.FindName("title");
                var target=(TextBlock)win.FindName("target");
                var file=Path.Combine(Install,"VioLink.exe");
                target.Text=Install;
                bool ready=false,running=false;
                if(File.Exists(file)){install.Content="Reinstalar";title.Text="Actualizar VioLink";}
                cancel.Click+=(s,e)=>win.Close();
                win.Closing+=(s,e)=>e.Cancel=running;
                install.Click+=async (s,e)=>{
                    if(ready) {
                        try {Process.Start(new ProcessStartInfo(file){UseShellExecute=true});win.Close();}
                        catch(Exception ex) {status.Text=ex.Message;}
                        return;
                    }
                    if(Environment.OSVersion.Version.Build<19041 || !Environment.Is64BitOperatingSystem) {
                        status.Text="Se requiere Windows 10 versión 2004 o posterior, de 64 bits.";return;
                    }
                    var installed=Process.GetProcessesByName("VioLink");
                    if(installed.Any(p=>p.SessionId==Process.GetCurrentProcess().SessionId)) {
                        status.Text="Cierra VioLink desde su icono en la bandeja del sistema y vuelve a intentarlo.";return;
                    }
                    running=true;install.IsEnabled=false;cancel.IsEnabled=false;shortcuts.IsEnabled=false;
                    status.Text="Instalando VioLink para tu cuenta de Windows…";
                    try {
                        bool desktop=shortcuts.IsChecked==true;
                        bool keepStartup=File.Exists(file) && Startup;
                        int result=await Task.Run(()=>Deploy(desktop));
                        if(result==0 || result==3010) {
                            if(!File.Exists(file))throw new IOException("No se encontró VioLink en la carpeta de instalación.");
                            ready=true;title.Text="VioLink está listo";
                            status.Text=result==3010?"Reinicia Windows para terminar.":"Ya puedes gestionar tus accesorios Bluetooth desde VioLink.";
                            try { RestoreStartup(keepStartup,StartLink,file); }
                            catch(Exception ex) {TraceLog.Write(ex);status.Text="Instalación completada. Vuelve a activar el inicio con Windows en Ajustes.";}
                            shortcuts.Visibility=Visibility.Hidden;install.Content="Abrir VioLink";cancel.Content="Cerrar";
                        } else status.Text=result==1602?"Instalación cancelada.":"Windows Installer devolvió el código "+result+". Revisa que VioLink esté cerrado.";
                    } catch(Exception ex) { TraceLog.Write(ex);status.Text=ex.Message; }
                    finally {running=false;install.IsEnabled=cancel.IsEnabled=true;shortcuts.IsEnabled=true;}
                };
                app.Run(win);
            } catch(Exception ex){TraceLog.Write(ex);MessageBox.Show(ex.GetBaseException().Message,"VioLink");}
        }
        static int Deploy(bool desktop) {
            string dir=Path.Combine(Path.GetTempPath(),"VioLink-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string msi=Path.Combine(dir,"VioLink.msi");
            try {
                using(var src=Open("VioLink.msi"))
                using(var output=new FileStream(msi,FileMode.CreateNew,FileAccess.Write,FileShare.None))src.CopyTo(output);
                var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"msiexec.exe"),
                    "/i \""+msi+"\" /qn /norestart CREATE_DESKTOP="+(desktop?"1":"0")){
                    UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=dir
                };
                using(var p=Process.Start(start)){p.WaitForExit();return p.ExitCode;}
            } finally {
                try{ File.Delete(msi); Directory.Delete(dir,false);}catch(Exception ex){TraceLog.Write(ex);}
            }
        }
    }
}
