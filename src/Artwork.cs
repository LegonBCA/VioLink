using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static VioLink.Shared;

namespace VioLink {
    partial class Desktop {
        // "Mando" en las preferencias de versiones anteriores solo fijaba la categoría.
        static string ArtworkKind(Accessory d,string art) =>
            ControllerModels.Names.ContainsKey(art)?"Mando":Types.Contains(art)?art:d.Kind;
        static bool IsPhoto(string value)=>value.StartsWith("photo-",StringComparison.Ordinal) &&
            Regex.IsMatch(value,@"\Aphoto-[A-F0-9]{64}\z");
        internal static string ResolveArt(Accessory d,string art) {
            if(ControllerModels.Names.ContainsKey(art) || IsPhoto(art))return art;
            switch(ArtworkKind(d,art)) {
                case "Mando":return d.ControllerModel??ControllerModels.ByName(d.Name)??"neutral";
                case "Parlante":return "parlante";
                case "Audífonos":return "audifonos";
                default:return "";
            }
        }
        string ArtKey(Accessory d)=>ResolveArt(d,prefs.For(d.Id).Art);
        BitmapSource ImageFor(Accessory d) {
            string key=ArtKey(d);
            var image=Picture(key);
            return image==null && IsPhoto(key)?Picture(ResolveArt(d,"")):image;
        }

        static BitmapImage Decode(Stream source,int maxWidth) {
            var image=new BitmapImage();
            image.BeginInit();
            image.CacheOption=BitmapCacheOption.OnLoad;
            image.DecodePixelWidth=maxWidth;
            image.StreamSource=source;
            image.EndInit();image.Freeze();
            return image;
        }
        internal BitmapSource Picture(string key) {
            if(string.IsNullOrEmpty(key))return null;
            BitmapSource found;
            if(images.TryGetValue(key,out found))return found;
            if(key=="joycon-l" || key=="joycon-r") {
                var pair=Picture("joycon");
                int width=pair.PixelWidth/2;
                found=new CroppedBitmap(pair,new Int32Rect(key=="joycon-l"?0:width,0,width,pair.PixelHeight));
                found.Freeze();
            } else if(IsPhoto(key)) {
                try {found=ReadPicture(System.IO.Path.Combine(artworkDirectory,key+".png"));}
                catch(Exception ex){TraceLog.Write(ex);found=null;}
            } else {
                if(!ControllerModels.Names.ContainsKey(key) && key!="parlante" && key!="audifonos")return null;
                using(var resource=Open((key=="xbox"?"mando":key)+".png"))found=Decode(resource,1080);
            }
            return images[key]=found;
        }
        internal static BitmapSource ReadPicture(string path) {
            using(var input=File.OpenRead(path)) {
                if(input.Length>12*1024*1024)throw new InvalidDataException();
                var decoder=BitmapDecoder.Create(input,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnDemand);
                if(!(decoder is PngBitmapDecoder) && !(decoder is JpegBitmapDecoder))throw new InvalidDataException();
                var frame=decoder.Frames[0];
                int w=frame.PixelWidth,h=frame.PixelHeight;
                if(w<1 || h<1 || (long)w*h>32000000 || Math.Max(w,h)>10000)throw new InvalidDataException();
                input.Position=0;
                var source=Decode(input,Math.Max(1,(int)(w*Math.Min(1.0,1440.0/Math.Max(w,h)))));
                var pixels=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
                pixels.Freeze();
                return pixels;
            }
        }
        internal string StorePicture(BitmapSource source) {
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(source));
            using(var buffer=new MemoryStream())
            using(var sha=SHA256.Create()) {
                png.Save(buffer);
                buffer.Position=0;
                string key="photo-"+BitConverter.ToString(sha.ComputeHash(buffer)).Replace("-","");
                Directory.CreateDirectory(artworkDirectory);
                string path=System.IO.Path.Combine(artworkDirectory,key+".png");
                if(!File.Exists(path)) {
                    var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                    using(var file=File.Create(temp))buffer.WriteTo(file);
                    File.Move(temp,path);
                }
                images[key]=source;
                return key;
            }
        }

        static FrameworkElement Miniature(BitmapSource picture,string kind,double size) {
            if(picture==null) {
                var glyph=Text(Symbol(kind),size*.6,"#E2D7FB");glyph.FontFamily=new FontFamily("Segoe MDL2 Assets");
                glyph.Width=size;glyph.TextAlignment=TextAlignment.Center;return glyph;
            }
            var icon=new Image{Source=picture,Width=size,Height=size*.8,Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
            return icon;
        }
        Func<string> ArtworkPicker(Accessory d,string current) {
            string art=current;
            BitmapSource pending=null;
            var root=new StackPanel{Margin=new Thickness(0,0,0,7)};
            Form.Children.Add(root);
            var toggle=new Button{Padding=new Thickness(12,8,12,8),Background=Brush("#392953"),BorderBrush=Brush("#715899"),
                HorizontalContentAlignment=HorizontalAlignment.Stretch,Tag="art-selector"};
            var choices=new UniformGrid{Columns=2,Visibility=Visibility.Collapsed,Margin=new Thickness(-3,6,-3,2)};
            root.Children.Add(toggle);root.Children.Add(choices);
            string Caption(string value) {
                if(value=="")return "Automática";
                if(value=="pending" || IsPhoto(value))return "Mi imagen";
                return ControllerModels.Names.ContainsKey(value)?ControllerModels.Names[value]:value;
            }
            void Preview() {
                string key=ResolveArt(d,art);
                var photo=art=="pending"?pending:Picture(key);
                string label=Caption(art);
                if(art=="")label+="   ·   "+(ControllerModels.Names.ContainsKey(key)?ControllerModels.Names[key]:d.Kind);
                if(IsPhoto(art) && photo==null)label="Imagen no disponible";
                var row=new DockPanel();
                var arrow=Text(choices.Visibility==Visibility.Visible?"\uE70E":"\uE70D",14,"#D7BFF9");
                arrow.FontFamily=new FontFamily("Segoe MDL2 Assets");DockPanel.SetDock(arrow,Dock.Right);
                row.Children.Add(arrow);
                row.Children.Add(Miniature(photo,ArtworkKind(d,art),50));
                var title=Text(label,14,"#FAF8FF",true);title.Margin=new Thickness(12,0,6,0);
                row.Children.Add(title);toggle.Content=row;
                AutomationProperties.SetName(toggle,"Imagen del dispositivo, "+label);
                foreach(Button pick in choices.Children) {
                    bool selected=(string)pick.Tag==art;
                    pick.Background=Brush(selected?"#604092":"#34264D");
                    pick.BorderBrush=Brush(selected?"#BC9AFD":"#493564");
                }
            }
            void Choose(string value) {
                art=value;
                choices.Visibility=Visibility.Collapsed;
                Preview();toggle.Focus();toggle.BringIntoView();
            }
            void Add(string value) {
                var pick=new Button{Tag=value,Margin=new Thickness(3),Padding=new Thickness(8,5,6,5),MinHeight=46,
                    HorizontalContentAlignment=HorizontalAlignment.Stretch};
                string caption=value=="browse"?"Cargar imagen…":Caption(value);
                var line=new DockPanel();
                if(value=="browse") {
                    var icon=Text("\uE8B9",19,"#EBDFFF");icon.FontFamily=new FontFamily("Segoe MDL2 Assets");
                    icon.Width=37;icon.TextAlignment=TextAlignment.Center;line.Children.Add(icon);
                } else line.Children.Add(Miniature(Picture(ResolveArt(d,value)),ArtworkKind(d,value),37));
                var label=Text(caption,13,"#F6F0FF",true);label.Margin=new Thickness(7,0,0,0);
                line.Children.Add(label);pick.Content=line;pick.ToolTip=caption;
                AutomationProperties.SetName(pick,caption);
                pick.Click+=(s,e)=>{
                    if(value!="browse"){Choose(value);return;}
                    if(testing)return;
                    var dialog=new Microsoft.Win32.OpenFileDialog{Title="Elegir imagen del dispositivo",
                        Filter="Imágenes PNG o JPEG|*.png;*.jpg;*.jpeg",CheckFileExists=true,Multiselect=false};
                    if(dialog.ShowDialog(window)!=true)return;
                    try {pending=ReadPicture(dialog.FileName);Choose("pending");}
                    catch(Exception ex){TraceLog.Write(ex);Notice("Elige una imagen PNG o JPG válida de hasta 12 MB y 32 megapíxeles.");}
                };
                choices.Children.Add(pick);
            }
            toggle.Click+=(s,e)=>{
                if(choices.Children.Count==0) {
                    Add("");Add("browse");
                    foreach(var key in ControllerModels.Names.Keys)Add(key);
                    foreach(var type in Types.Where(t=>t!="Mando"))Add(type);
                }
                choices.Visibility=Vis(choices.Visibility!=Visibility.Visible);
                Preview();
            };
            Preview();
            return ()=>art=="pending"?StorePicture(pending):art;
        }
    }
}
