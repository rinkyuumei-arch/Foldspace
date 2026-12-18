using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Foldspace {
 readonly Dictionary<string,BitmapSource> artwork=new Dictionary<string,BitmapSource>();
 static string IconDir(string layout){return Path.Combine(Path.GetDirectoryName(layout),"Foldspace-icons");}
 static BitmapSource DecodeArt(string source){
  using(var stream=File.OpenRead(source)){
   if(stream.Length>16*1024*1024)throw new InvalidDataException("请选择 16 MB 以内的图标。");
   var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
   if(!(decoder is PngBitmapDecoder||decoder is IconBitmapDecoder))throw new InvalidDataException("只支持 PNG 或 ICO。");
   var frame=decoder.Frames.OrderByDescending(f=>f.PixelWidth).First();
   int size=Math.Max(frame.PixelWidth,frame.PixelHeight);
   if(size>4096||size<1)throw new InvalidDataException("图片边长需在 1 到 4096 像素之间。");
   double scale=Math.Min(1,128.0/size);
   int w=Math.Max(1,(int)Math.Round(frame.PixelWidth*scale)),h=Math.Max(1,(int)Math.Round(frame.PixelHeight*scale));
   var visual=new DrawingVisual();RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
   using(var dc=visual.RenderOpen())dc.DrawImage(frame,new Rect(0,0,w,h));
   var result=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
   result.Render(visual);result.Freeze();return result;
  }
 }
 string ImportArt(string source){
  var key=Guid.NewGuid().ToString("N");
  artwork[key]=DecodeArt(source);return key;
 }
 void SaveArt(XElement layout,string location){
  foreach(var key in layout.Descendants().Attributes("art").Select(a=>a.Value).Distinct()){
   BitmapSource image;Guid id;
   if(!Guid.TryParseExact(key,"N",out id)||!artwork.TryGetValue(key,out image))continue;
   string dir=IconDir(location);Directory.CreateDirectory(dir);
   var path=Path.Combine(dir,key+".png");
   if(File.Exists(path))continue;
   var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
   string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))encoder.Save(output);
   File.Move(tmp,path);
  }
 }
 ImageSource EntryArt(XElement item,bool editor=false){
  string key=(string)item.Attribute("art");Guid id;
  if(key!=null&&Guid.TryParseExact(key,"N",out id)){
   BitmapSource image;
   if(artwork.TryGetValue(key,out image))return image;
   try{return artwork[key]=DecodeArt(Path.Combine(IconDir(file),key+".png"));}
   catch(Exception){ /* Keep the entry usable when its local image cannot be decoded. */ }
  }
  if(item.Name=="item")return ReadIcon(Target(item));
  string symbol=(string)item.Attribute("symbol")??NameOf(item);
  return editor?Symbols.Art(symbol):Symbol(symbol);
 }

 void QuickIcon(XElement group,string location,Action<Window> onReady=null){
  if(inSettings||group.Parent!=root||group.Name!="group")return;
  inSettings=true;pending=null;edgeWait.Reset();
  var before=artwork.Keys.ToArray();
  try{
   var draft=new XElement(root);
   var target=draft.Elements("group").ElementAt(group.ElementsBeforeSelf("group").Count());
   if(!Center.PickIcon(this,target,onReady)||XNode.DeepEquals(target,group))return;
   SaveArt(draft,location);
   FirstRun.Save(location,draft);
   group.SetAttributeValue("symbol",(string)target.Attribute("symbol"));
   group.SetAttributeValue("art",(string)target.Attribute("art"));
   bool expanded=active==group;
   Build();Reveal();if(expanded)Expand(group);
  }catch(Exception ex){
   if(onReady!=null)throw;
   MessageBox.Show(this,ex.Message,"更换分组图标失败");
  }finally{
   foreach(var k in artwork.Keys.Except(before).ToArray())
    if(k!=(string)group.Attribute("art"))artwork.Remove(k);
   inSettings=false;hold=false;away=0;
  }
 }
 void CheckQuickIcon(XElement group){
  var menu=Menu(group);
  if((string)((MenuItem)menu.Items[0]).Header!="更换分组图标…")throw new Exception("quick icon menu");
  var temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".xml");
  var original=new XElement(root);
  Action<Window> select=win=>{
   var panel=(StackPanel)win.Content;
   var grid=panel.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().Single();
   grid.Children.OfType<Button>().Single(b=>(string)b.ToolTip=="星轨").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  };
  try{
   root.Save(temp);
   QuickIcon(group,temp,win=>{select(win);win.Close();});
   if(!XNode.DeepEquals(original,root)||File.Exists(temp+".bak"))throw new Exception("quick cancel");
   QuickIcon(group,temp,win=>{
    select(win);win.UpdateLayout();
    var panel=(StackPanel)win.Content;
    var shot=new RenderTargetBitmap((int)win.ActualWidth,(int)win.ActualHeight,96,96,PixelFormats.Pbgra32);
    shot.Render(panel);
    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(shot));
    using(var stream=File.Create("quick-icon.local.png"))encoder.Save(stream);
    panel.Children.OfType<StackPanel>().Last().Children.OfType<Button>().Single(b=>b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   });
   if((string)group.Attribute("symbol")!="星轨"||!XNode.DeepEquals(FirstRun.Read(temp),root))throw new Exception("quick save");
   QuickIcon(group,temp,win=>{
    var panel=(StackPanel)win.Content;
    var buttons=panel.Children.OfType<StackPanel>().SelectMany(p=>p.Children.OfType<Button>()).ToArray();
    buttons.Single(b=>(string)b.Content=="恢复默认").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    buttons.Single(b=>b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   });
   if(!XNode.DeepEquals(original,root)||!XNode.DeepEquals(original,FirstRun.Read(temp)))throw new Exception("quick reset");
  }finally{File.Delete(temp);File.Delete(temp+".bak");}
 }
 sealed partial class Center {
  internal static bool PickIcon(Foldspace owner,XElement group,Action<Window> onReady){
   var panel=new StackPanel{Margin=new Thickness(22),Background=Ink("#191C22")};
   var dlg=new Window{Owner=owner,Title="更换分组图标  /  "+NameOf(group),Width=440,
    WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=panel.Background,
    FontFamily=new FontFamily("Microsoft YaHei UI"),ResizeMode=ResizeMode.NoResize,
    SizeToContent=SizeToContent.Height,Content=panel,ShowInTaskbar=false};
   dlg.SourceInitialized+=(s,e)=>MatchCaption(dlg);
   panel.Children.Add(Label(NameOf(group),18,"#F7F3EA"));
   var apply=ArtEditor(owner,dlg,panel,null,null,group,true);
   panel.Children.Add(Label("选择内置图标，或导入 PNG、ICO 图片。",12,"#B9BFCA"));
   var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,18,0,0)};
   panel.Children.Add(actions);
   var cancel=Btn("取消",dlg.Close);cancel.IsCancel=true;actions.Children.Add(cancel);
   var ok=Btn("应用",()=>{apply(group);dlg.DialogResult=true;},true);ok.IsDefault=true;actions.Children.Add(ok);
   if(onReady!=null)dlg.Loaded+=(s,e)=>onReady(dlg);
   return dlg.ShowDialog()==true;
  }
  void CheckPersonalization(){
   var prior=app.root;
   app.root=XElement.Parse("<layout><group name='A'><item name='A1' target='one'/><item name='A2' target='two'/></group><group name='B'><item name='B1' target='ONE'/></group></layout>");
   current=app.root.Element("group");undo.Clear();redo.Clear();RefreshEntries(true);
   var original=Draft();
   ReorderGroup(current,app.root.Elements().Last(),true);
   if(current!=app.root.Elements().Last())throw new Exception("group order");
   RestoreEntries(true);
   FinishGroup(current,app.root.Elements().Last());
   if(current.Elements().Single().Attribute("target").Value!="one"||app.root.Elements().Last().Elements().Count()!=2)throw new Exception("merge conflict");
   RestoreEntries(true);
   FinishGroup(current,null);RestoreEntries(true);
   if(!XNode.DeepEquals(original,Draft()))throw new Exception("group undo");
   FinishGroup(current,app.root);
   if(app.root.Elements("item").Count()!=2||app.root.Elements("group").Count()!=1)throw new Exception("merge to favorites");
   RestoreEntries(true);
   if(ApplyEntry(current,"B","",true)==null||ApplyEntry(current,"Sky","",true)!=null)throw new Exception("group rename");
   Edit(current,true);
   if((string)current.Attribute("symbol")!="星轨")throw new Exception("picker commit");
   RestoreEntries(true);
   if(current.Attribute("symbol")!=null)throw new Exception("picker undo");
   var temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(temp);
   var png=Path.Combine(temp,"sample.png");
   // Exercise ICO decoding from a standalone release, without the source tree.
   var ico=Path.Combine(temp,"sample.ico");
   using(var icon=System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location))
   using(var stream=File.Create(ico))icon.Save(stream);
   var key=app.ImportArt(ico);File.Delete(ico);
   var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(app.artwork[key]));
   using(var stream=File.Create(png))encoder.Save(stream);
   var custom=app.ImportArt(png);File.Delete(png);
   current.SetAttributeValue("art",key);current.Element("item").SetAttributeValue("art",custom);
   var location=Path.Combine(temp,"layout.xml");
   app.SaveArt(Draft(),location);
   foreach(string k in new[]{key,custom}){
    var copy=Path.Combine(IconDir(location),k+".png");
    if(DecodeArt(copy).PixelWidth<1)throw new Exception("stored icon");
    File.Delete(copy);
   }
   Directory.Delete(IconDir(location));Directory.Delete(temp);
   current.SetAttributeValue("art",null);current.SetAttributeValue("symbol","星轨");
   if(!(app.EntryArt(current) is DrawingImage))throw new Exception("symbol fallback");
   app.root=prior;current=app.root;undo.Clear();redo.Clear();RefreshEntries(true);
  }
  Button manageGroup;
  XElement sortingGroup;
  void GroupButton(Button button,XElement group){
   var face=new StackPanel{Orientation=Orientation.Horizontal};
   face.Children.Add(new Border{Background=Ink("#191C22"),CornerRadius=new CornerRadius(5),
    Width=23,Height=23,Margin=new Thickness(0,0,5,0),Child=new Image{Width=17,Height=17,
    Source=group==app.root?Symbols.Art("cube"):app.EntryArt(group,true)}});
   face.Children.Add(new TextBlock{Text=Folder(group),MaxWidth=52,TextTrimming=TextTrimming.CharacterEllipsis});
   face.Children.Add(new TextBlock{Text="  "+group.Elements("item").Count(),FontSize=11,VerticalAlignment=VerticalAlignment.Center});
   button.Content=face;
   if(group==app.root)return;
   Point? start=null;
   button.PreviewMouseLeftButtonDown+=(s,e)=>start=e.GetPosition(button);
   button.PreviewMouseLeftButtonUp+=(s,e)=>start=null;
   button.PreviewMouseMove+=(s,e)=>{
    if(!start.HasValue||!button.IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed||sortingGroup!=null)return;
    if((e.GetPosition(button)-start.Value).Length<SystemParameters.MinimumVerticalDragDistance)return;
    start=null;button.ReleaseMouseCapture();sortingGroup=group;
    try{DragDrop.DoDragDrop(button,new DataObject("Foldspace.Group",Folder(group)),DragDropEffects.Move);}
    finally{sortingGroup=null;}
   };
  }
  void ReorderGroup(XElement source,XElement target,bool after){
   if(source==null||target==source||target==app.root||source==app.root)return;
   var prior=CaptureEntries();
   source.Remove();if(after)target.AddAfterSelf(source);else target.AddBeforeSelf(source);
   current=source;Remember(prior);query.Clear();RefreshEntries(true);
  }
  void FinishGroup(XElement source,XElement dest){
   if(source==app.root||source==dest)return;
   var prior=CaptureEntries();
   int moved=0;
   if(dest!=null){
    foreach(var item in source.Elements("item").ToArray())if(app.Place(item,dest,null,false))moved++;
   }
   int left=source.Elements("item").Count();
   if(dest==null||left==0){source.Remove();current=dest??app.root;}
   else current=source;
   Remember(prior);query.Clear();RefreshEntries(true);
   status.Text=dest==null?"已移除分组及其中的入口，原文件保留。":"已移动 "+moved+" 项。"+(left==0?"原分组已合并。":left+" 项重复，保留在原分组。");
  }
  void GroupActions(){
   var source=current;
   if(source==app.root)return;
   var menu=new ContextMenu{PlacementTarget=manageGroup};
   AddMenu(menu,"编辑名称与图标…",()=>Edit(source,true));
   var prev=source.ElementsBeforeSelf("group").LastOrDefault();
   var next=source.ElementsAfterSelf("group").FirstOrDefault();
   if(prev!=null)AddMenu(menu,"上移",()=>ReorderGroup(source,prev,false));
   if(next!=null)AddMenu(menu,"下移",()=>ReorderGroup(source,next,true));
   var merge=new MenuItem{Header="合并到…"};
   foreach(var dest in new[]{app.root}.Concat(app.root.Elements("group")).Where(g=>g!=source)){
    var option=new MenuItem{Header=Folder(dest)};
    option.Click+=(s,e)=>{
     if(MessageBox.Show(this,"将「"+Folder(source)+"」合并到「"+Folder(dest)+"」？重复入口留在原组，原组为空时移除。","合并分组",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)FinishGroup(source,dest);
    };
    merge.Items.Add(option);
   }
   menu.Items.Add(merge);
   AddMenu(menu,"移除分组…",()=>{
    if(MessageBox.Show(this,"移除「"+Folder(source)+"」及其中 "+source.Elements().Count()+" 个入口？原文件保留。如需保留入口，请取消后选择合并。","移除分组",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes)FinishGroup(source,null);
   });
   menu.IsOpen=true;
  }

  static Action<XElement> ArtEditor(Foldspace app,Window dlg,StackPanel panel,TextBox name,TextBox path,XElement item,bool group){
   var sample=item==null?new XElement("group"):new XElement(item);
   var previewIcon=new Image{Width=38,Height=38};
   var choices=new Dictionary<string,Button>();
   var strip=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,10,0,12)};
   strip.Children.Add(new Border{Child=previewIcon,Background=Ink("#101318"),CornerRadius=new CornerRadius(11),
    Width=56,Height=56,Margin=new Thickness(0,0,14,0)});
   Action refresh=()=>{
    if(name!=null)sample.SetAttributeValue("name",name.Text.Trim());
    if(!group)sample.SetAttributeValue("target",path.Text);
    previewIcon.Source=app.EntryArt(sample,true);
    foreach(var pair in choices){
     bool active=(string)sample.Attribute("symbol")==pair.Key;
     pair.Value.Background=Ink(active?"#58472B":"#292D36");
    }
   };
   Action clear=()=>{sample.SetAttributeValue("art",null);sample.SetAttributeValue("symbol",null);};
   strip.Children.Add(Btn("选择图片…",()=>{
    var pick=new Microsoft.Win32.OpenFileDialog{Filter="图标文件|*.png;*.ico",CheckFileExists=true};
    if(pick.ShowDialog(dlg)!=true)return;
    try{
     var key=app.ImportArt(pick.FileName);clear();sample.SetAttributeValue("art",key);refresh();
    }catch(Exception ex){MessageBox.Show(dlg,"无法使用这张图片。\n"+ex.Message,"选择图标");}
   }));
   strip.Children.Add(Btn("恢复默认",()=>{clear();refresh();}));
   panel.Children.Add(strip);
   if(group){
    if(name!=null)name.TextChanged+=(s,e)=>refresh();
    var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=6};
    panel.Children.Add(grid);
    foreach(var key in new[]{"游戏","AI","学习","临时","日常","工具","桌面","星轨","月相","创作","音乐","长剑"}){
     var b=Btn("",()=>{clear();sample.SetAttributeValue("symbol",key);refresh();});
     b.ToolTip=key;b.Content=new Image{Source=Symbols.Art(key),Width=25,Height=25};b.Height=45;
     choices.Add(key,b);
     grid.Children.Add(b);
    }
   }else path.LostKeyboardFocus+=(s,e)=>refresh();
   refresh();
   return target=>{
    target.SetAttributeValue("art",(string)sample.Attribute("art"));
    target.SetAttributeValue("symbol",(string)sample.Attribute("symbol"));
   };
  }
 }
}
