using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static class Symbols {
 static Brush Gold=new SolidColorBrush(Color.FromRgb(221,184,121));
 static Brush Ivory=new SolidColorBrush(Color.FromRgb(255,244,220));
 static Pen Line(Brush tone,double w){
  return new Pen(tone,w){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
 }
 static void Star(DrawingContext dc,double x,double y,double r,Brush Ivory){
  dc.PushTransform(new TranslateTransform(x,y));
  dc.PushTransform(new ScaleTransform(r/5,r/5));
  dc.DrawGeometry(Ivory,null,Geometry.Parse("M0,-5 Q.7,-.7 4.5,0 Q.7,.7 0,5 Q-.7,.7 -4.5,0 Q-.7,-.7 0,-5Z"));
  dc.Pop();dc.Pop();
 }
 public static DrawingImage Art(string name,Brush primary=null,Brush secondary=null){
  Brush Gold=primary??Symbols.Gold,Ivory=secondary??Symbols.Ivory;
  var group=new DrawingGroup();
  using(var dc=group.Open()){
   dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,32,32));
   var gold=Line(Gold,1.8);
   var light=Line(Ivory,1.65);
   Action<string> stroke=p=>dc.DrawGeometry(null,gold,Geometry.Parse(p));
   Action<string> detail=p=>dc.DrawGeometry(null,light,Geometry.Parse(p));
   switch(name){
   case "星轨":
    dc.DrawEllipse(null,gold,new Point(16,16),11,11);
    dc.DrawEllipse(null,light,new Point(16,16),6,6);
    Star(dc,24,8,5,Ivory);Star(dc,16,16,3,Gold);break;
   case "月相":
    stroke("M17,4 A12,12 0 1 0 28,20 A11,11 0 0 1 17,4 Z");
    Star(dc,23,10,5,Ivory);break;
   case "创作":
    stroke("M5,27 L10,13 25,4 28,7 19,22 Z M10,13 L19,22");
    detail("M5,27 L12,20 M20,8 L24,12 M16,28 H28");break;
   case "音乐":
    stroke("M11,23 V8 L26,4 V20 M11,13 L26,9");
    dc.DrawEllipse(null,light,new Point(7,24),4,3);
    dc.DrawEllipse(null,light,new Point(22,21),4,3);break;
   case "长剑":
    stroke("M12,18 L22,5 28,4 27,10 14,20 M7,14 L18,25 M11,21 L5,27");
    detail("M15,17 L24,8 M4,25 L7,28");break;
   case "游戏":
    stroke("M11,8 Q6,7 4.5,14 L2.8,22 Q2,29 8,25 L12,21 H20 L24,25 Q30,29 29.2,22 L27.5,14 Q26,7 21,8 Q16,10 11,8Z");
    detail("M7.5,15 H13 M10.25,12.25 V17.75");
    Star(dc,21.5,15,4.3,Ivory);break;
   case "AI":
    stroke("M16,4 C23,4 23,27 16,28 C9,28 9,5 16,4Z");
    dc.PushTransform(new RotateTransform(56,16,16));
    dc.DrawEllipse(null,gold,new Point(16,16),5.7,14);dc.Pop();
    dc.PushTransform(new RotateTransform(-56,16,16));
    dc.DrawEllipse(null,gold,new Point(16,16),5.7,14);dc.Pop();
    Star(dc,16,16,4.1,Ivory);break;
   case "学习":
    stroke("M16,10 Q10,6 3,7 V24 Q10,23 16,27 Q22,23 29,24 V7 Q22,6 16,10 V27");
    detail("M7,12 L12,13.5 M7,17 L12,18.5 M21,9 V17 L23.5,15 L26,17 V8");break;
   case "临时":
    stroke("M7,4 H25 M7,28 H25 M9,4 C9,14 14,13 14,16 C14,19 9,18 9,28 M23,4 C23,14 18,13 18,16 C18,19 23,18 23,28");
    dc.DrawGeometry(Ivory,null,Geometry.Parse("M12,24 L16,20 20,24 Z M12,9 H20 L16,13Z"));break;
   case "日常":
    stroke("M3,22 H29 M10,26 H22 M8,19 A8,8 0 0 1 24,19 M4,9 L7,12 M28,9 L25,12 M2,17 H4 M28,17 H30");
    Star(dc,16,6,4.5,Ivory);break;
   case "桌面":
    stroke("M6,5 H26 Q29,5 29,8 V20 Q29,23 26,23 H6 Q3,23 3,20 V8 Q3,5 6,5 Z M16,23 V27 M10,27 H22");
    detail("M8,18 L13,13 18,18 21,15 24,18");Star(dc,21,10.5,3.5,Ivory);break;
   case "工具":
    stroke("M7,4 V10 M7,16 V28 M16,4 V18 M16,24 V28 M25,4 V7 M25,13 V28");
    foreach(var c in new[]{new Point(7,13),new Point(16,21),new Point(25,10)})dc.DrawEllipse(null,light,c,3,3);
    break;
   case "cube":case "pin":
    dc.DrawGeometry(name=="pin"?Gold:null,gold,Geometry.Parse("M16,2 28,9 V23 L16,30 4,23 V9Z"));
    dc.DrawGeometry(null,name=="pin"?Line(Brushes.Black,2):light,Geometry.Parse("M4,9 16,16 28,9 M16,16 V30"));
    if(name=="cube")Star(dc,16,9,4,Ivory);break;
   case "plus":stroke("M16,6 V26 M6,16 H26");break;
   default:stroke("M3,9 Q3,6 6,6 H12 L16,10 H26 Q29,10 29,13 V23 Q29,26 26,26 H6 Q3,26 3,23 Z");
    Star(dc,16,18,5,Ivory);break;
   }
  }
  group.Freeze();return new DrawingImage(group);
 }
 public static void Export(){
  int[] sizes={16,24,32,48,64,128,256};
  using(var w=new BinaryWriter(File.Create("Foldspace.ico"))){
   w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)sizes.Length);
   int pos=6+16*sizes.Length;
   foreach(int n in sizes){
    var v=new DrawingVisual();
    using(var dc=v.RenderOpen()){
     dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(25,28,34)),null,new Rect(0,0,n,n),n*.22,n*.22);
     dc.DrawImage(Art("cube"),new Rect(n*.08,n*.08,n*.84,n*.84));
    }
    var bitmap=new RenderTargetBitmap(n,n,96,96,PixelFormats.Pbgra32);bitmap.Render(v);
    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
    using(var stream=new MemoryStream()){
     png.Save(stream);int len=(int)stream.Length;
     w.Write((byte)n);w.Write((byte)n);w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)32);w.Write(len);w.Write(pos);
     long back=w.BaseStream.Position;w.BaseStream.Position=pos;w.Write(stream.ToArray());pos+=len;w.BaseStream.Position=back;
    }
   }
  }
  var strip=new DrawingVisual();
  using(var dc=strip.RenderOpen()){
   dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(25,28,34)),null,new Rect(0,0,720,110));
   int i=0;foreach(var name in new[]{"cube","游戏","AI","学习","临时","日常","桌面","工具","其他"}){
    dc.DrawImage(Art(name),new Rect(19+i*80,16,42,42));
    var t=new FormattedText(i==0?"折叠空间":name,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),13,Ivory,1.0);
    dc.DrawText(t,new Point(40+i*80-t.Width/2,71));i++;
   }
  }
  var sheet=new RenderTargetBitmap(720,110,96,96,PixelFormats.Pbgra32);sheet.Render(strip);
  var output=new PngBitmapEncoder();output.Frames.Add(BitmapFrame.Create(sheet));using(var f=File.Create("icons.png"))output.Save(f);
 }
}
