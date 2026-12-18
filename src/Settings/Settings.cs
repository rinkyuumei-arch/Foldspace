using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Xml.Linq;
using System.Diagnostics;

partial class Foldspace {
 readonly Stopwatch edgeWait=new Stopwatch();
 double edgeStartY;
 bool inSettings;
 bool EnabledOption(string key){return (string)root.Attribute(key)!="false";}
 int EdgeDelay {
  get{int n;return Int32.TryParse((string)root.Attribute("edgeDelay"),out n)?Math.Max(0,Math.Min(1000,n)):100;}
 }
 void Settings(bool test=false,bool intro=false){
  if(inSettings)return;
  inSettings=true;pending=null;edgeWait.Reset();
  bool resume=timer.IsEnabled;
  timer.Stop();
  var original=root;
  bool saved=false;
  try{saved=new Center(this,test,intro).ShowDialog()==true;}
  finally{
   if(!saved)root=original;
   inSettings=false;hold=false;away=0;
   if(root!=original){RestoreDock();Build();}
   Reveal();
   if(resume)timer.Start();
  }
 }
 sealed partial class Center : Window {
  [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
  static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
  static void MatchCaption(Window window){
   if(SystemParameters.HighContrast)return;
   var hwnd=new System.Windows.Interop.WindowInteropHelper(window).Handle;
   // DWM colors are COLORREF (BGR). Older Windows builds may only support dark mode.
   int dark=1,caption=0x221C19,text=0xEAF3F7,border=0x36302B;
   int mode=DwmSetWindowAttribute(hwnd,20,ref dark,4);
   if(mode!=0)mode=DwmSetWindowAttribute(hwnd,19,ref dark,4);
   int background=DwmSetWindowAttribute(hwnd,35,ref caption,4);
   int foreground=DwmSetWindowAttribute(hwnd,36,ref text,4);
   int outline=DwmSetWindowAttribute(hwnd,34,ref border,4);
   var center=window as Center;
   if(center!=null&&center.testing)File.WriteAllText("caption.log",String.Format("mode={0} background={1} text={2} border={3}",mode,background,foreground,outline));
  }
  readonly Foldspace app,live;
  bool StyleChanged {get{return app.Orbit!=live.Orbit||app.StyleKey!=live.StyleKey;}}
  XElement Draft(){return new XElement(app.root);}
  readonly bool testing;
  readonly StackPanel nav=new StackPanel(),body=new StackPanel();
  readonly TextBlock title=Label("",24,"#F7F3EA");
  readonly Button healthButton;
  readonly string[] tabs={"外观与布局","常规与行为","入口管理","整理与复原","备份与迁移","运行状态","关于"};
  readonly Button[] links;
  readonly Border preview=new Border{CornerRadius=new CornerRadius(16),Margin=new Thickness(20,0,0,0),
   Background=new LinearGradientBrush(Color.FromRgb(87,101,122),Color.FromRgb(39,41,51),65)};
  int page;
  bool initialLogin,login;
  string loginError;
  static TextBlock Label(string text,double size=13,string color="#DADDE4"){
   return new TextBlock{Text=text,FontSize=size,Foreground=Ink(color),TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
  }
  static readonly ControlTemplate buttonTemplate=MakeButtonTemplate();
  static ControlTemplate MakeButtonTemplate(){
   var shell=new FrameworkElementFactory(typeof(Border));
   shell.SetValue(Border.CornerRadiusProperty,new CornerRadius(8));
   shell.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
   shell.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));
   var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
   presenter.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
   presenter.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);
   shell.AppendChild(presenter);return new ControlTemplate(typeof(Button)){VisualTree=shell};
  }
  static Button Btn(string text,Action click,bool chosen=false){
   var b=new Button{Content=text,Height=36,Margin=new Thickness(0,0,7,7),Padding=new Thickness(12,0,12,0),
    Template=buttonTemplate,FontSize=13,Cursor=Cursors.Hand,HorizontalContentAlignment=HorizontalAlignment.Center};
   Paint(b,chosen);b.MouseEnter+=(s,e)=>b.Opacity=.78;b.MouseLeave+=(s,e)=>b.Opacity=1;
   b.Click+=(s,e)=>click();return b;
  }
  static void Paint(Button b,bool chosen){
   b.Background=Ink(chosen?"#E4C58F":"#292D36");b.Foreground=Ink(chosen?"#17191F":"#EFF0F3");
  }
  static void Side(DockPanel p,UIElement item,Dock side){DockPanel.SetDock(item,side);p.Children.Add(item);}
  void Section(string text){
   var t=Label(text,12,"#D8BC8A");t.Margin=new Thickness(0,12,0,9);body.Children.Add(t);
  }
  void Note(string text){
   var t=Label(text,12,"#B9BFCA");t.Margin=new Thickness(0,0,0,9);body.Children.Add(t);
  }
  void Pair(string a,string b,bool second,Action<bool> set){
   var row=new WrapPanel();body.Children.Add(row);
   row.Children.Add(Btn(a,()=>{set(false);RenderPage();},!second));
   row.Children.Add(Btn(b,()=>{set(true);RenderPage();},second));
  }
  public Center(Foldspace owner,bool test,bool intro=false){
   live=owner;testing=test;links=new Button[tabs.Length];
   app=new Foldspace(false,false,new XElement(owner.root));
   foreach(var key in owner.recentIcons)app.CacheIcon(key,owner.icons[key]);
   foreach(var pair in owner.artwork)app.artwork[pair.Key]=pair.Value;

   Closed+=(s,e)=>{preview.Child=null;app.Close();};Owner=owner;Title="Foldspace  /  设置中心";
   Width=858;Height=Math.Min(660,SystemParameters.WorkArea.Height-24);MinWidth=660;MinHeight=440;
   WindowStartupLocation=WindowStartupLocation.CenterScreen;
   SourceInitialized+=(s,e)=>MatchCaption(this);
   Background=Ink("#191C22");FontFamily=new FontFamily("Microsoft YaHei UI");
   UseLayoutRounding=true;
   try{login=initialLogin=LoginShortcut.Read(LoginShortcut.Location);}catch(Exception ex){loginError=ex.Message;}
   var frame=new DockPanel{Background=Background};Content=frame;
   var side=new DockPanel{Width=188,Background=Ink("#111419")};Side(frame,side,Dock.Left);
   var name=new StackPanel{Margin=new Thickness(20,30,18,28)};
   name.Children.Add(new Image{Source=Symbols.Art("cube"),Width=33,Height=33,HorizontalAlignment=HorizontalAlignment.Left});
   name.Children.Add(Label("Foldspace",21,"#F5E7D0"));
   Side(side,name,Dock.Top);
   var ver=Label("v"+Diagnostics.Version,11,"#A1A7B3");ver.Margin=new Thickness(20,18,0,24);Side(side,ver,Dock.Bottom);
   nav.Margin=new Thickness(14,8,7,0);side.Children.Add(new ScrollViewer{Content=nav,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
   for(int i=0;i<tabs.Length;i++){
    int ix=i;
    links[i]=Btn(tabs[i],()=>{page=ix;RenderPage();});
    links[i].Height=41;nav.Children.Add(links[i]);
   }
   var main=new DockPanel{Margin=new Thickness(27,24,20,12)};frame.Children.Add(main);
   var header=new DockPanel();Side(main,header,Dock.Top);
   healthButton=Btn("入口健康检查",()=>Health());
   Side(header,healthButton,Dock.Right);
   title.Margin=new Thickness(0,0,0,14);header.Children.Add(title);
   var foot=new DockPanel{Margin=new Thickness(0,18,0,0)};
   Side(main,foot,Dock.Bottom);
   Side(foot,Btn("恢复偏好默认值",Defaults),Dock.Left);
   Side(foot,Btn("保存设置",Commit,true),Dock.Right);
   var cancel=Btn("取消",Close);cancel.IsCancel=true;Side(foot,cancel,Dock.Right);
   foot.Children.Add(new Border());
   preview.Width=242;Side(main,preview,Dock.Right);
   var pages=new Grid();main.Children.Add(pages);
   pages.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
   pages.Children.Add(manager);InitEntries();
   Loaded+=(s,e)=>{if(intro)Opening(true);else RenderPage();if(testing)RunChecks();};
  }
  void Set(string name,object value){app.root.SetAttributeValue(name,value);}
  void Defaults(){
   foreach(string k in new[]{"theme","layout","side","heightRatio","follow","quiet","edgeDelay","searchKey"})Set(k,null);
   login=false;page=0;RenderPage();
  }
  void RenderPage(){
   manager.Visibility=page==2?Visibility.Visible:Visibility.Collapsed;
   healthButton.Visibility=manager.Visibility;
   title.Text=tabs[page];body.Children.Clear();
   for(int i=0;i<links.Length;i++)Paint(links[i],i==page);
   preview.Child=null;
   preview.Visibility=page==0?Visibility.Visible:Visibility.Collapsed;
   if(page==0){
    Section("布局");
    Pair("竖式","星轨",app.Orbit,v=>Set("layout",v?"orbit":"rail"));
    Section("外观");
    var list=new WrapPanel();body.Children.Add(list);
    for(int i=0;i<Styles.Length;i++){
     var key=Styles[i];
     var button=Btn(Titles[i],()=>{Set("theme",key);RenderPage();},app.StyleKey==key);
     button.Width=142;button.Height=41;list.Children.Add(button);
    }
    Section("停靠位置");
    Pair("左侧","右侧",(string)app.root.Attribute("side")!="left",v=>Set("side",v?"right":"left"));
    body.Children.Add(Btn("恢复右侧居中",()=>{Set("side","right");Set("heightRatio",.5);RenderPage();}));
    Note(StyleChanged?"保存后应用预览中的搭配。":"当前预览与已保存的搭配一致。");
    app.RestoreDock();app.Build();app.Reveal();if(app.sky!=null)app.ResetFold();
    var first=app.root.Element("group");
    if(first!=null)app.Expand(first);
    if(app.outerArc!=null)app.outerArc.BeginAnimation(OpacityProperty,null);
    var target=(Grid)app.Content;
    var size=new Size(app.Width,app.Height);
    for(int pass=0;pass<3;pass++){
     target.Measure(size);target.Arrange(new Rect(size));app.ArrangeDock();
    }
    target.UpdateLayout();
    var rect=app.bar.TransformToAncestor(target).TransformBounds(new Rect(app.bar.RenderSize));
    if(app.fly.Visibility==Visibility.Visible)rect.Union(app.fly.TransformToAncestor(target).TransformBounds(new Rect(app.fly.RenderSize)));
    rect.Inflate(9,9);
    int top=Math.Max(0,(int)rect.Top);
    var bounds=new Rect(0,top,Math.Ceiling(size.Width),Math.Min(Math.Ceiling(size.Height)-top,Math.Ceiling(rect.Height)));
    var picture=new VisualBrush(target){AutoLayoutContent=false,ViewboxUnits=BrushMappingMode.Absolute,Viewbox=bounds};
    var panel=new DockPanel{Margin=new Thickness(9)};
    var current=Btn("还原已保存的搭配",()=>{
     Set("layout",(string)live.root.Attribute("layout"));Set("theme",(string)live.root.Attribute("theme"));
     RenderPage();
    });
    current.IsEnabled=StyleChanged;
    current.Opacity=StyleChanged?1:.5;
    current.Margin=new Thickness(6,6,6,5);Side(panel,current,Dock.Bottom);
    var caption=Label((StyleChanged?"预览":"当前使用")+"  ·  "+(app.Orbit?"星轨":"竖式")+"  /  "+Titles[Array.IndexOf(Styles,app.StyleKey)].Split('·').Last().Trim(),12);
    caption.Margin=new Thickness(8,6,0,5);Side(panel,caption,Dock.Top);
    panel.Children.Add(new Viewbox{Child=new Border{Width=bounds.Width,Height=bounds.Height,Background=picture}});
    preview.Child=panel;
   }else if(page==1){
    Section("登录 Windows 后自动启动");
    if(loginError!=null)Note(loginError);else Pair("关闭","开启",login,v=>login=v);
    Section("全屏时隐藏侧栏并暂停边缘触发");
    Pair("关闭","开启",app.EnabledOption("quiet"),v=>Set("quiet",v));
    Section("跟随当前虚拟桌面");
    Pair("关闭","开启",app.EnabledOption("follow"),v=>Set("follow",v));
    Section("鼠标在边缘停留多久后展开");
    var value=Label("");body.Children.Add(value);
    var slider=new Slider{Minimum=0,Maximum=1000,TickFrequency=50,IsSnapToTickEnabled=true,Value=app.EdgeDelay,Margin=new Thickness(0,10,12,0)};
    Action show=()=>value.Text=app.EdgeDelay==0?"立即展开":app.EdgeDelay+" 毫秒";
    slider.ValueChanged+=(s,e)=>{Set("edgeDelay",(int)slider.Value);show();};
    show();body.Children.Add(slider);
    Note("沿边缘滑过时重新计时。调到 0 可立即展开。");
    SearchControls();
   }else if(page==2){
    RefreshEntries();
   }else if(page==3){
    var sorter=live.sorting;
    Section("文件监测");Note(sorter==null?"测试模式":sorter.Description);
    Section("本次运行的监测结果");Note(sorter==null||String.IsNullOrEmpty(sorter.Status)?"暂无记录":sorter.Status);
    Section("本地归档");
    var path=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Foldspace","Snapshots");
    Note(path);
    var row=new WrapPanel();body.Children.Add(row);
    if(sorter!=null){
     if(incoming==null)row.Children.Add(Btn("编辑规则…",()=>{sorter.Open(true,this);RenderPage();}));
     else Note("已载入规则草稿，保存后切换为手动模式。");
     row.Children.Add(Btn("整理预览与复原…",()=>{sorter.Open(false,this);RenderPage();}));
    }
    if(Directory.Exists(path))row.Children.Add(Btn("打开归档",()=>Process.Start(new ProcessStartInfo(path){UseShellExecute=true})));
    Note("规则在独立窗口中保存。已确认的文件操作不受本页取消或恢复默认值影响。");
   }else if(page==4){
    TransferPage();
   }else if(page==5){
    StatusPage();
   }else{
    Section("Foldspace   /   折叠空间");Note("本地桌面侧栏，支持应用分组、快捷启动和文件整理。");
    body.Children.Add(Btn("重温开场",()=>Opening(false)));Section("当前配置");Note(app.root.Elements("group").Count()+" 个分组    ·    "+app.root.Descendants("item").Count()+" 个入口");
    Section("使用提示");Note("右键把手打开设置中心。拖动把手调整位置，点击立方体固定侧栏。悬停分组展开内容，用滚轮浏览入口。");
    Section("恢复偏好默认值");Note("恢复经典竖式、右侧居中、停留 100 毫秒展开，开启全屏隐藏和桌面跟随，关闭开机启动。保存后生效，保留分组、入口和整理规则。");
   }
  }
  void Commit(){
   bool changed=false;
   var previous=live.boundKey;
   try{
    string chord=Chord(app.root);
    if(chord!=Chord(live.root)&&!live.BindSearch(chord))
     throw new InvalidOperationException(Describe(chord)+" 已被占用或不可用，请换一个组合键。");
    if(loginError==null&&login!=initialLogin){LoginShortcut.Set(LoginShortcut.Location,login);changed=true;}
    var draft=Draft();
    if(incoming!=null){
     BackupNow();
     app.SaveArt(draft,file);
     live.sorting.ImportPaused(incoming.Rules,()=>FirstRun.Save(file,draft));
     live.root=draft;
    }else if(!XNode.DeepEquals(draft,live.root)){
     app.SaveArt(draft,file);
     FirstRun.Save(file,draft);live.root=draft;
    }
    DialogResult=true;
   }catch(Exception ex){
    Diagnostics.Record(Diagnostics.Event.设置保存失败);
    string error=ex.Message;
    if(!live.BindSearch(previous))error+="\n原快捷键未能恢复，可使用右键搜索。";
    if(changed)try{LoginShortcut.Set(LoginShortcut.Location,initialLogin);}catch(Exception rollback){error+="\n自启动未能还原："+rollback.Message;}
    MessageBox.Show(this,error,"保存失败");
   }
  }
  void RunChecks(){
   if(live.timer.IsEnabled)throw new Exception("sidebar polling during settings");
   if(!XNode.DeepEquals(Draft(),live.root)||StyleChanged)throw new Exception("preview isolation");
   var entries=app.root.Elements().Select(e=>e.ToString()).ToArray();
   UpdateLayout();
   var bmp=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
   bmp.Render((UIElement)Content);
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
   using(var stream=File.Create("center.local.png"))png.Save(stream);
   Set("theme","ivory");Set("layout","orbit");RenderPage();UpdateLayout();
   var arc=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
   arc.Render((UIElement)Content);
   var orbitPng=new PngBitmapEncoder();orbitPng.Frames.Add(BitmapFrame.Create(arc));
   using(var stream=File.Create("center-orbit.local.png"))orbitPng.Save(stream);
   if((string)Draft().Attribute("theme")!="ivory"||!app.Orbit)throw new Exception("style draft");
   CheckEntries();
   CheckTransfer();
   for(page=1;page<tabs.Length;page++){RenderPage();UpdateLayout();}
   page=5;RenderPage();UpdateLayout();
   if(!summary.Contains(Diagnostics.Version)||summary.Contains(file)||summary.Contains(Environment.UserName+"\\"))
    throw new Exception("diagnostics summary");
   var status=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
   status.Render((UIElement)Content);
   var capture=new PngBitmapEncoder();capture.Frames.Add(BitmapFrame.Create(status));
   using(var stream=File.Create("status.local.png"))capture.Save(stream);
   ToggleLog();UpdateLayout();
   if(!logBox.IsVisible||!logBox.Text.Contains("就绪")||logBox.Text.Contains(file))throw new Exception("log viewer");
   ToggleLog();
   Defaults();
   if(app.Orbit||app.StyleKey!="classic"||!entries.SequenceEqual(app.root.Elements().Select(e=>e.ToString())))throw new Exception("settings reset");
   Close();
  }
 }
}
