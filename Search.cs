using System;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Foldspace {
 const string DefaultChord="3:32";
 static readonly int[] Mods={3,6,5};
 static readonly string[] ModNames={"Ctrl + Alt","Ctrl + Shift","Alt + Shift"};
 static readonly string KeysAllowed=" ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
 static string Chord(XElement layout){
  string value=(string)layout.Attribute("searchKey");
  if(value=="off")return value;
  if(value!=null)foreach(int m in Mods)foreach(char k in KeysAllowed)
   if(value==m+":"+(int)k)return value;
  return DefaultChord;
 }
 static string KeyName(char key){return key==' '?"空格":key.ToString();}
 static string Describe(string chord){
  if(chord=="off")return "已关闭";
  return ModNames[Array.IndexOf(Mods,chord[0]-'0')]+" + "+KeyName((char)int.Parse(chord.Substring(2)));
 }
 [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
 [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window,int id);
 int searchId=0x431;
 string boundKey="off";
 Finder finder;
 bool BindSearch(string chord){
  if(chord==boundKey)return true;
  int next=searchId==0x431?0x432:0x431;
  if(chord!="off"&&!RegisterHotKey(hwnd,next,0x4000u+(uint)(chord[0]-'0'),uint.Parse(chord.Substring(2))))return false;
  if(boundKey!="off")UnregisterHotKey(hwnd,searchId);
  searchId=next;boundKey=chord;return true;
 }
 void InitSearch(){
  HwndSource.FromHwnd(hwnd).AddHook(SearchMessage);
  Closed+=(s,e)=>BindSearch("off");
  if(!quiet)BindSearch(Chord(root));
 }
 IntPtr SearchMessage(IntPtr window,int msg,IntPtr id,IntPtr data,ref bool handled){
  if(msg==0x312&&id.ToInt32()==searchId&&boundKey!="off"){
   handled=true;Dispatcher.BeginInvoke(new Action(()=>FindEntry(false)));
  }
  return IntPtr.Zero;
 }
 void FindEntry(bool near){
  if(finder!=null){finder.Close();return;}
  if(inSettings||quiet||positioning||moving!=null||!IsEnabled||FullScreen.Active(hwnd))return;
  pending=null;away=0;
  var win=new Finder(this,near);
  finder=win;win.Closed+=(s,e)=>{finder=null;away=0;};
  win.Show();win.Activate();
 }
 void Locate(XElement entry){
  var group=entry.Name=="group"?entry:entry.Parent;
  var top=group==root?entry:group;
  if(top==null||top.Parent!=root||quiet)return;
  pending=null;HidePanel();Reveal();UpdateLayout();
  int i=top.ElementsBeforeSelf().Count();
  if(Orbit)innerArc.Shift(i-2-innerArc.Goal,false);
  else sidebar.Seek(Clamp((i-2)*RowHeight,sidebar.ScrollableHeight));
  if(group!=root){
   Expand(group);UpdateLayout();
   if(entry!=group){
    int j=entry.ElementsBeforeSelf().Count();
    if(Orbit)outerArc.Shift(j-3-outerArc.Goal,false);
    else itemsView.Seek(Clamp((j/3-1)*RowHeight,itemsView.ScrollableHeight));
   }
  }
  away=-55;
 }
 void CheckFinder(){
  var saved=root;
  root=XElement.Parse("<layout><item name='Steam' target='mock'/><group name='游戏'><item name='鸣潮' target='mc'/><item name='SteamVR' target='vr'/></group><group name='学习'/><group name='AI'/><group name='工具'/></layout>");
  var item=root.Element("group").Element("item");
  if(Chord(root)!=DefaultChord||Initials("游戏学习工具")!="YXXXGJ")throw new Exception("search defaults");
  foreach(var style in Styles){
   root.SetAttributeValue("theme",style);
   var win=new Finder(this,style=="classic");
   win.Show();win.Verify(style);
   if(win.IsVisible)throw new Exception("finder escape");
  }
  for(int i=0;i<12;i++)root.Add(new XElement("group",new XAttribute("name","Folder "+i)));
  var last=root.Elements().Last();
  for(int i=0;i<30;i++)last.Add(new XElement("item",new XAttribute("name","Item "+i),new XAttribute("target","mock")));
  foreach(var kind in new[]{"rail","orbit"}){
   root.SetAttributeValue("layout",kind);Build();Locate(item);
   if(active!=item.Parent||!bar.IsVisible)throw new Exception("finder location");
   Locate(last.Elements().Last());UpdateLayout();
   if(Orbit?(outerArc.Goal!=outerArc.Limit||innerArc.Goal!=innerArc.Limit):
     (sidebar.VerticalOffset!=sidebar.ScrollableHeight||itemsView.VerticalOffset!=itemsView.ScrollableHeight))
    throw new Exception("finder scroll "+kind);
   Locate(root.Element("item"));
   if(active!=null)throw new Exception("finder favorites");
  }
  root=saved;Build();Reveal();
 }
 sealed partial class Center {
  void SearchControls(){
   Section("寻星  /  全局快捷键");
   var chord=Chord(app.root);
   var row=new WrapPanel();body.Children.Add(row);
   var state=Label("",12,"#D8BC8A");
   var capture=Btn(Describe(chord),()=>{},true);
   capture.MinWidth=170;
   Action refresh=()=>{
    capture.Content=Describe(chord);
    state.Text=chord==Chord(live.root)&&chord!="off"&&!live.quiet&&live.boundKey!=chord?
     "当前快捷键未注册，可能已被占用。仍可右键搜索。":"点击组合键后按下新快捷键。使用 Ctrl、Alt、Shift 中的两个，加字母、数字或空格。";
   };
   capture.Click+=(s,e)=>{capture.Focus();capture.Content="请按组合键…";};
   capture.LostKeyboardFocus+=(s,e)=>refresh();
   capture.PreviewKeyDown+=(s,e)=>{
    var key=e.Key==Key.System?e.SystemKey:e.Key;
    if(key==Key.Tab)return;
    e.Handled=true;
    if(key==Key.Escape){refresh();return;}
    int mods=(int)Keyboard.Modifiers, vk=KeyInterop.VirtualKeyFromKey(key);
    if(!Mods.Contains(mods)||KeysAllowed.IndexOf((char)vk)<0)return;
    chord=mods+":"+vk;Set("searchKey",chord);refresh();
   };
   row.Children.Add(capture);
   row.Children.Add(Btn("关闭快捷键",()=>{Set("searchKey","off");RenderPage();}));
   row.Children.Add(Btn("恢复默认键",()=>{Set("searchKey",null);RenderPage();}));
   body.Children.Add(state);refresh();
  }
 }
 // GB2312 level-one characters are ordered by pronunciation. Preserve
 // other characters for literal search rather than guessing their initials.
 static readonly int[] InitialBounds={45217,45253,45761,46318,46826,47010,47297,47614,48119,49062,49324,49896,50371,50614,50622,50906,51387,51446,52218,52698,52980,53689,54481};
 static string Initials(string text){
  var result=new StringBuilder();var enc=Encoding.GetEncoding(936);
  foreach(char c in text){
   if(c>='一'&&c<='龥'){
    var bytes=enc.GetBytes(c.ToString());
    if(bytes.Length==2){
     int code=bytes[0]*256+bytes[1];
     if(code>=45217&&code<=55289){
      result.Append("ABCDEFGHJKLMNOPQRSTWXYZ"[Array.FindLastIndex(InitialBounds,b=>code>=b)]);continue;
     }
    }
   }
   result.Append(c);
  }
  return result.ToString();
 }
 static string Normal(string s){return new string(s.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();}
 sealed class MatchEntry {
  public XElement Item;
  public string Folder;
  readonly string literal,name,initials,group,abbr;
  public MatchEntry(XElement x){
   Item=x;Folder=x.Name=="group"?"分组":x.Parent.Name=="layout"?"常用":NameOf(x.Parent);
   literal=NameOf(x).ToUpperInvariant();name=Normal(literal);initials=Initials(name);
   group=x.Name=="group"?"":Normal(Folder);abbr=Initials(group);
  }
  static bool Fuzzy(string source,string q){
   int i=0;
   foreach(char c in source)if(c==q[i]&&++i==q.Length)return true;
   return false;
  }
  public int Score(string q,string raw){
   if(raw.Length==0)return Item.Name=="group"?1:0;
   if(q.Length==0)return literal.Contains(raw)?0:99;
   if(name==q)return 0;
   if(name.StartsWith(q,StringComparison.Ordinal))return 1;
   if(initials==q)return 2;
   if(name.Contains(q)||initials.Contains(q))return 3;
   if(Fuzzy(name,q)||Fuzzy(initials,q))return 4;
   return group.Contains(q)||abbr.Contains(q)?5:99;
  }
 }
 sealed class Finder:Window {
  readonly Foldspace host;
  readonly MatchEntry[] all;
  MatchEntry[] hits;
  readonly TextBox input=new TextBox();
  readonly StackPanel rows=new StackPanel();
  readonly TextBlock count=new TextBlock();
  readonly TextBlock placeholder=new TextBlock();
  int current,capacity;
  bool context;
  public Finder(Foldspace app,bool near){
   host=app;Owner=app;Title="寻星 · Foldspace";
   all=app.root.Descendants().Where(x=>x.Name=="item"||x.Name=="group").Select(x=>new MatchEntry(x)).ToArray();
   WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
   ShowInTaskbar=false;Topmost=true;ResizeMode=ResizeMode.NoResize;
   FontFamily=app.FontFamily;UseLayoutRounding=true;
   Rect area=app.area;
   capacity=Math.Max(1,Math.Min(6,(int)((area.Height-152)/50)));
   Width=Math.Min(498,area.Width-24);Height=128+capacity*50;
   Left=area.Left+Clamp(near?(app.dockLeft?22:area.Width-Width-22):(area.Width-Width)/2,area.Width-Width);
   var body=new DockPanel{Margin=new Thickness(12,6,12,8)};
   var shell=Box(body,20);app.Skin(shell,false,true);Content=shell;
   var header=new DockPanel{Height=58};
   DockPanel.SetDock(header,Dock.Top);body.Children.Add(header);
   var icon=new Image{Source=app.Symbol("cube"),Width=26,Height=26,Margin=new Thickness(3,0,14,0)};
   header.Children.Add(icon);
   count.Foreground=Ink(app.Accent);count.VerticalAlignment=VerticalAlignment.Center;
   count.Margin=new Thickness(8,0,4,0);DockPanel.SetDock(count,Dock.Right);header.Children.Add(count);
   var field=new Grid();header.Children.Add(field);
   input.Background=Brushes.Transparent;input.BorderThickness=new Thickness();input.FontSize=18;
   input.Foreground=input.CaretBrush=Ink(app.Caption);input.VerticalContentAlignment=VerticalAlignment.Center;
   input.MaxLength=128;input.FocusVisualStyle=null;
   System.Windows.Automation.AutomationProperties.SetName(input,"搜索已收纳的入口或分组");
   placeholder.Text="寻星  ·  搜索入口或分组";placeholder.IsHitTestVisible=false;
   placeholder.FontSize=16;placeholder.Foreground=Ink(app.Caption);placeholder.Opacity=.65;
   placeholder.VerticalAlignment=VerticalAlignment.Center;placeholder.Margin=new Thickness(5,0,0,0);
   field.Children.Add(input);field.Children.Add(placeholder);
   var foot=Text("↑ ↓  选择      Enter  打开      右键  定位      Esc  关闭",12,app.Caption);
   foot.Opacity=.78;foot.Height=36;foot.VerticalAlignment=VerticalAlignment.Bottom;
   DockPanel.SetDock(foot,Dock.Bottom);body.Children.Add(foot);
   body.Children.Add(rows);
   input.TextChanged+=(s,e)=>Filter();
   PreviewKeyDown+=(s,e)=>{
    if(e.Key==Key.Escape)Close();
    else if(e.Key==Key.Down)MoveBy(1);
    else if(e.Key==Key.Up)MoveBy(-1);
    else if(e.Key==Key.Enter){if(hits.Length>0)Choose(hits[current],false);}
    else return;
    e.Handled=true;
   };
   PreviewMouseWheel+=(s,e)=>{MoveBy(e.Delta>0?-1:1);e.Handled=true;};
   Loaded+=(s,e)=>{input.Focus();Keyboard.Focus(input);};
   Deactivated+=(s,e)=>{if(!context&&IsVisible)Close();};
   Filter();
   Top=area.Top+Clamp(near?app.fraction*area.Height-Height/2:(area.Height-Height)/2,area.Height-Height);
  }
  void Filter(){
   string raw=input.Text.Trim().ToUpperInvariant(),q=Normal(raw);
   placeholder.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
   hits=all.Select(x=>new{entry=x,score=x.Score(q,raw)}).Where(x=>x.score<99).OrderBy(x=>x.score).Select(x=>x.entry).ToArray();
   current=0;PaintRows();
  }
  void MoveBy(int amount){
   if(hits.Length==0)return;
   current=(current+amount+hits.Length)%hits.Length;PaintRows();
  }
  void Choose(MatchEntry match,bool locate){
   Close();
   if(locate||match.Item.Name=="group")host.Locate(match.Item);
   else host.Launch(match.Item);
  }
  void PaintRows(){
   rows.Children.Clear();
   Height=128+50*Math.Min(capacity,Math.Max(2,hits.Length));
   count.Text=hits.Length==0?"0":(current+1)+" / "+hits.Length;
   if(hits.Length==0){
    var empty=Text(all.Length==0?"还没有入口，试试拖入快捷方式":"没有匹配项，试试名称或拼音首字母",14,host.Caption);
    empty.Margin=new Thickness(0,33,0,0);rows.Children.Add(empty);return;
   }
   int start=current/capacity*capacity;
   for(int i=start;i<Math.Min(hits.Length,start+capacity);i++){
    var hit=hits[i];var line=new DockPanel();
    var box=new Border{Child=line,Height=46,Margin=new Thickness(0,2,0,2),Cursor=Cursors.Hand,
     Padding=new Thickness(12,0,12,0),CornerRadius=new CornerRadius(11),Background=Brushes.Transparent};
    bool selected=i==current;
    var brush=selected?host.Over:Brushes.Transparent;
    box.Background=brush;
    var flag=new Border{Width=3,Height=18,Margin=new Thickness(0,0,11,0),CornerRadius=new CornerRadius(2),
     Background=selected?Ink(host.Accent):Brushes.Transparent};line.Children.Add(flag);
    // Never ask the shell to resolve a path while typing.
    ImageSource art;BitmapSource custom;
    if(host.artwork.TryGetValue((string)hit.Item.Attribute("art")??"",out custom))art=custom;
    else if(hit.Item.Name=="group")art=host.Symbol((string)hit.Item.Attribute("symbol")??NameOf(hit.Item));
    else host.icons.TryGetValue(Target(hit.Item),out art);
    var icon=new Border{Width=24,Height=24,Margin=new Thickness(0,0,12,0),CornerRadius=new CornerRadius(6)};
    if(art!=null)icon.Child=new Image{Source=art};
    else{
     icon.Background=Ink("#22"+host.Accent.Substring(1));
     icon.Child=Text(System.Globalization.StringInfo.GetNextTextElement(NameOf(hit.Item)),13,host.Accent);
    }
    line.Children.Add(icon);
    var folder=Text(hit.Folder,12,host.Accent);folder.MaxWidth=110;
    folder.Margin=new Thickness(9,0,0,0);DockPanel.SetDock(folder,Dock.Right);line.Children.Add(folder);
    var title=Text(NameOf(hit.Item),14,host.Caption);title.TextAlignment=TextAlignment.Left;line.Children.Add(title);
    box.MouseEnter+=(s,e)=>box.Background=host.Over;
    box.MouseLeave+=(s,e)=>box.Background=brush;
    box.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;Choose(hit,false);};
    var menu=new ContextMenu();
    AddMenu(menu,"定位到分组",()=>Choose(hit,true));
    menu.Opened+=(s,e)=>context=true;
    menu.Closed+=(s,e)=>{context=false;if(IsVisible)input.Focus();};
    box.ContextMenu=menu;rows.Children.Add(box);
   }
  }
  public void Verify(string style){
   UpdateLayout();
   var bmp=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
   bmp.Render((UIElement)Content);
   var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
   using(var stream=System.IO.File.Create("search-"+style+".local.png"))enc.Save(stream);
   input.Text="mc";
   if(hits.Length!=1||NameOf(hits[0].Item)!="鸣潮")throw new Exception("initials");
   input.Text="游戏";
   if(hits.Length!=3||hits[0].Item.Name!="group")throw new Exception("group search");
   input.Text="StM";
   if(hits.Length!=2||NameOf(hits[0].Item)!="Steam")throw new Exception("fuzzy");
   SendKey(Key.Up);if(current!=1)throw new Exception("wrap");
   SendKey(Key.Down);if(current!=0)throw new Exception("down");
   input.Text="不存在";MoveBy(1);
   if(hits.Length!=0)throw new Exception("no results");
   SendKey(Key.Escape);
  }
  void SendKey(Key key){
   input.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(input),Environment.TickCount,key){
    RoutedEvent=Keyboard.PreviewKeyDownEvent});
  }
 }
}
