using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Input;
using System.Xml.Linq;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Diagnostics;

partial class Foldspace : Window {
 AutoSort sorting;
 [ComImport,Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Factory { void GetImage(long size,uint flags,out IntPtr bitmap); }
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
 static extern int SHCreateItemFromParsingName(string path,IntPtr ctx,ref Guid id,out Factory f);
 [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
 [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
 [StructLayout(LayoutKind.Sequential)] struct POINT { public int x,y; }
 internal static string LayoutPath {get;private set;}
 static string file {get{return LayoutPath;}}
 XElement root,active;
 readonly bool previewOnly;
 const int IconLimit=96;
 readonly Dictionary<string,ImageSource> icons=new Dictionary<string,ImageSource>();
 readonly List<string> recentIcons=new List<string>(IconLimit);
 void CacheIcon(string path,ImageSource image){
  if(icons.ContainsKey(path))recentIcons.Remove(path);
  if(recentIcons.Count==IconLimit){
   icons.Remove(recentIcons[0]);recentIcons.RemoveAt(0);
  }
  recentIcons.Add(path);icons[path]=image;
 }
 StackPanel rail=new StackPanel(),panel=new StackPanel();
 Border bar,fly,handle;
 Rect area;
 DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ActiveMs)};
 bool hold,pin,blocked;
 int away;
 XElement pending;
 int delay;
 // The fixed theme palette is shared by all controls on the UI thread.
 static readonly Dictionary<string,Brush> palette=new Dictionary<string,Brush>();
 static Brush Ink(string s){
  Brush brush;
  if(palette.TryGetValue(s,out brush))return brush;
  brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(s));
  brush.Freeze();return palette[s]=brush;
 }
 static string NameOf(XElement e){return (string)e.Attribute("name");}
 static string Target(XElement e){return (string)e.Attribute("target");}
 static TextBlock Text(string s,double size,string color){
 return new TextBlock{Text=s,FontSize=size,Foreground=Ink(color),TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};}
 static Border Box(UIElement child,int radius){
 return new Border{Child=child,CornerRadius=new CornerRadius(radius),Background=Ink("#FA191C22"),BorderBrush=Ink("#49443E"),BorderThickness=new Thickness(1),Padding=new Thickness(6)};}
 const double RowHeight=64;
 // Keep the destination separate from the visible position for rapid wheel input.
 sealed class Glide : ScrollViewer {
  readonly Stopwatch clock=new Stopwatch();
  double start,goal,tangent,velocity;
  const double Duration=230;
  public bool Running {get{return clock.IsRunning;}}
  public Glide(){
   Unloaded+=(s,e)=>Stop();
   IsVisibleChanged+=(s,e)=>{if(!IsVisible&&Running)Finish();};
  }
  void Stop(){
   CompositionTarget.Rendering-=Frame;
   clock.Reset();velocity=0;OpacityMask=null;
  }
  void Finish(){ScrollToVerticalOffset(goal);Stop();}
  public void Seek(double offset){Stop();ScrollToVerticalOffset(offset);}
  public void Slide(double amount){
   double next=Clamp((Running?goal:VerticalOffset)+amount,ScrollableHeight);
   if(Running&&next==goal)return;
   start=VerticalOffset;goal=next;
   if(Math.Abs(goal-start)<.1||!SystemParameters.ClientAreaAnimation){Finish();return;}
   // A bounded cubic keeps momentum without overshooting after a reversal.
   double distance=goal-start;
   tangent=distance*Clamp(velocity/distance,2.5);
   if(!Running){
    double edge=Math.Min(.24,19/Math.Max(1,ActualHeight));
    var fade=new LinearGradientBrush{StartPoint=new Point(.5,0),EndPoint=new Point(.5,1)};
    fade.GradientStops.Add(new GradientStop(Colors.Transparent,0));
    fade.GradientStops.Add(new GradientStop(Colors.Black,edge));
    fade.GradientStops.Add(new GradientStop(Colors.Black,1-edge));
    fade.GradientStops.Add(new GradientStop(Colors.Transparent,1));
    fade.GradientStops[0].Color=fade.GradientStops[3].Color=Colors.Black;OpacityMask=fade;
    CompositionTarget.Rendering+=Frame;
   }
   clock.Restart();
  }
  void Frame(object sender,EventArgs e){Advance(clock.Elapsed.TotalMilliseconds);}
  public void Advance(double milliseconds){
   if(!Running)return;
   double t=milliseconds/Duration;
   if(t>=1){Finish();return;}
   var mask=(LinearGradientBrush)OpacityMask;
   double fraction=Math.Abs((start+(goal-start)*t*t*(3-2*t)+tangent*t*(1-t)*(1-t))/RowHeight);
   double strength=Math.Min(1,Math.Abs(fraction-Math.Round(fraction))*5);
   mask.GradientStops[0].Color=mask.GradientStops[3].Color=Color.FromArgb((byte)(255*(1-strength)),0,0,0);
   double d=goal-start;
   velocity=6*t*(1-t)*d+tangent*(1-t)*(1-3*t);
   ScrollToVerticalOffset(start+d*t*t*(3-2*t)+tangent*t*(1-t)*(1-t));
  }
 }
 Glide sidebar,itemsView;
 int dragTicks,wheelPause;
 Glide Compact(UIElement child,int rows,out Glide viewer){
  viewer=new Glide{Content=child,MaxHeight=RowHeight*Math.Max(1,Math.Min(rows,Math.Floor((area.Height-120)/RowHeight))),
   VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
   CanContentScroll=false,Focusable=false};
  return viewer;
 }
 void Wheel(Glide view,MouseWheelEventArgs e){
  e.Handled=true;
  if(view==null||view.ScrollableHeight<1||positioning)return;
  away=0;pending=null;
  if(view==sidebar){HidePanel();wheelPause=8;}
  view.Slide(-RowHeight*e.Delta/120.0);
 }
 // During native OLE drags the wheel may not reach WPF. Pause at an edge to scroll.
 void DragScroll(){
  if(++dragTicks<9)return;
  dragTicks=0;
  POINT p;if(!GetCursorPos(out p))return;
  if(Orbit){innerArc.DragEdge();if(outerArc!=null)outerArc.DragEdge();return;}
 foreach(var view in new[]{sidebar,itemsView}){
   if(view==null||!view.IsVisible||view.ScrollableHeight<1)continue;
   var local=view.PointFromScreen(new Point(p.x,p.y));
   if(local.X<0||local.X>=view.ActualWidth||local.Y<0||local.Y>=view.ActualHeight)continue;
   int step=local.Y<13?-1:local.Y>view.ActualHeight-13?1:0;
   if(step!=0){Hover(null);view.Slide(step*RowHeight);}
  }
 }
 // Rendering a draft or search result must not resolve an explicit network target.
 static bool CanPreviewIcon(string path){
  const string apps=@"shell:AppsFolder\";
  if(String.IsNullOrEmpty(path))return false;
  if(path.StartsWith(apps,StringComparison.OrdinalIgnoreCase))
   return path.Length>apps.Length&&path.IndexOfAny(new[]{'\\','/',':'},apps.Length)<0;
  if(path.Length<3||path[1]!=':'||(path[2]!='\\'&&path[2]!='/'))return false;
  try{return new DriveInfo(path.Substring(0,3)).DriveType==DriveType.Fixed;}
  catch(ArgumentException){return false;}
  catch(IOException){return false;}
  catch(UnauthorizedAccessException){return false;}
 }
 ImageSource ReadIcon(string path){
 ImageSource image;
 if(icons.TryGetValue(path,out image)){
  recentIcons.Remove(path);recentIcons.Add(path);return image;
 }
 if(!CanPreviewIcon(path))return null;
 Factory f=null;IntPtr h=IntPtr.Zero;
 try{
 if(path.Contains("OpenAI.Codex_")){
 var logo=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"gpt.local.png");
 if(File.Exists(logo)){
 var png=new BitmapImage();png.BeginInit();png.CacheOption=BitmapCacheOption.OnLoad;
 png.DecodePixelWidth=64;png.UriSource=new Uri(logo);png.EndInit();
 png.Freeze();CacheIcon(path,png);return png;
 }}
 var id=typeof(Factory).GUID;
 if(SHCreateItemFromParsingName(path,IntPtr.Zero,ref id,out f)!=0)return null;
 f.GetImage((64L<<32)|64,4,out h);
 var src=Imaging.CreateBitmapSourceFromHBitmap(h,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
 int stride=src.PixelWidth*4;byte[] bytes=new byte[stride*src.PixelHeight];src.CopyPixels(bytes,stride,0);
 image=BitmapSource.Create(src.PixelWidth,src.PixelHeight,96,96,PixelFormats.Bgra32,null,bytes,stride);
 image.Freeze();CacheIcon(path,image);return image;
 }catch{return null;}finally{if(h!=IntPtr.Zero)DeleteObject(h);if(f!=null)Marshal.ReleaseComObject(f);}
 }
 static void AddMenu(ContextMenu m,string label,Action action){
 var mi=new MenuItem{Header=label};mi.Click+=(s,e)=>action();m.Items.Add(mi);}
 ContextMenu Menu(XElement item,ContextMenu existing=null){
 var m=existing??new ContextMenu();
 if(m.Items.Count!=0)return m;
 if(item==null){
  AddMenu(m,"寻星 · 搜索入口…",()=>Dispatcher.BeginInvoke(new Action(()=>FindEntry(true))));
  var searchItem=(MenuItem)m.Items[0];
  m.Opened+=(s,e)=>searchItem.InputGestureText=boundKey=="off"?"":Describe(boundKey);
  m.Items.Add(new Separator());
 }
 m.Opened+=(s,e)=>{hold=true;pending=null;};m.Closed+=(s,e)=>{hold=false;away=0;};
 if(item!=null){
 if(item.Name=="group"){
  AddMenu(m,"更换分组图标…",()=>QuickIcon(item,file));
  AddMenu(m,"重命名",()=>GroupName(item));
 }
 else{
 foreach(var g in new[]{root}.Concat(root.Elements("group"))){
 var dest=g;if(dest==item.Parent)continue;
 AddMenu(m,dest==root?"移到常用":"移到 · "+NameOf(dest),()=>{if(Place(item,dest,null,false))Save();});
 }}
 AddMenu(m,"移除入口…",()=>{
 hold=true;
 if(MessageBox.Show(this,"从侧边栏移除「"+NameOf(item)+"」"+(item.Name=="group"?"及其入口":"")+"？原文件不会删除。","Foldspace",MessageBoxButton.YesNo)==MessageBoxResult.Yes){item.Remove();Save();}
 hold=false;});
 m.Items.Add(new Separator());}
 AddMenu(m,"桌面整理与复原…",()=>{if(sorting!=null)sorting.Open(false);});
 AddMenu(m,"设置中心…",()=>Settings());
 AddMenu(m,"新建分组…",()=>GroupName(null));
 AddMenu(m,pin?"取消固定":"固定侧栏",()=>{pin=!pin;Build();Reveal();});
 AddMenu(m,"退出 Foldspace",Close);return m;
 }
 void GroupName(XElement item){
 hold=true;
 var dlg=new Window{Owner=this,Title="分组名称",Width=280,Height=138,WindowStartupLocation=WindowStartupLocation.CenterScreen,ResizeMode=ResizeMode.NoResize};
 var stack=new StackPanel{Margin=new Thickness(12)};
 var input=new TextBox{Text=item==null?"":NameOf(item),MaxLength=16,Padding=new Thickness(4)};
 var ok=new Button{Content="保存",IsDefault=true,Margin=new Thickness(0,8,0,0)};
 ok.Click+=(s,e)=>{if(input.Text.Trim().Length>0)dlg.DialogResult=true;};
 stack.Children.Add(input);stack.Children.Add(ok);dlg.Content=stack;dlg.Loaded+=(s,e)=>input.Focus();
 if(dlg.ShowDialog()==true){if(item==null){item=new XElement("group");root.Add(item);}item.SetAttributeValue("name",input.Text.Trim());Save();}
 hold=false;
 }
 void Save(){
 try{FirstRun.Save(file,root);}
 catch(Exception ex){Diagnostics.Record(Diagnostics.Event.设置保存失败);MessageBox.Show("保存失败："+ex.Message);try{root=FirstRun.Read(file);}catch{MessageBox.Show("磁盘布局不可读，当前更改仅保留在内存中。");}}
 Build();Reveal();
 }
 XElement moving,hover;
 Border mark;
 int hoverTicks;
 // Draw over the target instead of resizing its border under the pointer.
 sealed class DropHint : Adorner {
  readonly Pen line;
  public readonly Thickness Edge;
  public DropHint(Border tile,Thickness edge,Brush accent):base(tile){
   Edge=edge;IsHitTestVisible=false;
   line=new Pen(accent,2){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
   line.Freeze();
  }
  protected override void OnRender(DrawingContext dc){
   var size=AdornedElement.RenderSize;
   double w=size.Width,h=size.Height;
   if(w<20||h<20)return;
   if(Edge.Left==1){
    dc.PushOpacity(.13);dc.DrawRoundedRectangle(line.Brush,null,new Rect(size),11,11);dc.Pop();
    dc.DrawRoundedRectangle(null,line,new Rect(2,2,w-4,h-4),11,11);return;
   }
   bool row=Edge.Top+Edge.Bottom>0;
   double x=Edge.Left>0?2:w-2,y=Edge.Top>0?2:h-2;
   var a=row?new Point(10,y):new Point(x,10);
   var z=row?new Point(w-10,y):new Point(x,h-10);
   dc.DrawLine(line,a,z);dc.DrawEllipse(line.Brush,null,a,2.5,2.5);dc.DrawEllipse(line.Brush,null,z,2.5,2.5);
  }
 }
 DropHint hint;
 AdornerLayer hintLayer;
 void TargetGone(object sender,RoutedEventArgs e){
  if(sender==mark){Highlight(null,new Thickness());Hover(null);}
 }
 void Highlight(Border b,Thickness edge){
  if(b==mark&&(b==null||hint.Edge==edge))return;
  if(mark!=null){
   mark.Unloaded-=TargetGone;hintLayer.Remove(hint);
   mark=null;hintLayer=null;hint=null;
  }
  if(b==null)return;
  hintLayer=AdornerLayer.GetAdornerLayer(b);
  if(hintLayer==null)return;
  mark=b;hint=new DropHint(b,edge,Ink(Accent));
  mark.Unloaded+=TargetGone;hintLayer.Add(hint);
 }
 static Thickness InsertionEdge(bool vertical,bool after){
  if(vertical)return after?new Thickness(0,0,0,3):new Thickness(0,3,0,0);
  return after?new Thickness(0,0,3,0):new Thickness(3,0,0,0);
 }
 static bool DropAfter(Border tile,Point p,bool vertical){
  return vertical?p.Y>=tile.ActualHeight/2:p.X>=tile.ActualWidth/2;
 }
 void Hover(XElement g){
 if(hover==g)return;
 hover=g;hoverTicks=6;
 }
 void AdvanceHover(){
 if(hover!=null&&--hoverTicks==0)Expand(hover);
 }
 bool Place(XElement item,XElement dest,XElement anchor,bool after){
 if(item==null||item==anchor||item.Name!="item"||dest==null)return false;
 if(anchor!=null&&anchor.Parent!=dest)return false;
 if(dest.Elements("item").Any(x=>x!=item&&String.Equals(Target(x),Target(item),StringComparison.OrdinalIgnoreCase)))return false;
 if(item.Parent!=null)item.Remove();
 if(anchor!=null){if(after)anchor.AddAfterSelf(item);else anchor.AddBeforeSelf(item);}
 else if(dest==root&&root.Element("group")!=null)root.Element("group").AddBeforeSelf(item);
 else dest.Add(item);
 return true;
 }
 void DragSource(Border b,XElement item){
 Point down=new Point();bool armed=false;
 b.MouseLeftButtonDown+=(s,e)=>{
 if(moving!=null)return;
 down=e.GetPosition(this);armed=b.CaptureMouse();e.Handled=true;
 };
 b.LostMouseCapture+=(s,e)=>{armed=false;};
 b.MouseMove+=(s,e)=>{
 if(!armed||e.LeftButton!=MouseButtonState.Pressed)return;
 Point p=e.GetPosition(this);
 if(Math.Abs(p.X-down.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(p.Y-down.Y)<SystemParameters.MinimumVerticalDragDistance)return;
 armed=false;b.ReleaseMouseCapture();pending=null;moving=item;b.Opacity=.42;
 try{
 // Only the in-process reference is moved. Never expose a source file to Explorer.
 DragDrop.DoDragDrop(this,new DataObject("Foldspace.Entry",NameOf(item)),DragDropEffects.Move);
 }finally{
 b.Opacity=1;moving=null;pending=null;Hover(null);Highlight(null,new Thickness());away=0;
 }
 };
 b.MouseLeftButtonUp+=(s,e)=>{
 if(!armed)return;
 armed=false;b.ReleaseMouseCapture();e.Handled=true;pending=null;
 var p=e.GetPosition(b);
 if(new Rect(b.RenderSize).Contains(p))Launch(item);
 };
 }
 void DropOn(Border b,XElement dest,XElement anchor=null,bool side=false){
 // The persistent bar must not retain the layout replaced by a settings save.
 if(b==bar)dest=null;
 bool isGroup=anchor==null&&side;
 b.AllowDrop=true;
 b.DragOver+=(s,e)=>{
 var parent=dest??root;
 e.Handled=true;away=0;pending=null;
 bool local=moving!=null;
 if(!local&&!e.Data.GetDataPresent(DataFormats.FileDrop)){e.Effects=DragDropEffects.None;Hover(null);Highlight(null,new Thickness());return;}
 Hover(isGroup?dest:null);
 bool duplicate=local&&parent.Elements("item").Any(x=>x!=moving&&String.Equals(Target(x),Target(moving),StringComparison.OrdinalIgnoreCase));
 e.Effects=duplicate||moving!=null&&moving==anchor?DragDropEffects.None:local?DragDropEffects.Move:DragDropEffects.Link;
 if(e.Effects==DragDropEffects.None){Highlight(null,new Thickness());return;}
 if(anchor==null){
 if(isGroup)Highlight(b,new Thickness(1));
 else Highlight(null,new Thickness());
 }else{
 Highlight(b,InsertionEdge(side,DropAfter(b,e.GetPosition(b),side)));
 }
 };
 b.DragLeave+=(s,e)=>{if(mark==b)Highlight(null,new Thickness());if(isGroup&&hover==dest)Hover(null);};
 b.Drop+=(s,e)=>{
 var parent=dest??root;
 e.Handled=true;Hover(null);Highlight(null,new Thickness());pending=null;
 bool after=DropAfter(b,e.GetPosition(b),side);
 bool local=moving!=null,changed=false;
 if(local)changed=Place(moving,parent,anchor,after);
 else{
 var insertion=anchor;var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
 if(paths!=null)foreach(var path in paths){
 var label=Directory.Exists(path)?new DirectoryInfo(path).Name:Path.GetFileNameWithoutExtension(path);
 var entry=new XElement("item",new XAttribute("target",path),new XAttribute("name",String.IsNullOrEmpty(label)?path:label));
 if(Place(entry,parent,insertion,after)){changed=true;if(insertion!=null&&after)insertion=entry;}
 }}
 e.Effects=changed?(local?DragDropEffects.Move:DragDropEffects.Link):DragDropEffects.None;
 if(changed){Save();if(parent!=root&&parent.Parent==root)Expand(parent);}
 };
 }
 void Launch(XElement e){
 string path=Target(e);
 try{
 if(path.StartsWith(@"shell:AppsFolder\")){
 dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
 dynamic app=shell.NameSpace("shell:AppsFolder").ParseName(path.Substring(17));
 if(app==null)throw new Exception("开始菜单中已找不到该应用。");
 app.InvokeVerb();
 }else Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
 HidePanel();if(!pin)Collapse();blocked=true;
 }catch(Exception ex){MessageBox.Show(this,ex.Message,"未能启动 "+NameOf(e));}
 }
 Border Tile(XElement e,bool side){
 bool group=e.Name=="group";
 var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
 var b=new Border{Tag=e,Width=side?62:76,Height=64,CornerRadius=new CornerRadius(11),Child=stack,Background=Brushes.Transparent};
 if(!previewOnly){
  b.Cursor=Cursors.Hand;b.ToolTip=NameOf(e);b.ContextMenu=new ContextMenu();
  b.ContextMenuOpening+=(s,args)=>{Menu(e,b.ContextMenu);};
 }
 var icon=EntryArt(e);
 if(group)stack.Children.Add(new Image{Source=icon,Width=30,Height=30});
 else if(icon!=null)stack.Children.Add(AppIcon(icon));
 else{
 var name=NameOf(e);
 stack.Children.Add(Text(name.Substring(0,1),23,Accent));}
 string caption=NameOf(e);
 switch(caption){
 case "Counter-Strike 2": caption="CS2";break;
 case "放松时光：与你共享Lo-Fi故事":caption="放松时光";break;
 case "Left 4 Dead 2":caption="求生之路 2";break;
 case "犹格索托斯的庭院":caption="犹格的庭院";break;
 case "酒鬼女神的酒诡":caption="酒鬼女神";break;
 case "完美世界竞技平台":caption="完美世界";break;
 case "Ubisoft Connect":caption="Ubisoft";break;
 case "Microsoft Whiteboard":caption="白板";break;
 case "Microsoft To Do":caption="To Do";break;
 case "IDLE (Python 3.13 64-bit)":caption="Python IDLE";break;
 case "SOLIDWORKS 2020":caption="SolidWorks";break;
 case "eDrawings 2020 x64 Edition":caption="eDrawings";break;
 }
 var label=Text(caption,11.5,Caption);label.Margin=new Thickness(2,3,2,0);stack.Children.Add(label);
 if(Glass&&!previewOnly)Glaze.Lens(b);
 else if(Ghost){
  b.CornerRadius=new CornerRadius(19);b.Padding=new Thickness(0);
  b.Child=null;
  b.Child=new Border{Child=stack,Margin=new Thickness(3,2,3,2),CornerRadius=new CornerRadius(18),Background=Rest,BorderBrush=Ink("#33E3EDFF"),BorderThickness=new Thickness(1)};
 }else if(StyleKey=="obsidian")b.CornerRadius=new CornerRadius(6);
 if(previewOnly)return b;
 b.MouseEnter+=(s,a)=>{if(!Glass){if(Ghost)((Border)b.Child).Background=Over;else b.Background=Over;}if(moving!=null)return;if(side){pending=e;delay=active==null?3:7;}else pending=null;};
 b.MouseLeave+=(s,a)=>{if(!Glass){if(Ghost)((Border)b.Child).Background=Rest;else b.Background=Brushes.Transparent;}if(pending==e)pending=null;};
 if(group)b.MouseLeftButtonUp+=(s,a)=>{pending=null;Expand(e);};
 if(group)DropOn(b,e,null,true);else{DragSource(b,e);DropOn(b,e.Parent,e,side||Orbit);}return b;
 }
 void HidePanel(){
  OrbitClose();active=null;fly.Visibility=Visibility.Collapsed;
  if(itemsView!=null){
   if(fly.Child is Border)((Border)fly.Child).Child=null;
   fly.Child=null;panel.Children.Clear();itemsView=null;
  }
 }
 Grid GroupScroll(Glide view){
  var box=new Grid();
  box.Children.Add(view);
  var track=new Grid{Width=10,HorizontalAlignment=HorizontalAlignment.Right,
   Margin=new Thickness(0,5,-5,5),Background=Brushes.Transparent,Cursor=Cursors.Hand};
  var line=new Border{Width=2,CornerRadius=new CornerRadius(2),Background=Ink("#40"+Accent.Substring(1))};
  var thumb=new Border{Width=3,VerticalAlignment=VerticalAlignment.Top,CornerRadius=new CornerRadius(2),Background=Ink("#CE"+Accent.Substring(1))};
  track.Children.Add(line);track.Children.Add(thumb);box.Children.Add(track);
  Action sync=()=>{
   bool show=view.ScrollableHeight>0&&view.ExtentHeight>0;
   track.Visibility=show?Visibility.Visible:Visibility.Hidden;
   if(!show)return;
   double height=track.ActualHeight;
   thumb.Height=Math.Min(height,Math.Max(18,height*view.ViewportHeight/view.ExtentHeight));
   thumb.Margin=new Thickness(0,(height-thumb.Height)*view.VerticalOffset/view.ScrollableHeight,0,0);
  };
  view.ScrollChanged+=(s,e)=>sync();
  track.SizeChanged+=(s,e)=>sync();
  view.Loaded+=(s,e)=>sync();
  double grab=0;
  Action<double> seek=y=>{
   double span=track.ActualHeight-thumb.Height;
   if(span>0)view.Seek(Clamp(y-grab,span)*view.ScrollableHeight/span);
  };
  Action glow=()=>thumb.Background=Ink((track.IsMouseOver||track.IsMouseCaptured?"#FF":"#CE")+Accent.Substring(1));
  track.MouseEnter+=(s,e)=>glow();track.MouseLeave+=(s,e)=>glow();
  track.MouseLeftButtonDown+=(s,e)=>{
   double y=e.GetPosition(track).Y,offset=y-thumb.Margin.Top;
   grab=offset>=0&&offset<=thumb.Height?offset:thumb.Height/2;
   pending=null;hold=track.CaptureMouse();seek(y);e.Handled=true;
  };
  track.MouseMove+=(s,e)=>{if(track.IsMouseCaptured)seek(e.GetPosition(track).Y);};
  track.MouseLeftButtonUp+=(s,e)=>{if(track.IsMouseCaptured){track.ReleaseMouseCapture();e.Handled=true;}};
  track.LostMouseCapture+=(s,e)=>{hold=false;away=0;glow();};
  return box;
 }
 void Expand(XElement group){
 if(active==group)return;active=group;if(Orbit){OrbitExpand(group);return;}panel.Children.Clear();
 var title=Heading(NameOf(group)+"   /   "+group.Elements().Count(),13);title.Margin=new Thickness(10,8,10,8);title.TextAlignment=TextAlignment.Left;panel.Children.Add(title);
 var row=new WrapPanel{Width=228};foreach(var e in group.Elements())row.Children.Add(Tile(e,false));
 if(row.Children.Count==0)row.Children.Add(Heading("  拖入文件或快捷方式",13));
 panel.Children.Add(GroupScroll(Compact(row,3,out itemsView)));DropOnPanel(group);
 fly.Visibility=Visibility.Visible;
 if(!previewOnly&&moving==null&&hover==null&&SystemParameters.ClientAreaAnimation){
  fly.Child.Opacity=.55;Fade(fly.Child,1,125);
 }
 }
 void DropOnPanel(XElement group){
 // The drop target is rebuilt with the group so it never keeps an older destination.
 var inner=new Border{Background=Brushes.Transparent,Padding=new Thickness(6)};fly.Padding=new Thickness(0);if(fly.Child is Border)((Border)fly.Child).Child=null;fly.Child=null;inner.Child=panel;DropOn(inner,group);fly.Child=inner;
 }
 bool Glass {get{return (string)root.Attribute("theme")=="glaze";}}
 void Build(){
 ResetFold();
 if(!previewOnly){
  var targets=new HashSet<string>(root.Descendants("item").Select(Target),StringComparer.OrdinalIgnoreCase);
  foreach(var key in icons.Keys.Where(k=>!targets.Contains(k)).ToArray()){
   icons.Remove(key);recentIcons.Remove(key);
  }
  var art=new HashSet<string>(root.Descendants().Attributes("art").Select(a=>a.Value));
  foreach(var key in artwork.Keys.Where(k=>!art.Contains(k)).ToArray())artwork.Remove(key);
 }
 Skin(bar);Skin(fly);Skin(handle,true);
 pending=null;HidePanel();rail.Children.Clear();wheelPause=0;
 if(Orbit){sidebar=null;OrbitBuild();return;}
 bar.Child=rail;bar.Padding=new Thickness(6);sky=null;innerArc=null;hub=null;orbitTitle=null;
 var top=new Border{Height=32,Background=Brushes.Transparent,Child=new Image{Width=22,Height=22,Source=Symbol(pin?"pin":"cube")}};if(Ghost){top.Background=Rest;top.CornerRadius=new CornerRadius(14);}MakeGrip(top,true);rail.Children.Add(top);
 double offset=sidebar==null?0:sidebar.VerticalOffset;
 var list=new StackPanel();
 foreach(var e in root.Elements())list.Children.Add(Tile(e,true));
 rail.Children.Add(Compact(list,5,out sidebar));
 if(offset>0)sidebar.ScrollToVerticalOffset(offset);
 var plus=new Border{Height=28,Background=Brushes.Transparent,Child=new Image{Width=22,Height=22,Source=Symbol("plus")}};if(Ghost){plus.Background=Rest;plus.CornerRadius=new CornerRadius(14);}plus.Cursor=Cursors.Hand;plus.ToolTip="新建分组 · 右键更多";plus.MouseLeftButtonUp+=(s,e)=>GroupName(null);rail.Children.Add(plus);
 bar.ContextMenu=Menu(null);handle.ContextMenu=Menu(null);
 }
 void Reveal(){
 if(quiet)return;
  Cadence(true);
 if(Orbit&&sky!=null&&(folding||bar.Visibility!=Visibility.Visible)){
  if(!folding)sky.Opacity=0;
  folding=false;sky.IsHitTestVisible=true;Fade(sky,1,215);
 }
 away=0;bar.Visibility=Visibility.Visible;handle.Opacity=.5;
 }
 void Collapse(){ResetFold();wheelPause=0;pending=null;HidePanel();bar.Visibility=Visibility.Collapsed;handle.Opacity=1;edgeWait.Reset();Cadence(false);}
 const int ActiveMs=40,IdleMs=500;
 // MouseEnter and drag events wake the controls between the idle safety checks.
 void Cadence(bool interactive){
  var interval=TimeSpan.FromMilliseconds(interactive?ActiveMs:IdleMs);
  if(timer.Interval==interval)return;
  timer.Interval=interval;
  screenTicks=0;
 }
 void OutsideBar(){
  if(away<13)away++;
  if(away<13)return;
  if(!pin){if(Orbit)FoldAway();else Collapse();return;}
  if(active!=null)HidePanel();
  Cadence(false);
 }
 void WakeBar(){
  if(!inSettings&&!quiet&&bar.IsVisible){away=0;Cadence(true);}
 }
 bool dockLeft,positioning;
 double fraction=.5;
 static double Clamp(double n,double max){return Math.Max(0,Math.Min(n,max));}
 void UpdateWorkArea(Rect next){
  if(next.IsEmpty||next.Width<Width||next.Height<handle.Height||next==area)return;
  bool resize=next.Height!=area.Height;
  if(hwnd!=IntPtr.Zero)FullScreen.Display(hwnd,true);
  area=next;Top=area.Top;Height=area.Height;
  // Rail scroll limits depend on the available height. Preserve the user's side and ratio.
  if(resize&&!Orbit)Build();
  ArrangeDock();
 }
 void CheckWorkArea(){
  var actual=PrimaryWorkArea.Read(this);
  if(actual.IsEmpty)throw new Exception("primary work area");
  var layout=(string)root.Attribute("layout");
  bool side=dockLeft;
  double ratio=fraction;
  foreach(var kind in new[]{"rail","orbit"}){
   root.SetAttributeValue("layout",kind);Build();
   foreach(bool left in new[]{false,true}){
    dockLeft=left;fraction=.75;
    UpdateWorkArea(new Rect(0,0,2048,1232));
    var smaller=new Rect(0,0,2048/1.25,1476/1.25);
    UpdateWorkArea(smaller);UpdateLayout();
    if(Math.Abs(Left-(left?0:smaller.Right-Width))>1||Math.Abs(Height-smaller.Height)>1||
       fraction!=.75||dockLeft!=left||handle.Margin.Top+handle.ActualHeight>Height+1)
     throw new Exception("work area change "+kind);
    UpdateWorkArea(new Rect(12,32,1400,800));UpdateLayout();
    if(Math.Abs(Top-32)>1||Math.Abs(Left-(left?12:1412-Width))>1)throw new Exception("work area offset");
   }
  }
  root.SetAttributeValue("layout",layout);dockLeft=side;fraction=ratio;
  UpdateWorkArea(actual);Build();ArrangeDock();UpdateLayout();
 }
 void ArrangeDock(){
  Left=dockLeft?area.Left:area.Right-Width;
  double y=Height*fraction;
  foreach(var b in new[]{bar,fly,handle}){
   b.VerticalAlignment=VerticalAlignment.Top;
   b.HorizontalAlignment=dockLeft?HorizontalAlignment.Left:HorizontalAlignment.Right;
   double offset=b==handle?0:b==bar?12:bar.ActualWidth+22;
   double scale=VisualTreeHelper.GetDpi(this).DpiScaleY;
   double top=Math.Floor(Clamp(y-b.ActualHeight/2,Height-b.ActualHeight)*scale)/scale;
   b.Margin=new Thickness(dockLeft?offset:0,top,dockLeft?0:offset,0);
  }
 }
 void StoreDock(){
  root.SetAttributeValue("side",dockLeft?"left":"right");
  root.SetAttributeValue("heightRatio",fraction);
  Save();
 }
 void RestoreDock(){
  dockLeft=(string)root.Attribute("side")=="left";
  double ratio;
  fraction=Double.TryParse((string)root.Attribute("heightRatio"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out ratio)&&!Double.IsNaN(ratio)?Clamp(ratio,1):.5;
  ArrangeDock();
 }
 static bool DockSide(double relativeX,bool left){
  return relativeX < (left?32:-32);
 }
 static double SnapHeight(double y,double height,bool fine,ref bool snapped){
  snapped=!fine&&Math.Abs(y-height/2)<=(snapped?22:11);
  return snapped?.5:Clamp(y,height)/height;
 }
 void CheckInteraction(){
  if(CanPreviewIcon(@"\\example.invalid\share\demo")||CanPreviewIcon("https://example.invalid")||
     CanPreviewIcon(@"shell:AppsFolder\..\share")||!CanPreviewIcon(@"shell:AppsFolder\Sample!App")||
     !CanPreviewIcon(Environment.SystemDirectory))throw new Exception("icon preview scope");
  bool snap=false;
  if(SnapHeight(490,1000,false,ref snap)!=.5||SnapHeight(518,1000,false,ref snap)!=.5||
     SnapHeight(525,1000,false,ref snap)!=.525||SnapHeight(501,1000,true,ref snap)!=.501)
   throw new Exception("dock snap");
  if(DockSide(-15,false)||!DockSide(-40,false)||!DockSide(16,true)||DockSide(42,true))
   throw new Exception("side threshold");
  var saved=(string)root.Attribute("edgeDelay");
  root.SetAttributeValue("edgeDelay",null);
  if(EdgeDelay!=100)throw new Exception("default dwell");
  root.SetAttributeValue("edgeDelay",0);
  if(EdgeDelay!=0)throw new Exception("instant dwell");
  root.SetAttributeValue("edgeDelay",saved);
  var tile=((StackPanel)sidebar.Content).Children.OfType<Border>().FirstOrDefault(t=>t.Tag!=null);
  if(tile==null)return;
  var bounds=tile.RenderSize;
  foreach(bool vertical in new[]{false,true})foreach(bool after in new[]{false,true}){
   var point=after?new Point(bounds.Width-1,bounds.Height-1):new Point(1,1);
   if(DropAfter(tile,point,vertical)!=after)throw new Exception("drop direction");
   Highlight(tile,InsertionEdge(vertical,after));UpdateLayout();
   if(hint==null||hint.IsHitTestVisible||tile.RenderSize!=bounds||tile.BorderThickness!=new Thickness())
    throw new Exception("drop indicator");
  }
  Highlight(tile,new Thickness(1));UpdateLayout();
  Highlight(null,new Thickness());
  if(hint!=null||mark!=null||hintLayer!=null)throw new Exception("stale drop indicator");
 }
 readonly Border centerGuide=new Border{Height=2,Width=46,CornerRadius=new CornerRadius(1),
  IsHitTestVisible=false,Visibility=Visibility.Collapsed,Margin=new Thickness(9,0,9,0)};
 void MakeGrip(FrameworkElement grip,bool diamond){
  Point start=new Point();double origin=0;bool changed=false,initialLeft=false,snapped=false;
  grip.ToolTip=(diamond?"拖动调整位置 · 单击固定":"拖动调整位置 · 右键换边")+"\n按住 Shift 拖动可取消居中吸附";
  grip.Cursor=Cursors.SizeAll;
  grip.MouseLeftButtonDown+=(sender,args)=>{
   start=PointToScreen(args.GetPosition(this));initialLeft=dockLeft;
   origin=fraction;changed=snapped=false;pending=null;HidePanel();
   positioning=grip.CaptureMouse();args.Handled=true;
  };
  grip.MouseMove+=(sender,args)=>{
   if(!positioning||!grip.IsMouseCaptured)return;
   var now=PointToScreen(args.GetPosition(this));
   Vector delta=PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice.Transform(now-start);
   if(!changed&&Math.Abs(delta.Y)<4&&Math.Abs(delta.X)<4)return;
   changed=true;
   dockLeft=DockSide(Left+args.GetPosition(this).X-area.Left-area.Width/2,dockLeft);
   double offset=origin*Height;
   if(!diamond)offset=Math.Max(46,Math.Min(Height-46,offset));
   else offset=Math.Max(bar.ActualHeight/2,Math.Min(Height-bar.ActualHeight/2,offset));
   fraction=SnapHeight(offset+delta.Y,Height,(Keyboard.Modifiers&ModifierKeys.Shift)!=0,ref snapped);
   centerGuide.HorizontalAlignment=dockLeft?HorizontalAlignment.Left:HorizontalAlignment.Right;
   centerGuide.Background=Ink(Accent);
   centerGuide.Visibility=snapped?Visibility.Visible:Visibility.Collapsed;
   ArrangeDock();
  };
  grip.LostMouseCapture+=(sender,args)=>{
   centerGuide.Visibility=Visibility.Collapsed;
   if(positioning){positioning=false;dockLeft=initialLeft;fraction=origin;ArrangeDock();}
  };
  grip.MouseLeftButtonUp+=(sender,args)=>{
   if(!positioning)return;
   positioning=false;grip.ReleaseMouseCapture();args.Handled=true;
   if(changed)StoreDock();
   else if(diamond){pin=!pin;Build();}
   Reveal();away=-15;
  };
 }
 bool quiet;
 IntPtr hwnd;
 int screenTicks;
 readonly DesktopFollower follower=new DesktopFollower();
 bool fullscreenQuiet;
 void SetQuiet(bool value,bool fullscreen=false){
  if(fullscreenQuiet!=fullscreen){
   fullscreenQuiet=fullscreen;
   Diagnostics.Record(fullscreen?Diagnostics.Event.全屏静默:Diagnostics.Event.静默解除);
  }
  if(quiet==value)return;
  quiet=value;
  if(hwnd!=IntPtr.Zero)BindSearch(value?"off":Chord(root));
  if(value){
   if(finder!=null)finder.Close();
   Collapse();handle.Visibility=Visibility.Collapsed;
  }else{
   handle.Visibility=Visibility.Visible;blocked=true;
   if(pin)Reveal();
  }
 }
 void Tick(){
  if(inSettings)return;
  if(Orbit&&!positioning&&mirror!=dockLeft)Build();
  if(!hold&&!positioning&&moving==null&&--screenTicks<=0){
   screenTicks=timer.Interval.TotalMilliseconds==ActiveMs?4:1;
   UpdateWorkArea(PrimaryWorkArea.Read(this));
   if(EnabledOption("follow")&&follower.Away(hwnd)){SetQuiet(true);return;}
   bool full=EnabledOption("quiet")&&FullScreen.Active(hwnd);SetQuiet(full,full);
  }
  if(quiet)return;
 if(hold||positioning||finder!=null)return;AdvanceHover();if(moving!=null){DragScroll();return;}dragTicks=0;if(hover!=null)return;
 POINT p;if(!GetCursorPos(out p))return;
 var pos=PointFromScreen(new Point(p.x,p.y));
 double x=dockLeft?pos.X:Width-pos.X;bool edge=x>=0&&x<=10&&Math.Abs(pos.Y-handle.Margin.Top-46)<53;
 if(!edge){blocked=false;edgeWait.Reset();}
 if(edge&&!blocked){
  Cadence(true);
  if(!edgeWait.IsRunning||Math.Abs(pos.Y-edgeStartY)>9){
   edgeStartY=pos.Y;edgeWait.Restart();
  }
  if(bar.IsVisible||edgeWait.ElapsedMilliseconds>=EdgeDelay)Reveal();
  return;
 }
 if(bar.Visibility!=Visibility.Visible){Cadence(false);return;}
 if(folding)return;
 if(wheelPause>0){
   pending=null;
   if(!sidebar.Running&&--wheelPause==0&&sidebar.IsMouseOver){
    var tile=((StackPanel)sidebar.Content).Children.OfType<Border>().FirstOrDefault(t=>t.IsMouseOver);
    if(tile!=null){pending=(XElement)tile.Tag;delay=1;}
   }
  }
  if(pending!=null&&--delay<=0){var e=pending;pending=null;if(e.Name=="group")Expand(e);else HidePanel();}
 if(Orbit){
  var p2=Mouse.GetPosition(sky);
  double dx=dockLeft?p2.X:350-p2.X,dy=p2.Y-300;
  if(dx>=-14&&dx*dx+dy*dy<=Math.Pow(active==null?229:336,2)){WakeBar();return;}
  OutsideBar();return;
 }
 bool inside=x>=0&&x<=bar.ActualWidth+20&&pos.Y>=bar.Margin.Top-12&&pos.Y<=bar.Margin.Top+bar.ActualHeight+12;
 bool bridge=active!=null&&x<=bar.ActualWidth+fly.ActualWidth+25&&x>=bar.ActualWidth+12&&pos.Y>=Math.Min(bar.Margin.Top,fly.Margin.Top)-10&&pos.Y<=Math.Max(bar.Margin.Top+bar.ActualHeight,fly.Margin.Top+fly.ActualHeight)+10;
 if(inside||bridge){WakeBar();return;}
 OutsideBar();
 }
 public Foldspace(bool test,bool login,XElement draft=null){
 previewOnly=draft!=null;
 root=draft??FirstRun.Read(file);
 if(test)root.SetAttributeValue("layout","rail");
 area=SystemParameters.WorkArea;Width=380;Height=area.Height;Left=area.Right-Width;Top=area.Top;
 Title="Foldspace "+Diagnostics.Version;WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
 ShowInTaskbar=false;Topmost=true;ShowActivated=false;ResizeMode=ResizeMode.NoResize;
 FontFamily=new FontFamily("Microsoft YaHei UI");UseLayoutRounding=false;SnapsToDevicePixels=true;
 var grid=new Grid();Content=grid;
 handle=new Border{Background=Ink("#E1BD80"),Width=6,Height=92,CornerRadius=new CornerRadius(3),HorizontalAlignment=HorizontalAlignment.Right,Cursor=Cursors.Hand};
 MakeGrip(handle,false);
 // Input on the handle wakes the sidebar immediately; the slower timer covers the edge margin.
 handle.MouseEnter+=(s,e)=>{if(!inSettings&&!bar.IsVisible&&!quiet&&!hold&&!positioning){
  Cadence(true);Tick();
 }};
 grid.Children.Add(handle);handle.AllowDrop=true;handle.DragOver+=(s,e)=>{Reveal();e.Effects=DragDropEffects.None;e.Handled=true;};
 bar=Box(rail,17);fly=Box(null,17);
 foreach(var b in new[]{bar,fly}){b.HorizontalAlignment=HorizontalAlignment.Right;b.VerticalAlignment=VerticalAlignment.Center;grid.Children.Add(b);}
 foreach(var part in new[]{bar,fly,handle})part.SizeChanged+=(s,e)=>ArrangeDock();RestoreDock();
 if(previewOnly)return;
 grid.Children.Add(centerGuide);
 handle.MouseLeave+=(s,e)=>{edgeWait.Reset();blocked=false;};
 bar.MouseEnter+=(s,e)=>WakeBar();
 bar.PreviewDragEnter+=(s,e)=>WakeBar();
 bar.PreviewMouseWheel+=(s,e)=>{if(!Orbit)Wheel(sidebar,e);};fly.PreviewMouseWheel+=(s,e)=>Wheel(itemsView,e);DropOn(bar,root);Build();if(login)Collapse();else Reveal();away=-65;
 KeyDown+=(s,e)=>{if(e.Key==Key.Escape){pin=false;Collapse();}};
 timer.Tick+=(s,e)=>Tick();
 Loaded+=async (s,e)=>{
 Diagnostics.Ready();
 if(login&&!test)UpdateWorkArea(PrimaryWorkArea.Read(this));
 if(!test){Application.Current.ShutdownMode=ShutdownMode.OnMainWindowClose;hwnd=new WindowInteropHelper(this).Handle;FullScreen.Display(hwnd,true);bool full=EnabledOption("quiet")&&FullScreen.Active(hwnd);SetQuiet(full,full);sorting=new AutoSort(this,file);InitSearch();if(welcome){Collapse();handle.Visibility=Visibility.Collapsed;await System.Threading.Tasks.Task.Yield();Settings(false,true);handle.Visibility=quiet?Visibility.Collapsed:Visibility.Visible;}timer.Start();return;}
 if(checkOpening){Settings(false,true);Close();return;} await System.Threading.Tasks.Task.Delay(150); var groups=root.Elements("group").ToList();
 Diagnostics.Verify(Path.GetDirectoryName(file));
 CheckWorkArea();
 CheckFinder();
 var sample=root;root=XElement.Parse("<layout><item name='GPT' target='mock'/><group name='AI'><item name='Demo' target='demo'/></group></layout>");var original=new XElement(root);
var ai=root.Elements("group").First(g=>NameOf(g)=="AI");
CheckQuickIcon(ai);
var gpt=root.Elements("item").First(g=>NameOf(g)=="GPT");
var first=ai.Elements().First();
var lazyMenu=Tile(gpt,true).ContextMenu;
if(lazyMenu.Items.Count!=0)throw new Exception("eager menu");
Menu(gpt,lazyMenu);Menu(gpt,lazyMenu);
if(lazyMenu.Items.Count!=8||(string)((MenuItem)lazyMenu.Items[0]).Header!="移到 · AI")throw new Exception("lazy menu");
Hover(ai);for(int tick=0;tick<5;tick++)AdvanceHover();
if(active==ai)throw new Exception("early");
Hover(null);AdvanceHover();if(active==ai)throw new Exception("cancel");
Hover(ai);for(int tick=0;tick<6;tick++)AdvanceHover();Hover(null);
if(active!=ai||!Place(gpt,ai,first,false)||ai.Elements().First()!=gpt)throw new Exception("insert");
if(Place(new XElement(gpt),ai,null,false))throw new Exception("duplicate");
if(!Place(gpt,ai,first,true)||first.ElementsAfterSelf().First()!=gpt)throw new Exception("after");
if(!Place(gpt,root,null,false)||!XNode.DeepEquals(root,original))throw new Exception("restore");
if(!Place(new XElement("item",new XAttribute("target","sample")),ai,null,false))throw new Exception("external");
await CheckOrbitMemory();
root=sample;Build();groups=root.Elements("group").ToList();
UpdateLayout();CheckInteraction();
foreach(var g in groups){
 Expand(g);UpdateLayout();
 var strip=(Grid)((Grid)panel.Children[1]).Children[1];
 if((strip.Visibility==Visibility.Visible)!=(itemsView.ScrollableHeight>0))throw new Exception("track visibility");
 if(itemsView.ScrollableHeight>0){
  var knob=(Border)strip.Children[1];
  itemsView.Seek(itemsView.ScrollableHeight);UpdateLayout();
  if(knob.Margin.Top<=0||Math.Abs(knob.Margin.Top+knob.Height-strip.ActualHeight)>1)throw new Exception("track position");
  itemsView.Seek(0);UpdateLayout();
 }
}
 if(groups.Count>0)Expand(groups[0]);UpdateLayout();
 foreach(bool left in new[]{true,false})foreach(double y in new[]{0.0,.5,1.0}){
 dockLeft=left;fraction=y;ArrangeDock();UpdateLayout();
 foreach(var part in new[]{bar,fly,handle}){
 if(part.Margin.Top<0||part.Margin.Top+part.ActualHeight>Height+1)throw new Exception("clipping");
 if((part.HorizontalAlignment==HorizontalAlignment.Left)!=left)throw new Exception("wrong side");
 }}
 RestoreDock();UpdateLayout();

 foreach(bool mainList in new[]{true,false}){var view=mainList?sidebar:itemsView;if(view==null||view.ScrollableHeight<1)continue;
  var box=view==sidebar?bar:fly;
  double height=box.ActualHeight;
  foreach(int delta in new[]{-120,-2400,2400}){
   double before=view.VerticalOffset;double want=Clamp(view.VerticalOffset-RowHeight*delta/120.0,view.ScrollableHeight);
   box.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,delta){RoutedEvent=Mouse.PreviewMouseWheelEvent});
   UpdateLayout();
   if(view.Running){
    view.Advance(115);UpdateLayout();
    if(Math.Abs(view.VerticalOffset-(want+before)/2)>1||view.OpacityMask==null)throw new Exception("missing transition "+mainList+" "+delta+" "+before+" "+want+" offset="+view.VerticalOffset+" mask="+(view.OpacityMask!=null)+" range="+view.ScrollableHeight);
    view.Advance(240);UpdateLayout();
   }
   if(view.OpacityMask!=null)throw new Exception("fade remained");
   if(Math.Abs(view.VerticalOffset-want)>1||Math.Abs(height-box.ActualHeight)>1)throw new Exception("wheel failed "+view.VerticalOffset+" vs "+want);
  }
  view.Slide(64);view.Advance(70);UpdateLayout();
  view.Slide(64);view.Advance(250);UpdateLayout();
  if(Math.Abs(view.VerticalOffset-Math.Min(view.ScrollableHeight,128))>1)throw new Exception("burst");
  view.Slide(-64);view.Advance(60);UpdateLayout();
  view.Slide(64);view.Advance(250);UpdateLayout();
  if(Math.Abs(view.VerticalOffset-Math.Min(view.ScrollableHeight,128))>1)throw new Exception("reverse");
  view.Slide(-10000);view.Advance(250);UpdateLayout();
  if(view==sidebar&&groups.Count>0){Expand(groups[0]);UpdateLayout();}
 }
 int frames=0;
 if(SystemParameters.ClientAreaAnimation&&sidebar.ScrollableHeight>=64){
  ScrollChangedEventHandler count=(a,b)=>{if(sidebar.VerticalOffset>0&&sidebar.VerticalOffset<64)frames++;};
  sidebar.ScrollChanged+=count;
  await System.Threading.Tasks.Task.Delay(200);
  sidebar.Slide(64);
  await System.Threading.Tasks.Task.Delay(550);
  sidebar.ScrollChanged-=count;UpdateLayout();
  if(sidebar.Running||Math.Abs(sidebar.VerticalOffset-64)>1)throw new Exception("render timeout");
  sidebar.ScrollToTop();UpdateLayout();
 }
 var bmp=new RenderTargetBitmap(380,(int)Height,96,96,PixelFormats.Pbgra32);bmp.Render(grid);
 var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
 using(var output=File.Create("test.png"))encoder.Save(output);
 var prior=(string)root.Attribute("theme");
 foreach(string key in Styles){
  root.SetAttributeValue("theme",key);Build();Reveal();
  if(groups.Count>0)Expand(groups[0]);UpdateLayout();
  if(StyleKey!=key||Glass!=(key=="glaze")||bar.Background==null)throw new Exception("theme failed");
  if(Glass&&groups.Count>0){
   var tile=((WrapPanel)itemsView.Content).Children.OfType<Border>().FirstOrDefault();
   if(tile!=null){
    var lens=(DrawingBrush)tile.Background;
    lens.Opacity=1;
    var light=(RadialGradientBrush)((GeometryDrawing)((DrawingGroup)lens.Drawing).Children[2]).Brush;
    light.Center=light.GradientOrigin=new Point(.33,.17);
   }
  }
  var shot=new RenderTargetBitmap(380,(int)Height,96,96,PixelFormats.Pbgra32);shot.Render(grid);
  var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(shot));
  using(var stream=File.Create(key+".local.png"))png.Save(stream);
 }
 if(groups.Count>0){
  root.SetAttributeValue("layout","orbit");
  foreach(string theme in Styles){
   root.SetAttributeValue("theme",theme);Build();Reveal();Expand(groups[0]);UpdateLayout();
   outerArc.BeginAnimation(OpacityProperty,null);
   outerArc.Shift(1000,false);UpdateLayout();
   if(outerArc.Goal!=outerArc.Limit||innerArc.Goal!=0)throw new Exception("orbit scroll");
   outerArc.Shift(-1000,false);UpdateLayout();
   var pic=new RenderTargetBitmap(350,600,96,96,PixelFormats.Pbgra32);
   var visual=new DrawingVisual();
   using(var dc=visual.RenderOpen())dc.DrawRectangle(new VisualBrush(sky){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,350,600)},null,new Rect(0,0,350,600));
   pic.Render(visual);
   var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(pic));
   using(var stream=File.Create("orbit-"+theme+".local.png"))enc.Save(stream);
  }
  if(groups.Count>1&&SystemParameters.ClientAreaAnimation){
   var outgoing=outerArc;
   Expand(groups[1]);UpdateLayout();
   if(outgoing.IsHitTestVisible)throw new Exception("outgoing hit target");
   int intermediate=0;
   for(int j=0;j<18;j++){
    await System.Threading.Tasks.Task.Delay(24);
    if(outgoing.Opacity>0&&outgoing.Opacity<1&&outerArc.Opacity>0&&outerArc.Opacity<1)intermediate++;
   }
   if(intermediate==0||sky.Children.Contains(outgoing)||outerArc.Opacity!=1)throw new Exception("arc crossfade "+intermediate);
   Expand(groups[0]);Expand(groups[1]);Expand(groups[0]);
   await System.Threading.Tasks.Task.Delay(380);
   if(sky.Children.Count!=3)throw new Exception("stale arc");
   if(outerArc.Limit>0){
    outerArc.SetValue(ArcList.PhaseProperty,.5);
    if(!outerArc.Children.OfType<Border>().Any(t=>t.Tag!=null&&t.Opacity>0&&t.Opacity<1))throw new Exception("edge fade");
    outerArc.Shift(0,false);
   }
   FoldAway();await System.Threading.Tasks.Task.Delay(90);Reveal();
   await System.Threading.Tasks.Task.Delay(360);
   if(folding||sky.Opacity!=1||!sky.IsHitTestVisible||!bar.IsVisible)throw new Exception("interrupted fade");
   FoldAway();await System.Threading.Tasks.Task.Delay(360);
   if(bar.IsVisible)throw new Exception("fade close");
   Reveal();
  }
  var sheet=new DrawingVisual();
  using(var dc=sheet.RenderOpen()){
   for(int col=0;col<4;col++){
    int index=col+2;
    root.SetAttributeValue("theme",Styles[index]);Build();Reveal();Expand(groups[0]);UpdateLayout();
    outerArc.BeginAnimation(OpacityProperty,null);
    double x=col*360;
    dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(214,210,201),Color.FromRgb(55,65,84),72),null,new Rect(x,0,360,660));
    dc.DrawText(new FormattedText(Titles[index],System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
     new Typeface("Microsoft YaHei UI"),18,Ink("#20232A"),1),new Point(x+25,21));
    var card=new RenderTargetBitmap(350,600,96,96,PixelFormats.Pbgra32);
    var stage=new DrawingVisual();
    using(var paint=stage.RenderOpen())paint.DrawRectangle(new VisualBrush(sky){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,350,600)},null,new Rect(0,0,350,600));
    card.Render(stage);dc.DrawImage(card,new Rect(x+5,57,350,600));
   }
  }
  var page=new RenderTargetBitmap(1440,660,96,96,PixelFormats.Pbgra32);page.Render(sheet);
  var preview=new PngBitmapEncoder();preview.Frames.Add(BitmapFrame.Create(page));
  using(var output=File.Create("styles.local.png"))preview.Save(output);
  bool savedLeft=dockLeft;dockLeft=!dockLeft;Build();Expand(groups[0]);UpdateLayout();
  if(mirror!=dockLeft||Math.Abs(sky.ActualWidth-350)>1)throw new Exception("orbit mirror "+sky.ActualWidth+" "+mirror+" "+dockLeft);
  dockLeft=savedLeft;
  innerArc.Shift(100,false);
  if(innerArc.Goal!=innerArc.Limit||outerArc.Goal!=0)throw new Exception("independent arcs");
  root.SetAttributeValue("layout","rail");
 }
 root.SetAttributeValue("theme",prior);Build();Reveal();UpdateLayout();
 if(groups.Count>0)Expand(groups[0]);
 Collapse();
 if(itemsView!=null||panel.Children.Count!=0||fly.Child!=null)throw new Exception("folded panel retained");
 if(timer.Interval.TotalMilliseconds!=500)throw new Exception("idle cadence");
 Reveal();
 pin=true;away=12;
 if(groups.Count>0)Expand(groups[0]);
 OutsideBar();
 if(timer.Interval.TotalMilliseconds!=500||!bar.IsVisible||active!=null)throw new Exception("pinned rest");
 bar.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
 pin=false;
 if(away!=0)throw new Exception("pinned wake");
 if(timer.Interval.TotalMilliseconds!=40)throw new Exception("active cadence");
 if(bar.Visibility!=Visibility.Visible||fly.Visibility!=Visibility.Collapsed)throw new Exception("visibility failed");
 root.SetAttributeValue("layout","orbit");
 var beforeCenter=new XElement(root);
 timer.Start();Settings(true);
 if(!timer.IsEnabled)throw new Exception("timer not resumed");
 timer.Stop();
 if(!XNode.DeepEquals(beforeCenter,root))throw new Exception("settings cancel");
 root.SetAttributeValue("layout","rail");Build();Reveal();UpdateLayout();
 LoginShortcut.Test();FullScreen.Test();
 FullScreen.Active(new WindowInteropHelper(this).Handle);
 pin=true;SetQuiet(true);Reveal();
 if(handle.Visibility!=Visibility.Collapsed||bar.Visibility!=Visibility.Collapsed)throw new Exception("quiet failed");
 SetQuiet(false);
 if(handle.Visibility!=Visibility.Visible||bar.Visibility!=Visibility.Visible||!pin)throw new Exception("pin restore failed");
 pin=false;SetQuiet(true);SetQuiet(false);
 if(bar.Visibility!=Visibility.Collapsed||!blocked)throw new Exception("edge restore failed");
 dynamic sandboxShell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); dynamic folder=sandboxShell.NameSpace("shell:AppsFolder");
 foreach(var item in root.Descendants("item"))if(Target(item).StartsWith("shell:")&&folder.ParseName(Target(item).Substring(17))==null)throw new Exception(NameOf(item));
 File.WriteAllText("test.log",new DesktopFollower().Test()+"Settings + fade + orbit + themes + track + login + quiet + Glide OK. Intermediate frames: "+frames+" Animation enabled: "+SystemParameters.ClientAreaAnimation+" Rail range: "+sidebar.ScrollableHeight+" Group range: "+(itemsView==null?0:itemsView.ScrollableHeight)+" Groups: "+groups.Count+" Icons: "+icons.Count+" Items: "+root.Descendants("item").Count());Close();};
 }
 [STAThread] static void Main(string[] args){
 if(args.Contains("--icons")){Symbols.Export();return;} bool test=args.Contains("--test");bool first;
 using(var mutex=new System.Threading.Mutex(true,"Local\\KyuumeiFoldspace"+(test?"Test":""),out first)){
 if(!first){if(test)Environment.ExitCode=2;return;}
 try{
 string program=AppDomain.CurrentDomain.BaseDirectory;
 Diagnostics.Begin(test?Path.Combine(program,"test.local"):Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),args.Contains("--login"));
 if(!test)AppDomain.CurrentDomain.UnhandledException+=(s,e)=>Diagnostics.Record(Diagnostics.Event.未处理异常);
 LayoutPath=test?Path.Combine(program,"test.local","Foldspace","layout.xml"):
  FirstRun.Resolve(program,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
 bool welcome=NeedsWelcome(LayoutPath,test,args.Contains("--login")); var recovery=FirstRun.Ensure(LayoutPath);
 if(recovery!=null)Diagnostics.Record(Diagnostics.Event.布局已回退);
 if(recovery!=null&&!test)MessageBox.Show(recovery,"Foldspace");
 var app=new Application();if(test)app.DispatcherUnhandledException+=(sender,err)=>{File.WriteAllText("test.log",err.Exception.ToString());err.Handled=true;app.Shutdown(1);};var main=new Foldspace(test,args.Contains("--login")); main.welcome=welcome;main.checkOpening=test&&args.Contains("--opening");app.Run(main);Diagnostics.Record(Diagnostics.Event.正常退出);}
 catch(Exception e){Diagnostics.Record(Diagnostics.Event.启动失败);if(test){Environment.ExitCode=1;File.WriteAllText("test.log",e.ToString());}else MessageBox.Show(e.Message,"Foldspace");}
 }}
}
