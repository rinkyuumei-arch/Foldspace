using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;

partial class Foldspace {
 sealed partial class Center {
  readonly DockPanel manager=new DockPanel();
  readonly StackPanel folders=new StackPanel(),rows=new StackPanel();
  readonly TextBlock status=Label("",12,"#D8BC8A");
  readonly TextBox query=Field("");
  readonly ScrollViewer list=Pane();
  XElement current,dragged;
  static ScrollViewer Pane(){
   return new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  }
  static TextBox Field(string value){
   return new TextBox{Text=value,Foreground=Ink("#F7F3EA"),Background=Ink("#111419"),
    BorderBrush=Ink("#393F4C"),CaretBrush=Brushes.White,Height=36,FontSize=13,
    VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(9,0,9,0),Margin=new Thickness(0,0,7,7)};
  }
  string Folder(XElement g){return g==app.root?"常用":NameOf(g);}
  // Only entry nodes belong to this history. Preferences may change on other pages.
  sealed class EntryState {
   public XElement tree;
   public int folder;
  }
  readonly List<EntryState> undo=new List<EntryState>(),redo=new List<EntryState>();
  readonly HashSet<XElement> selected=new HashSet<XElement>();
  XElement pivot;
  readonly DockPanel batch=new DockPanel();
  readonly TextBlock countLabel=Label("",12,"#E4C58F");
  Button back,forward;
  readonly Grid surface=new Grid{Background=Brushes.Transparent};
  readonly Border band=new Border{BorderBrush=Ink("#E4C58F"),BorderThickness=new Thickness(1),
   Background=Ink("#30E4C58F"),Visibility=Visibility.Collapsed,IsHitTestVisible=false};
  Point? origin;
  XElement pressed;
  HashSet<XElement> initial;
  EntryState CaptureEntries(){
   return new EntryState{tree=new XElement("layout",app.root.Elements()),
    folder=Array.IndexOf(app.root.Elements("group").ToArray(),current)};
  }
  void Remember(EntryState prior){
   if(XNode.DeepEquals(prior.tree,new XElement("layout",app.root.Elements())))return;
   undo.Add(prior);if(undo.Count>50)undo.RemoveAt(0);
   redo.Clear();
  }
  void RestoreEntries(bool reverse){
   var from=reverse?undo:redo;
   if(from.Count==0||dragged!=null||origin.HasValue)return;
   (reverse?redo:undo).Add(CaptureEntries());
   var saved=from.Last();from.RemoveAt(from.Count-1);
   app.root.ReplaceNodes(saved.tree.Elements().Select(x=>new XElement(x)).ToArray());
   current=saved.folder<0?app.root:app.root.Elements("group").ElementAt(saved.folder);
   RefreshEntries(true);
   status.Text=reverse?"已撤销上一步入口操作":"已重做入口操作";
  }
  XElement[] Selection(){return Matches().Where(selected.Contains).ToArray();}
  void PaintSelection(){
   foreach(var r in rows.Children.OfType<Border>()){
    bool on=selected.Contains((XElement)r.Tag);
    r.Background=on?selectedBrush:normalBrush;
    var check=(TextBlock)((DockPanel)r.Child).Children[0];
    check.Text=on?"✓":"□";check.Foreground=on?goldBrush:mutedBrush;
   }
   countLabel.Text="已选 "+selected.Count+" 项";
   batch.Visibility=selected.Count==0?Visibility.Collapsed:Visibility.Visible;
   back.IsEnabled=undo.Count>0;forward.IsEnabled=redo.Count>0;
   back.Opacity=back.IsEnabled?1:.45;forward.Opacity=forward.IsEnabled?1:.45;
  }
  readonly Brush selectedBrush=Ink("#433B2F"),normalBrush=Ink("#20242C"),goldBrush=Ink("#E4C58F"),mutedBrush=Ink("#A1A7B3");
  void Choose(XElement item,ModifierKeys mods){
   var items=Matches().ToArray();
   bool ctrl=(mods&ModifierKeys.Control)!=0;
   if((mods&ModifierKeys.Shift)!=0&&pivot!=null&&items.Contains(pivot)){
    int a=Array.IndexOf(items,pivot),b=Array.IndexOf(items,item);
    if(!ctrl)selected.Clear();
    selected.UnionWith(items.Skip(Math.Min(a,b)).Take(Math.Abs(a-b)+1));
   }else{
    if(!ctrl)selected.Clear();
    if(!selected.Add(item))selected.Remove(item);
    pivot=item;
   }
   PaintSelection();
  }
  void RemoveEntries(XElement[] items){
   if(items.Length==0)return;
   var prior=CaptureEntries();
   foreach(var item in items)item.Remove();
   Remember(prior);RefreshEntries();
  }
  void MoveMany(XElement[] items,XElement dest,XElement anchor,bool after){
   if(items.Length==0||items.Contains(anchor))return;
   var prior=CaptureEntries();
   int moved=0,conflicts=0;
   foreach(var item in items){
    if(anchor==null&&item.Parent==dest)continue;
    if(!app.Place(item,dest,anchor,after)){conflicts++;continue;}
    if(after&&anchor!=null)anchor=item;
    moved++;
   }
   Remember(prior);RefreshEntries();
   status.Text="已移动 "+moved+" 项"+(conflicts>0?"，"+conflicts+" 项目标重复，保留原位":"")+"。保存设置后生效。";
  }
  bool EntryKey(Key key,ModifierKeys mods,bool editing){
   if(page!=2||editing||dragged!=null||origin.HasValue)return false;
   if(mods==ModifierKeys.Control){
    if(key==Key.A){selected.UnionWith(Matches());PaintSelection();}
    else if(key==Key.Z||key==Key.Y)RestoreEntries(key==Key.Z);
    else return false;
    return true;
   }
   if(key!=Key.Escape||selected.Count==0)return false;
   selected.Clear();pivot=null;PaintSelection();return true;
  }
  void SetupBatch(){
   var strip=new DockPanel();
   Side(manager,strip,Dock.Top);
   back=Btn("撤销",()=>RestoreEntries(true));forward=Btn("重做",()=>RestoreEntries(false));
   back.ToolTip="Ctrl + Z";forward.ToolTip="Ctrl + Y";
   Side(strip,forward,Dock.Right);Side(strip,back,Dock.Right);
   strip.Children.Add(status);
   Side(manager,batch,Dock.Bottom);
   batch.Margin=new Thickness(0,8,0,0);
   Side(batch,Btn("取消选择",()=>{selected.Clear();pivot=null;PaintSelection();}),Dock.Right);
   Side(batch,Btn("移除",()=>{
    var items=Selection();
    if(MessageBox.Show(this,"移除选中的 "+items.Length+" 个入口？原文件会保留。","批量移除",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)RemoveEntries(items);
   }),Dock.Right);
   Button move=null;
   move=Btn("移动到…",()=>{
    var menu=new ContextMenu{PlacementTarget=move,Placement=System.Windows.Controls.Primitives.PlacementMode.Top};
    foreach(var g in new[]{app.root}.Concat(app.root.Elements("group")))AddMenu(menu,Folder(g),()=>MoveMany(Selection(),g,null,false));
    menu.IsOpen=true;
   },true);
   Side(batch,move,Dock.Right);batch.Children.Add(countLabel);
   list.Focusable=true;
   PreviewKeyDown+=(s,e)=>{if(EntryKey(e.Key,Keyboard.Modifiers,query.IsKeyboardFocusWithin))e.Handled=true;};
   var overlay=new Canvas{IsHitTestVisible=false};overlay.Children.Add(band);
   surface.Children.Add(rows);surface.Children.Add(overlay);list.Content=surface;
   surface.MouseLeftButtonDown+=(s,e)=>StartBand(e,null);
   surface.MouseMove+=(s,e)=>{
    if(!origin.HasValue)return;
    var p=e.GetPosition(surface);
    if((p-origin.Value).Length<SystemParameters.MinimumVerticalDragDistance&&band.Visibility!=Visibility.Visible)return;
    double y=e.GetPosition(list).Y;
    if(y<16)list.LineUp();else if(y>list.ActualHeight-16)list.LineDown();
    UpdateBand(new Rect(origin.Value,p));
   };
   surface.MouseLeftButtonUp+=(s,e)=>{
    if(!origin.HasValue)return;
    if(band.Visibility!=Visibility.Visible){
     if(pressed!=null)Choose(pressed,Keyboard.Modifiers|ModifierKeys.Control);
     else{selected.Clear();pivot=null;PaintSelection();}
    }else pivot=Selection().FirstOrDefault();
    surface.ReleaseMouseCapture();e.Handled=true;
   };
   surface.LostMouseCapture+=(s,e)=>{if(e.OriginalSource==surface){origin=null;initial=null;band.Visibility=Visibility.Collapsed;}};
  }
  void StartBand(MouseButtonEventArgs e,XElement item){
   e.Handled=true;list.Focus();
   if(!surface.CaptureMouse())return;
   origin=e.GetPosition(surface);pressed=item;
   initial=(Keyboard.Modifiers&ModifierKeys.Control)!=0?new HashSet<XElement>(selected):new HashSet<XElement>();
  }
  void UpdateBand(Rect rect){
   Canvas.SetLeft(band,rect.Left);Canvas.SetTop(band,rect.Top);
   band.Width=rect.Width;band.Height=rect.Height;band.Visibility=Visibility.Visible;
   selected.Clear();selected.UnionWith(initial);
   foreach(var row in rows.Children.OfType<Border>()){
    if(rect.IntersectsWith(new Rect(row.TranslatePoint(new Point(),surface),row.RenderSize)))selected.Add((XElement)row.Tag);
   }
   PaintSelection();
  }
  void InitEntries(){
   current=app.root;
   var tools=new DockPanel();
   Side(manager,tools,Dock.Top);
   Side(tools,Btn("＋ 添加入口",()=>Edit(null),true),Dock.Right);
   Side(tools,Btn("新建分组",()=>Edit(null,true)),Dock.Right);
   var hint=Label("搜索全部入口",12,"#979FAB");hint.Margin=new Thickness(11,0,0,7);hint.IsHitTestVisible=false;
   var search=new Grid();search.Children.Add(query);search.Children.Add(hint);tools.Children.Add(search);
   query.TextChanged+=(s,e)=>{hint.Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Hidden;RefreshEntries(true);};
   status.Margin=new Thickness(0,5,0,12);SetupBatch();
   var column=new DockPanel{Width=142,Margin=new Thickness(0,0,10,0)};
   Side(manager,column,Dock.Left);
   manageGroup=Btn("管理分组",GroupActions);Side(column,manageGroup,Dock.Bottom);
   var left=Pane();left.Content=folders;column.Children.Add(left);
   manager.Children.Add(list);
   list.PreviewDragOver+=(s,e)=>{
    if(dragged==null)return;
    double y=e.GetPosition(list).Y;
    if(y<22)list.LineUp();else if(y>list.ActualHeight-22)list.LineDown();
   };
  }
  System.Collections.Generic.IEnumerable<XElement> Matches(){
   string q=query.Text.Trim();
   if(q=="")return current.Elements("item");
   return app.root.Descendants("item").Where(i=>NameOf(i).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0
    ||Target(i).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0);
  }
  void RefreshEntries(bool reset=false){
   selected.Clear();pivot=null;
   if(reset)list.ScrollToTop();
   folders.Children.Clear();rows.Children.Clear();
   manageGroup.IsEnabled=current!=app.root;manageGroup.Opacity=manageGroup.IsEnabled?1:.45;
   foreach(var g in new[]{app.root}.Concat(app.root.Elements("group"))){
    var button=Btn("",()=>{current=g;query.Clear();RefreshEntries(true);},current==g);
    button.Padding=new Thickness(8,0,8,0);
    GroupButton(button,g);
    button.ToolTip=Folder(g);
    button.AllowDrop=true;
    button.DragOver+=(s,e)=>{
     bool valid=dragged!=null||(sortingGroup!=null&&g!=app.root&&g!=sortingGroup);
     e.Handled=true;e.Effects=valid?DragDropEffects.Move:DragDropEffects.None;
     if(valid)Paint(button,true);
    };
    button.DragLeave+=(s,e)=>Paint(button,current==g);
    button.Drop+=(s,e)=>{
     e.Handled=true;Paint(button,current==g);
     if(sortingGroup!=null)ReorderGroup(sortingGroup,g,e.GetPosition(button).Y>=button.ActualHeight/2);
     else MoveEntry(g,null,false);
    };
    folders.Children.Add(button);
   }
   bool search=query.Text.Trim().Length>0;
   var items=Matches().ToArray();
   status.Text=(search?"全部分组":Folder(current))+"  /  "+items.Length+"    拖动方框可框选，拖动名称可移动";
   foreach(var item in items)rows.Children.Add(EntryRow(item,search));
   if(items.Length==0)rows.Children.Add(Label(search?"没有匹配的入口":"这里还没有入口，点击上方添加。"));
   PaintSelection();
  }
  void MoveEntry(XElement dest,XElement anchor,bool after){
   if(dragged==null||dragged==anchor)return;
   MoveMany(selected.Contains(dragged)?Selection():new[]{dragged},dest,anchor,after);
  }
  Border EntryRow(XElement item,bool search){
   var line=new DockPanel();
   var row=new Border{Child=line,CornerRadius=new CornerRadius(8),Background=Ink("#20242C"),
    Margin=new Thickness(0,0,7,5),Padding=new Thickness(8,4,0,4),BorderThickness=new Thickness(0,2,0,2),
    BorderBrush=Brushes.Transparent,AllowDrop=!search};
   row.Tag=item;
   var grip=Label("□",16,"#A1A7B3");grip.Width=24;grip.Cursor=Cursors.Hand;
   grip.Background=Brushes.Transparent;grip.ToolTip="点击多选，按住拖动框选";
   grip.MouseLeftButtonDown+=(s,e)=>StartBand(e,item);Side(line,grip,Dock.Left);
   Side(line,new Image{Source=app.EntryArt(item,true),Width=25,Height=25,Margin=new Thickness(0,0,10,0)},Dock.Left);
   var remove=Btn("移除",()=>{
    if(MessageBox.Show(this,"从「"+Folder(item.Parent)+"」移除「"+NameOf(item)+"」？原文件会保留。","移除入口",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){
     RemoveEntries(new[]{item});
    }
   });
   var edit=Btn("编辑",()=>Edit(item));
   foreach(var b in new[]{remove,edit}){
    b.Margin=new Thickness(0,0,6,0);b.Height=30;b.Padding=new Thickness(8,0,8,0);Side(line,b,Dock.Right);
   }
   var names=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
   names.Children.Add(new TextBlock{Text=NameOf(item),FontSize=13,Foreground=Ink("#F7F3EA"),TextTrimming=TextTrimming.CharacterEllipsis});
   string detail=Target(item).StartsWith(@"shell:AppsFolder\")?"开始菜单应用":Target(item);
   names.Children.Add(new TextBlock{Text=search?Folder(item.Parent):detail,FontSize=11,Foreground=Ink("#A1A7B3"),TextTrimming=TextTrimming.CharacterEllipsis});
   line.Children.Add(names);
   line.ToolTip=NameOf(item)+"\n"+Target(item);
   Point? start=null;
   bool single=false;
   line.MouseLeftButtonDown+=(s,e)=>{
    e.Handled=true;list.Focus();single=Keyboard.Modifiers==ModifierKeys.None&&selected.Contains(item);
    if(!single)Choose(item,Keyboard.Modifiers);
    if(selected.Contains(item)&&line.CaptureMouse())start=e.GetPosition(line);
   };
   line.LostMouseCapture+=(s,e)=>start=null;
   line.MouseLeftButtonUp+=(s,e)=>{
    if(!start.HasValue)return;
    line.ReleaseMouseCapture();if(single)Choose(item,ModifierKeys.None);e.Handled=true;
   };
   line.MouseMove+=(s,e)=>{
    if(!start.HasValue||e.LeftButton!=MouseButtonState.Pressed||dragged!=null)return;
    var delta=e.GetPosition(line)-start.Value;
    if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
    start=null;line.ReleaseMouseCapture();dragged=item;
    try{DragDrop.DoDragDrop(line,new DataObject("Foldspace.Manager",NameOf(item)),DragDropEffects.Move);}
    finally{dragged=null;row.BorderBrush=Brushes.Transparent;}
   };
   row.DragOver+=(s,e)=>{
    e.Handled=true;e.Effects=DragDropEffects.None;
    if(dragged==null||dragged==item||selected.Contains(item))return;
    e.Effects=DragDropEffects.Move;
    row.BorderBrush=Ink("#E4C58F");
    bool after=e.GetPosition(row).Y>=row.ActualHeight/2;
    row.BorderThickness=new Thickness(0,after?0:2,0,after?2:0);
   };
   row.DragLeave+=(s,e)=>row.BorderBrush=Brushes.Transparent;
   row.Drop+=(s,e)=>{e.Handled=true;row.BorderBrush=Brushes.Transparent;MoveEntry(current,item,e.GetPosition(row).Y>=row.ActualHeight/2);};
   return row;
  }
  string ApplyEntry(XElement item,string name,string path,bool group,string selectedApp=null){
   name=name.Trim();path=path.Trim().Trim('"');
   if(name=="")return "请填写名称。";
   if(group){
    if(new[]{app.root}.Concat(app.root.Elements("group")).Any(g=>g!=item&&String.Equals(Folder(g),name,StringComparison.OrdinalIgnoreCase)))return "已有同名分组。";
    if(item!=null){item.SetAttributeValue("name",name);return null;}
    current=new XElement("group",new XAttribute("name",name));app.root.Add(current);return null;
   }
   if(path=="")return "请选择目标文件或填写路径。";
   var parent=item==null?current:item.Parent;
   if(item==null||path!=Target(item)){
    if(path!=selectedApp||!path.StartsWith(@"shell:AppsFolder\")){
     if(!File.Exists(path)&&!Directory.Exists(path))return "找不到目标，请选择已有文件或文件夹。";
     path=System.IO.Path.GetFullPath(path);
    }
    if(parent.Elements("item").Any(i=>i!=item&&String.Equals(Target(i),path,StringComparison.OrdinalIgnoreCase)))return "此分组已有相同目标。";
   }
   if(item==null){
    item=new XElement("item",new XAttribute("target",path));
    if(!app.Place(item,parent,null,false))return "无法添加此入口。";
   }
   item.SetAttributeValue("target",path);item.SetAttributeValue("name",name);return null;
  }
  void CheckBatch(){
   app.root=XElement.Parse("<layout><item name='One' target='a'/><item name='Two' target='b'/><item name='Three' target='c'/><item name='Four' target='d'/><group name='Demo'><item name='Five' target='B'/></group></layout>");
   current=app.root;undo.Clear();redo.Clear();RefreshEntries(true);UpdateLayout();
   var all=Matches().ToArray();var original=Draft();
   Choose(all[0],ModifierKeys.None);Choose(all[2],ModifierKeys.Shift);Choose(all[1],ModifierKeys.Control);
   if(!Selection().SequenceEqual(new[]{all[0],all[2]}))throw new Exception("range toggle");
   initial=new HashSet<XElement>();
   UpdateBand(new Rect(3,4,40,((Border)rows.Children[2]).TranslatePoint(new Point(0,8),surface).Y));
   band.Visibility=Visibility.Collapsed;
   if(!Selection().SequenceEqual(all.Take(3)))throw new Exception("marquee");
   dragged=all[1];MoveEntry(app.root.Element("group"),null,false);dragged=null;
   if(String.Join("",Matches().Select(Target))!="bd"||String.Join("",app.root.Element("group").Elements().Select(Target))!="Bac")throw new Exception("batch conflict");
   var moved=Draft();Set("theme","mist");
   if(EntryKey(Key.Z,ModifierKeys.Control,true))throw new Exception("search keyboard isolation");
   EntryKey(Key.Z,ModifierKeys.Control,false);
   if(app.StyleKey!="mist"||!XNode.DeepEquals(CaptureEntries().tree,original))throw new Exception("batch undo");
   EntryKey(Key.Y,ModifierKeys.Control,false);
   if(!XNode.DeepEquals(CaptureEntries().tree,moved))throw new Exception("batch redo");
   RestoreEntries(true);
   all=Matches().ToArray();MoveMany(all.Take(2).ToArray(),current,all.Last(),true);
   if(redo.Count!=0||String.Join("",Matches().Select(Target))!="cdab")throw new Exception("batch reorder");
   string saved=System.IO.Path.Combine(System.IO.Path.GetTempPath(),Guid.NewGuid().ToString("N")+".xml");
   try{
    original.Save(saved);FirstRun.Save(saved,Draft());
    if(!XNode.DeepEquals(FirstRun.Read(saved),Draft())||!XNode.DeepEquals(FirstRun.Read(saved+".bak"),original))throw new Exception("batch persistence");
   }finally{File.Delete(saved);File.Delete(saved+".bak");}
   RestoreEntries(true);query.Text="o";EntryKey(Key.A,ModifierKeys.Control,false);RemoveEntries(Selection());
   if(Matches().Any()||app.root.Descendants("item").Count()!=2)throw new Exception("filtered remove");
   RestoreEntries(true);query.Clear();
   if(!XNode.DeepEquals(CaptureEntries().tree,original))throw new Exception("remove undo");
   undo.Clear();redo.Clear();
  }
  void CheckEntries(){
   page=2;RenderPage();UpdateLayout();
   current=app.root.Elements("group").OrderByDescending(g=>g.Elements().Count()).FirstOrDefault()??app.root;
   RefreshEntries(true);selected.UnionWith(Matches().Take(3));PaintSelection();UpdateLayout();
   var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
   bmp.Render((UIElement)Content);
   var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
   using(var stream=File.Create("entries.local.png"))png.Save(stream);
   var prior=app.root;
   Health(true);CheckHealth();CheckPersonalization();CheckBatch();
   app.root=new XElement("layout");current=app.root;
   string a=System.Reflection.Assembly.GetExecutingAssembly().Location,b=System.IO.Path.GetDirectoryName(a);
   if(ApplyEntry(null,"Test",a,false)!=null||ApplyEntry(null,"Duplicate",a,false)==null||ApplyEntry(null,"Demo",b,false)!=null)throw new Exception("add");
   var first=current.Element("item");var last=current.Elements().Last();
   dragged=first;MoveEntry(current,last,true);
   if(current.Elements().Last()!=first||ApplyEntry(null,"AI","",true)!=null)throw new Exception("order");
   MoveEntry(current,null,false);dragged=null;
   if(first.Parent!=current||ApplyEntry(first,"Updated",b,false)!=null)throw new Exception("move");
   query.Text="UPDated";if(Matches().Single()!=first)throw new Exception("filter");
   dragged=first;MoveEntry(app.root,null,false);dragged=null;
   if(first.Parent!=current)throw new Exception("duplicate move");
   string testPath=System.IO.Path.Combine(System.IO.Path.GetTempPath(),Guid.NewGuid().ToString("N")+".xml");
   try{
    new XElement("layout").Save(testPath);
    FirstRun.Save(testPath,Draft());
    if(!XNode.DeepEquals(FirstRun.Read(testPath),app.root)||FirstRun.Read(testPath+".bak").HasElements)
     throw new Exception("entry persistence");
   }finally{File.Delete(testPath);File.Delete(testPath+".bak");}
   first.Remove();query.Clear();Edit(null);app.root=prior;current=prior;RefreshEntries();
  }
  static string EntryName(string path){
   if(Directory.Exists(path))return new DirectoryInfo(path).Name;
   var name=System.IO.Path.GetFileNameWithoutExtension(path);
   return String.IsNullOrWhiteSpace(name)?System.IO.Path.GetFileName(path):name;
  }

  bool AddPicker(XElement repair=null,Window parent=null){
   var prior=CaptureEntries();
   var frame=new DockPanel{Background=Background,Margin=new Thickness(22,16,15,12)};
   var dlg=new Window{Owner=parent??this,Title=repair==null?"添加入口  /  "+Folder(current):"重新定位  /  "+NameOf(repair),Background=Background,
    FontFamily=FontFamily,Width=490,Height=Math.Min(644,SystemParameters.WorkArea.Height-20),
    WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,Content=frame};
   dlg.SourceInitialized+=(s,e)=>MatchCaption(dlg);
   var footer=new DockPanel{Margin=new Thickness(0,12,0,0)};
   Side(frame,footer,Dock.Bottom);
   var error=Label("",12,"#FFBEAC");
   var panel=new StackPanel();
   var scroll=Pane();scroll.Content=panel;frame.Children.Add(scroll);
   var name=Field(repair==null?"":NameOf(repair));var path=Field("");var search=Field("");
   if(repair!=null){
    var old=Label("原目标  ·  "+Target(repair),12,"#B9BFCA");
    old.TextWrapping=TextWrapping.NoWrap;old.TextTrimming=TextTrimming.CharacterEllipsis;old.ToolTip=Target(repair);
    old.Margin=new Thickness(0,0,0,10);panel.Children.Add(old);
   }
   string selectedApp=null,automatic="";
   var icon=new Image{Width=28,Height=28,Margin=new Thickness(0,0,10,7)};
   var chosen=new DockPanel{Visibility=Visibility.Collapsed};
   var advanced=new Expander{Header="高级选项",Foreground=Ink("#B9BFCA"),Margin=new Thickness(0,7,0,6)};
   var manual=new StackPanel();advanced.Content=manual;
   manual.Children.Add(Label("目标路径",12));manual.Children.Add(path);
   var prompt=Label("＋  拖入应用、快捷方式、文件或文件夹",15,"#E4C58F");
   prompt.HorizontalAlignment=HorizontalAlignment.Center;
   var instructions=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
   instructions.Children.Add(prompt);
   var tip=Label("也可点击选择文件  ·  原文件保留在原处",11,"#B9BFCA");
   tip.HorizontalAlignment=HorizontalAlignment.Center;tip.Margin=new Thickness(0,4,0,0);instructions.Children.Add(tip);
   var zone=new Border{Child=instructions,Height=78,Background=Ink("#24262C"),BorderBrush=Ink("#79684E"),
    BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),AllowDrop=true,Cursor=Cursors.Hand,
    Margin=new Thickness(0,0,7,9)};
   panel.Children.Add(zone);
   var buttons=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=3};
   panel.Children.Add(buttons);
   path.TextChanged+=(s,e)=>{
    selectedApp=null;error.Text="";icon.Source=null;
    if(name.Text==automatic)name.Clear();
    chosen.Visibility=String.IsNullOrWhiteSpace(path.Text)?Visibility.Collapsed:Visibility.Visible;
   };
   Action<string,string> select=(target,title)=>{
    path.Text=target;error.Text="";
    selectedApp=title==null?null:target;
    string next=title??EntryName(target);
    if(name.Text==automatic||String.IsNullOrWhiteSpace(name.Text))name.Text=next;
    automatic=next;icon.Source=app.ReadIcon(target);
    chosen.ToolTip=target;scroll.ScrollToTop();
   };
   Action<bool> browse=program=>{
    var open=new Microsoft.Win32.OpenFileDialog{DereferenceLinks=false,CheckFileExists=true,
     Filter=program?"应用与快捷方式|*.exe;*.lnk;*.url;*.appref-ms|所有文件|*.*":"所有文件|*.*"};
    if(open.ShowDialog(dlg)==true)select(open.FileName,null);
   };
   zone.MouseLeftButtonUp+=(s,e)=>browse(false);
   zone.DragOver+=(s,e)=>{
    e.Handled=true;e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?
     (e.AllowedEffects&(DragDropEffects.Copy|DragDropEffects.Link)):DragDropEffects.None;
    if((e.Effects&DragDropEffects.Copy)!=0)e.Effects=DragDropEffects.Copy;
    zone.BorderBrush=Ink("#E4C58F");
   };
   zone.DragLeave+=(s,e)=>zone.BorderBrush=Ink("#79684E");
   Action<string[]> drop=files=>{
    if(files==null||files.Length!=1){error.Text="请一次拖入一个文件或文件夹。";return;}
    select(files[0],null);
   };
   zone.Drop+=(s,e)=>{
    e.Handled=true;zone.BorderBrush=Ink("#79684E");
    e.Effects=(e.AllowedEffects&DragDropEffects.Copy)!=0?DragDropEffects.Copy:e.AllowedEffects&DragDropEffects.Link;
    if(e.Effects!=DragDropEffects.None)drop(e.Data.GetData(DataFormats.FileDrop) as string[]);
   };
   buttons.Children.Add(Btn("应用程序",()=>browse(true)));
   buttons.Children.Add(Btn("文件夹",()=>{
    using(var folder=new System.Windows.Forms.FolderBrowserDialog{Description="选择要添加到侧栏的文件夹",ShowNewFolderButton=false}){
     if(folder.ShowDialog()==System.Windows.Forms.DialogResult.OK)select(folder.SelectedPath,null);
    }
   }));
   buttons.Children.Add(Btn("文件",()=>browse(false)));
   Side(chosen,icon,Dock.Left);
   var caption=Label("显示名称",12);caption.Margin=new Thickness(0,0,10,7);Side(chosen,caption,Dock.Left);
   chosen.Children.Add(name);panel.Children.Add(chosen);panel.Children.Add(advanced);
   var heading=Label("从本机应用中选择",13,"#E4C58F");heading.Margin=new Thickness(0,10,0,9);
   panel.Children.Add(heading);
   var hint=Label("搜索应用名称",12,"#979FAB");hint.Margin=new Thickness(11,0,0,7);hint.IsHitTestVisible=false;
   var box=new Grid();box.Children.Add(search);box.Children.Add(hint);panel.Children.Add(box);
   var results=new StackPanel();panel.Children.Add(results);results.Children.Add(Label("正在读取开始菜单…",12));
   var ok=Btn(repair==null?"添加":"更新入口",()=>{
    string target=path.Text.Trim().Trim('"');
    if(name.Text.Trim()==""&&(File.Exists(target)||Directory.Exists(target)))name.Text=EntryName(target);
    string problem=ApplyEntry(repair,name.Text,target,false,selectedApp);
    if(problem!=null){error.Text=problem;return;}
    dlg.DialogResult=true;
   },true);
   ok.IsEnabled=false;ok.Opacity=.45;
   path.TextChanged+=(s,e)=>{
    ok.IsEnabled=!String.IsNullOrWhiteSpace(path.Text);ok.Opacity=ok.IsEnabled?1:.45;
    chosen.ToolTip=path.Text;
   };
   Side(footer,ok,Dock.Right);
   var cancel=Btn("取消",dlg.Close);cancel.IsCancel=true;Side(footer,cancel,Dock.Right);footer.Children.Add(error);
   var task=new System.Threading.Tasks.TaskCompletionSource<System.Collections.Generic.IDictionary<string,string>>();
   var worker=new System.Threading.Thread(()=>{
    try{task.SetResult(FirstRun.Discover(true));}
    catch(Exception ex){task.SetException(ex);}
   });
   worker.IsBackground=true;worker.SetApartmentState(System.Threading.ApartmentState.STA);
   dlg.Loaded+=async (s,e)=>{
    worker.Start();
    System.Collections.Generic.IDictionary<string,string> apps;
    try{apps=await task.Task;}
    catch{apps=new System.Collections.Generic.Dictionary<string,string>();}
    if(!dlg.IsVisible)return;
    var catalog=apps.Where(x=>!String.IsNullOrEmpty(x.Value)).OrderBy(x=>x.Key,StringComparer.CurrentCultureIgnoreCase).ToArray();
    int limit=10;
    Action render=null;
    render=()=>{
     results.Children.Clear();
     var found=catalog.Where(x=>x.Key.IndexOf(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0).ToArray();
     if(found.Length==0)results.Children.Add(Label(catalog.Length==0?"未读取到应用，请使用上方按钮选择。":"没有匹配的应用，试试其他名称。",12));
     foreach(var entry in found.Take(limit)){
      string target=@"shell:AppsFolder\"+entry.Value;
      var b=Btn("",()=>select(target,entry.Key));
      var line=new StackPanel{Orientation=Orientation.Horizontal,Width=350};
      line.Children.Add(new Image{Source=app.ReadIcon(target),Height=22,Width=22,Margin=new Thickness(0,0,12,0)});
      line.Children.Add(new TextBlock{Text=entry.Key,VerticalAlignment=VerticalAlignment.Center,MaxWidth=320,TextTrimming=TextTrimming.CharacterEllipsis});
      b.Content=line;b.ToolTip=entry.Key;
      b.Height=39;results.Children.Add(b);
     }
     if(found.Length>limit)results.Children.Add(Btn("显示更多",()=>{limit+=15;render();}));
    };
    search.TextChanged+=(o,a)=>{limit=10;hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Hidden;render();};
    render();
    if(!testing)return;
    dlg.UpdateLayout();
    var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap((int)frame.ActualWidth+40,(int)frame.ActualHeight+30,96,96,PixelFormats.Pbgra32);
    bmp.Render(frame);
    var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
    using(var stream=File.Create("picker.local.png"))png.Save(stream);
    drop(new[]{System.Reflection.Assembly.GetExecutingAssembly().Location});
    if(name.Text!="Foldspace"||!ok.IsEnabled)throw new Exception("drop file");
    drop(new[]{AppDomain.CurrentDomain.BaseDirectory});
    if(name.Text!=EntryName(path.Text))throw new Exception("drop directory");
    if(catalog.Length>0){
     search.Text=catalog[0].Key;
     ((Button)results.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
     if(selectedApp==null||name.Text!=catalog[0].Key)throw new Exception("app selection");
     if(ApplyEntry(null,name.Text,path.Text,false,selectedApp)!=null||Target(current.Elements().Last())!=selectedApp)throw new Exception("app target");
    }
    File.WriteAllText("picker.log","App count: "+catalog.Length);
    dlg.Close();
   };
   if(dlg.ShowDialog()!=true)return false;
   Remember(prior);
   if(repair==null)query.Clear();
   RefreshEntries(repair==null);if(repair==null)list.ScrollToBottom();
   return true;
  }
  void Edit(XElement item,bool group=false){
   if(item==null&&!group){AddPicker();return;}
   var prior=CaptureEntries();
   var panel=new StackPanel{Margin=new Thickness(22)};
   var dlg=new Window{Title=group?(item==null?"新建分组":"编辑分组"):"编辑入口 · "+Folder(item.Parent),
    Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,FontFamily=FontFamily,
    Width=440,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,Content=panel};
   dlg.SourceInitialized+=(s,e)=>MatchCaption(dlg);
   var name=Field(item==null?"":NameOf(item));var path=Field(group?"":Target(item));
   panel.Children.Add(Label(group?"分组名称":"显示名称"));panel.Children.Add(name);
   if(!group){
    panel.Children.Add(Label("目标文件或文件夹"));
    var pick=new DockPanel();panel.Children.Add(pick);
    Side(pick,Btn("浏览…",()=>{
     var open=new Microsoft.Win32.OpenFileDialog{DereferenceLinks=false,CheckFileExists=true};
     if(open.ShowDialog(dlg)!=true)return;
     path.Text=open.FileName;
     if(String.IsNullOrWhiteSpace(name.Text))name.Text=System.IO.Path.GetFileNameWithoutExtension(path.Text);
    }),Dock.Right);pick.Children.Add(path);
   }
   var acceptArt=ArtEditor(app,dlg,panel,name,path,item,group);
   var error=Label("",12,"#FFBEAC");panel.Children.Add(error);
   var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};
   panel.Children.Add(buttons);
   var cancel=Btn("取消",dlg.Close);cancel.IsCancel=true;buttons.Children.Add(cancel);
   var ok=Btn("确定",()=>{
    string problem=ApplyEntry(item,name.Text,path.Text,group);
    if(problem!=null){error.Text=problem;return;}
    acceptArt(item??current);
    dlg.DialogResult=true;
   },true);ok.IsDefault=true;buttons.Children.Add(ok);
   dlg.Loaded+=(s,e)=>name.Focus();
   if(testing)dlg.Loaded+=(s,e)=>{
    panel.Background=Background;
    panel.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().Single().Children.OfType<Button>()
     .Single(b=>(string)b.ToolTip=="星轨").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    dlg.UpdateLayout();
    var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap((int)dlg.ActualWidth,(int)dlg.ActualHeight,96,96,PixelFormats.Pbgra32);
    bmp.Render(panel);
    var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
    using(var stream=File.Create("group-editor.local.png"))png.Save(stream);
    ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   };
   if(dlg.ShowDialog()==true){Remember(prior);if(item==null)query.Clear();RefreshEntries(item==null);if(item==null&&!group)list.ScrollToBottom();}
  }
 }
}
