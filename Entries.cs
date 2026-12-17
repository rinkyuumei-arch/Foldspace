using System;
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
  void InitEntries(){
   current=app.root;
   var tools=new DockPanel();
   Side(manager,tools,Dock.Top);
   Side(tools,Btn("＋ 添加入口",()=>Edit(null),true),Dock.Right);
   Side(tools,Btn("新建分组",()=>Edit(null,true)),Dock.Right);
   var hint=Label("搜索全部入口",12,"#979FAB");hint.Margin=new Thickness(11,0,0,7);hint.IsHitTestVisible=false;
   var search=new Grid();search.Children.Add(query);search.Children.Add(hint);tools.Children.Add(search);
   query.TextChanged+=(s,e)=>{hint.Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Hidden;RefreshEntries(true);};
   status.Margin=new Thickness(0,5,0,12);Side(manager,status,Dock.Top);
   var left=Pane();left.Width=136;left.Content=folders;left.Margin=new Thickness(0,0,10,0);
   Side(manager,left,Dock.Left);
   list.Content=rows;manager.Children.Add(list);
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
   if(reset)list.ScrollToTop();
   folders.Children.Clear();rows.Children.Clear();
   foreach(var g in new[]{app.root}.Concat(app.root.Elements("group"))){
    var button=Btn("",()=>{current=g;query.Clear();RefreshEntries(true);},current==g);
    button.Padding=new Thickness(8,0,8,0);
    button.Content=new TextBlock{Text=Folder(g)+"   "+g.Elements("item").Count(),TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=94};
    button.ToolTip=Folder(g);
    button.AllowDrop=true;
    button.DragOver+=(s,e)=>{e.Handled=true;e.Effects=dragged==null?DragDropEffects.None:DragDropEffects.Move;if(dragged!=null)Paint(button,true);};
    button.DragLeave+=(s,e)=>Paint(button,current==g);
    button.Drop+=(s,e)=>{e.Handled=true;Paint(button,current==g);MoveEntry(g,null,false);};
    folders.Children.Add(button);
   }
   bool search=query.Text.Trim().Length>0;
   var items=Matches().ToArray();
   status.Text=(search?"全部分组":Folder(current))+"  /  "+items.Length+"     拖到左侧分组移动"+(search?"，清空搜索后可排序":"，拖到行间排序");
   foreach(var item in items)rows.Children.Add(EntryRow(item,search));
   if(items.Length==0)rows.Children.Add(Label(search?"没有匹配的入口":"这里还没有入口，点击上方添加。"));
  }
  void MoveEntry(XElement dest,XElement anchor,bool after){
   if(dragged==null||dragged==anchor)return;
   if(!app.Place(dragged,dest,anchor,after)){status.Text="目标分组已有相同入口，已保留原位置。";return;}
   RefreshEntries();
   if(anchor==null)status.Text="已移到「"+Folder(dest)+"」，保存设置后生效。";
  }
  Border EntryRow(XElement item,bool search){
   var line=new DockPanel();
   var row=new Border{Child=line,CornerRadius=new CornerRadius(8),Background=Ink("#20242C"),
    Margin=new Thickness(0,0,7,5),Padding=new Thickness(8,4,0,4),BorderThickness=new Thickness(0,2,0,2),
    BorderBrush=Brushes.Transparent,AllowDrop=!search};
   var grip=Label("⠿",16,"#A1A7B3");grip.Width=21;Side(line,grip,Dock.Left);
   Side(line,new Image{Source=app.ReadIcon(Target(item)),Width=25,Height=25,Margin=new Thickness(0,0,10,0)},Dock.Left);
   var remove=Btn("移除",()=>{
    if(MessageBox.Show(this,"从「"+Folder(item.Parent)+"」移除「"+NameOf(item)+"」？原文件会保留。","移除入口",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){
     item.Remove();RefreshEntries();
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
   line.MouseLeftButtonDown+=(s,e)=>start=e.GetPosition(line);
   line.PreviewMouseLeftButtonUp+=(s,e)=>start=null;
   line.MouseMove+=(s,e)=>{
    if(!start.HasValue||e.LeftButton!=MouseButtonState.Pressed||dragged!=null)return;
    var delta=e.GetPosition(line)-start.Value;
    if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
    start=null;dragged=item;
    try{DragDrop.DoDragDrop(line,new DataObject("Foldspace.Manager",NameOf(item)),DragDropEffects.Move);}
    finally{dragged=null;row.BorderBrush=Brushes.Transparent;}
   };
   row.DragOver+=(s,e)=>{
    e.Handled=true;e.Effects=DragDropEffects.None;
    if(dragged==null||dragged==item)return;
    e.Effects=DragDropEffects.Move;
    row.BorderBrush=Ink("#E4C58F");
    bool after=e.GetPosition(row).Y>=row.ActualHeight/2;
    row.BorderThickness=new Thickness(0,after?0:2,0,after?2:0);
   };
   row.DragLeave+=(s,e)=>row.BorderBrush=Brushes.Transparent;
   row.Drop+=(s,e)=>{e.Handled=true;row.BorderBrush=Brushes.Transparent;MoveEntry(current,item,e.GetPosition(row).Y>=row.ActualHeight/2);};
   return row;
  }
  string ApplyEntry(XElement item,string name,string path,bool group){
   name=name.Trim();path=path.Trim().Trim('"');
   if(name=="")return "请填写名称。";
   if(group){
    if(new[]{app.root}.Concat(app.root.Elements("group")).Any(g=>String.Equals(Folder(g),name,StringComparison.OrdinalIgnoreCase)))return "已有同名分组。";
    current=new XElement("group",new XAttribute("name",name));app.root.Add(current);return null;
   }
   if(path=="")return "请选择目标文件或填写路径。";
   var parent=item==null?current:item.Parent;
   if(item==null||path!=Target(item)){
    if(!File.Exists(path)&&!Directory.Exists(path))return "找不到目标，请选择已有文件或文件夹。";
    path=System.IO.Path.GetFullPath(path);
    if(parent.Elements("item").Any(i=>i!=item&&String.Equals(Target(i),path,StringComparison.OrdinalIgnoreCase)))return "此分组已有相同目标。";
   }
   if(item==null){
    item=new XElement("item",new XAttribute("target",path));
    if(!app.Place(item,parent,null,false))return "无法添加此入口。";
   }
   item.SetAttributeValue("target",path);item.SetAttributeValue("name",name);return null;
  }
  void CheckEntries(){
   page=2;RenderPage();UpdateLayout();
   var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
   bmp.Render((UIElement)Content);
   var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
   using(var stream=File.Create("entries.local.png"))png.Save(stream);
   var prior=app.root;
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
   first.Remove();query.Clear();app.root=prior;current=prior;RefreshEntries();
  }
  void Edit(XElement item,bool group=false){
   var panel=new StackPanel{Margin=new Thickness(22)};
   var dlg=new Window{Title=group?"新建分组":(item==null?"添加到 ":"编辑入口 · ")+Folder(item==null?current:item.Parent),
    Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,FontFamily=FontFamily,
    Width=440,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,Content=panel};
   dlg.SourceInitialized+=(s,e)=>MatchCaption(dlg);
   var name=Field(item==null?"":NameOf(item));var path=Field(item==null?"":Target(item));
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
   var error=Label("",12,"#FFBEAC");panel.Children.Add(error);
   var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};
   panel.Children.Add(buttons);
   var cancel=Btn("取消",dlg.Close);cancel.IsCancel=true;buttons.Children.Add(cancel);
   var ok=Btn("确定",()=>{
    string problem=ApplyEntry(item,name.Text,path.Text,group);
    if(problem!=null){error.Text=problem;return;}
    dlg.DialogResult=true;
   },true);ok.IsDefault=true;buttons.Children.Add(ok);
   dlg.Loaded+=(s,e)=>name.Focus();
   if(dlg.ShowDialog()==true){if(item==null)query.Clear();RefreshEntries(item==null);if(item==null&&!group)list.ScrollToBottom();}
  }
 }
}
