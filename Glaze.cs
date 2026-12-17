using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;

internal static class Glaze {
    static Color C(string hex){return (Color)ColorConverter.ConvertFromString("#"+hex);}
    static LinearGradientBrush Gradient(double x,double y,params string[] colors){
        var b=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(x,y)};
        for(int i=0;i<colors.Length;i++)b.GradientStops.Add(new GradientStop(C(colors[i]),i/(colors.Length-1.0)));
        b.Freeze();return b;
    }
    static RadialGradientBrush Halo(double x,double y,double rx,double ry,string hex){
        var b=new RadialGradientBrush(C(hex),Colors.Transparent);
        b.Center=b.GradientOrigin=new Point(x,y);
        b.RadiusX=rx;b.RadiusY=ry;return b;
    }
    static Brush Layers(params Brush[] brushes){
        var g=new DrawingGroup();
        using(var ctx=g.Open())foreach(var brush in brushes)ctx.DrawRectangle(brush,null,new Rect(0,0,1,1));
        var result=new DrawingBrush(g);
        result.Freeze();return result;
    }
    static ImageBrush Grain(){
        const int n=128;
        byte[] data=new byte[n*n*4];
        var rng=new Random(917);
        for(int i=0;i<data.Length;i+=4){
            data[i]=data[i+1]=data[i+2]=(byte)(rng.Next(2)*255);
            data[i+3]=(byte)rng.Next(10);
        }
        var bmp=BitmapSource.Create(n,n,96,96,PixelFormats.Bgra32,null,data,n*4);
        return new ImageBrush(bmp){TileMode=TileMode.Tile,Viewport=new Rect(0,0,.5,.5)};
    }
    public static readonly Brush Mist=Layers(
        Gradient(.35,1,"E0466374","DC304454","DF303E52","DD434E64"),
        Halo(.12,.12,.8,.48,"305ADBD9"),Halo(.88,.91,.75,.55,"346E75D3"),Grain());
    static readonly Brush surface=Layers(
        Gradient(.22,1,"D9364050","CC202836","D11A202C","CC232A38","D4313843"),
        Halo(.02,-.06,1.05,.44,"38D9EBFF"),Halo(1,1,.88,.58,"20F6D3A5"),Grain());
    static readonly Brush edge=Gradient(.58,.74,"E4FFFFFF","6BCDE5F9","22E5EEFF","568596AE","28C3CBD7","B3FFF3D8");
    static readonly Brush drop=Layers(
        Gradient(1,0,"D7FFFFFF","B9717D90","D3FAD797","A26E6770","F5F4F6FC"),
        Gradient(0,1,"ACFFFFFF","00FFFFFF","17FFDE96","00FFFFFF","B3FFF5DB"));
    public static void Apply(Border b,bool handle,bool enabled){
        b.CornerRadius=new CornerRadius(handle?(enabled?5:3):(enabled?23:17));
        b.BorderThickness=new Thickness(handle&&!enabled?0:1);
        b.BorderBrush=enabled?edge:(handle?null:new SolidColorBrush(C("49443E")));
        b.Background=enabled?(handle?drop:surface):new SolidColorBrush(C(handle?"E1BD80":"FA191C22"));
        if(handle){b.Width=enabled?8:6;b.Height=92;}
    }
    public static void Lens(Border tile){
        var shine=Halo(.35,0,.84,.88,"53FFFFFF");
        var fill=new DrawingGroup();
        using(var ctx=fill.Open()){
            var bounds=new Rect(0,0,tile.Width,tile.Height);
            ctx.DrawRectangle(Brushes.Transparent,null,bounds);
            var inset=new Rect(2,1,tile.Width-4,tile.Height-2);
            ctx.DrawRoundedRectangle(Gradient(.22,1,"384D647B","1CFFFFFF","0DFFFFFF","35E7EEFF"),null,inset,16,16);
            ctx.DrawRoundedRectangle(shine,new Pen(edge,1),inset,16,16);
        }
        var brush=new DrawingBrush(fill){Opacity=0};
        tile.Background=brush;
        tile.MouseMove+=(s,e)=>{
            var p=e.GetPosition(tile);
            shine.GradientOrigin=shine.Center=new Point(p.X/tile.Width,p.Y/tile.Height);
        };
        Action<double> fade=value=>{
            if(SystemParameters.ClientAreaAnimation)
                brush.BeginAnimation(Brush.OpacityProperty,new DoubleAnimation(value,TimeSpan.FromMilliseconds(value>0?105:175)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
            else brush.Opacity=value;
        };
        tile.MouseEnter+=(s,e)=>fade(1);
        tile.MouseLeave+=(s,e)=>fade(0);
    }
}


partial class Foldspace {
 static readonly string[] Styles={"classic","glaze","obsidian","ivory","mist","phantom"};
 static readonly string[] Titles={"经典","Glaze · 琉璃","Obsidian · 黑曜","Ivory · 象牙","Mist · 雾","Phantom · 幻影"};
 string StyleKey {get{var key=(string)root.Attribute("theme");return Array.IndexOf(Styles,key)<0?"classic":key;}}
 bool Ghost {get{return StyleKey=="phantom";}}
 string Accent {get{
  switch(StyleKey){
   case "ivory":return "#805822";
   case "mist":return "#DCFBFF";
   case "obsidian":return "#C5A572";
   default:return "#E2C48D";
  }
 }}
 string Caption {get{return StyleKey=="ivory"?"#26211C":"#F5F3F1";}}
 Brush Rest {get{return Ghost?Ink("#CA11141C"):Brushes.Transparent;}}
 Brush Over {get{
  switch(StyleKey){
   case "ivory":return Ink("#EDDFC5");
   case "obsidian":return Ink("#2D2924");
   case "mist":return Ink("#406DABBA");
   case "phantom":return Ink("#F12D3444");
   default:return Ink("#363A43");
  }
 }}
 UIElement AppIcon(ImageSource source){
  var icon=new Image{Source=source,Width=30,Height=30};
  if(StyleKey!="ivory")return icon;
  // Inspect only the icon itself. Give predominantly light artwork a dark backing.
  var sample=new RenderTargetBitmap(16,16,96,96,PixelFormats.Pbgra32);
  var v=new DrawingVisual();
  using(var dc=v.RenderOpen())dc.DrawImage(source,new Rect(0,0,16,16));
  sample.Render(v);
  var pixels=new byte[1024];sample.CopyPixels(pixels,64,0);
  int light=0,alpha=0;
  for(int i=0;i<pixels.Length;i+=4){
   alpha+=pixels[i+3];light+=(pixels[i]+2*pixels[i+1]+pixels[i+2])/4;
  }
  if(alpha==0||light<alpha*.72)return icon;
  icon.Width=icon.Height=24;
  return new Border{Width=30,Height=30,Background=Ink("#302F32"),CornerRadius=new CornerRadius(9),Child=icon};
 }
 ImageSource Symbol(string name){
  switch(StyleKey){
   case "ivory":return Symbols.Art(name,Ink("#996927"),Ink("#392C21"));
   case "mist":return Symbols.Art(name,Ink("#A9E1ED"),Brushes.White);
   default:return Symbols.Art(name);
  }
 }
 TextBlock Heading(string label,double size){
  var text=Text(label,size,Accent);
  if(Ghost){text.Background=Ink("#DA11141C");text.Padding=new Thickness(5,1,5,1);}
  return text;
 }
 void Skin(Border box,bool handle=false,bool compact=false){
  Glaze.Apply(box,handle,Glass);
  if(Glass||StyleKey=="classic")return;
  string rim,grip;
  Brush fill;
  int radius;
  switch(StyleKey){
   case "obsidian":
    fill=Ink("#090909");rim="#453E33";grip="#C5A572";radius=8;break;
   case "ivory":
    fill=new LinearGradientBrush(Colors.White,Color.FromRgb(247,242,232),82);
    rim="#C5A572";grip="#FFF9EF";radius=15;break;
   case "mist":
    fill=Glaze.Mist;rim="#69D3F2FF";grip="#C094D1DC";radius=28;break;
   default:
    fill=compact?Ink("#DA11141C"):Brushes.Transparent;
    rim=compact?"#598D95A8":"#00000000";grip="#D5E4EEFF";radius=24;break;
  }
  box.Background=handle?Ink(grip):fill;
  box.BorderBrush=Ink(rim);
  box.CornerRadius=new CornerRadius(handle?4:radius);
  box.BorderThickness=new Thickness(handle&&StyleKey!="ivory"?0:1);
 }
}
