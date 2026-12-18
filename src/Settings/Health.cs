using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

partial class Foldspace {
 sealed partial class Center {
  enum Condition { Found, Missing, Unknown }
  sealed class Finding {
   public XElement item;
   public Condition state;
   public string reason,key;
   public int copies;
   public Finding Report(Condition result,string text){state=result;reason=text;return this;}
  }
  static bool LocalPath(string path){
   return path.Length>=3&&Char.IsLetter(path[0])&&path[1]==':'&&(path[2]=='\\'||path[2]=='/');
  }
  static string Identity(string path){
   if(LocalPath(path)){
    try{return Path.GetFullPath(path).TrimEnd('\\').ToUpperInvariant();}
    catch(ArgumentException){}catch(IOException){}catch(NotSupportedException){}
   }
   return path;
  }
  static void ReleaseHealthObject(object obj){
   if(obj!=null&&Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);
  }
  static Finding Inspect(XElement item){
   string path=Target(item);
   var result=new Finding{item=item,key=Identity(path)};
   bool shortcut=false;
   try{
    if(path.StartsWith(@"shell:AppsFolder\",StringComparison.Ordinal)){
     dynamic shell=null,folder=null,entry=null;
     try{
      shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application",true));
      folder=shell.NameSpace("shell:AppsFolder");
      entry=folder.ParseName(path.Substring(17));
      return entry==null?result.Report(Condition.Missing,"开始菜单中未找到该应用"):
       result.Report(Condition.Found,"开始菜单中已注册");
     }finally{ReleaseHealthObject((object)entry);ReleaseHealthObject((object)folder);ReleaseHealthObject((object)shell);}
    }
    for(;;){
     if(!LocalPath(path))return result.Report(Condition.Unknown,"网络位置或特殊启动方式，未尝试连接");
     var drive=new DriveInfo(path.Substring(0,3));
     if(drive.DriveType!=DriveType.Fixed||!drive.IsReady)
      return result.Report(Condition.Unknown,"移动、网络或未就绪的磁盘");
     FileAttributes flags;
     try{flags=File.GetAttributes(path);}
     catch(FileNotFoundException){return result.Report(Condition.Missing,shortcut?"快捷方式指向的目标不存在":"未找到入口文件");}
     catch(DirectoryNotFoundException){return result.Report(Condition.Missing,shortcut?"快捷方式指向的路径不存在":"未找到所在路径");}
     if((flags&(FileAttributes.Offline|FileAttributes.ReparsePoint))!=0)
      return result.Report(Condition.Unknown,"离线文件或链接位置，未进一步访问");
     if((flags&FileAttributes.Directory)!=0)return result.Report(Condition.Found,shortcut?"快捷方式指向的文件夹存在":"文件夹存在");
     var ext=Path.GetExtension(path).ToLowerInvariant();
     if(ext==".url"||ext==".appref-ms")return result.Report(Condition.Unknown,"快捷方式存在，未启动游戏或访问网址");
     if(ext!=".lnk")return result.Report(Condition.Found,shortcut?"快捷方式及其目标存在":"文件存在");
     if(shortcut)return result.Report(Condition.Unknown,"多层快捷方式，未继续解析");
     dynamic script=null,link=null;
     try{
      script=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
      link=script.CreateShortcut(path);
      path=(string)link.TargetPath;
      if(String.IsNullOrWhiteSpace(path))return result.Report(Condition.Unknown,"快捷方式未提供可检查的目标");
      shortcut=true;
     }finally{ReleaseHealthObject((object)link);ReleaseHealthObject((object)script);}
    }
   }catch(UnauthorizedAccessException){return result.Report(Condition.Unknown,"没有访问权限");}
   catch(Exception){return result.Report(Condition.Unknown,"无法读取目标信息，已保留入口");}
  }
  static Finding[] ScanItems(XElement[] items,CancellationToken token){
   var reports=new List<Finding>();
   foreach(var item in items){
    token.ThrowIfCancellationRequested();
    reports.Add(Inspect(item));
   }
   foreach(var group in reports.GroupBy(f=>f.key,StringComparer.Ordinal)){
    int count=group.Count();
    foreach(var report in group)report.copies=count;
   }
   return reports.ToArray();
  }
  static Task<Finding[]> ScanInBackground(XElement[] items,CancellationToken token){
   var completion=new TaskCompletionSource<Finding[]>();
   var thread=new Thread(()=>{
    try{completion.TrySetResult(ScanItems(items,token));}
    catch(OperationCanceledException){completion.TrySetCanceled();}
    catch(Exception ex){completion.TrySetException(ex);}
   });
   thread.IsBackground=true;thread.SetApartmentState(ApartmentState.STA);thread.Start();
   return completion.Task;
  }
  static string Summary(Finding[] results){
   return String.Format("共 {0} 项    ·    已找到 {1}    ·    疑似失效 {2}    ·    待确认 {3}    ·    重复目标 {4} 组",
    results.Length,results.Count(r=>r.state==Condition.Found),results.Count(r=>r.state==Condition.Missing),
    results.Count(r=>r.state==Condition.Unknown),results.Where(r=>r.copies>1).Select(r=>r.key).Distinct().Count());
  }
  void CheckHealth(){
   var prior=app.root;
   string folder=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(folder);
   string missing=Path.Combine(folder,"missing.exe"),linkFile=Path.Combine(folder,"demo.lnk");
   string filePath=Path.Combine(folder,"found.txt"),game=Path.Combine(folder,"game.url");
   Func<string,XElement> entry=p=>new XElement("item",new XAttribute("name","Demo"),new XAttribute("target",p));
   try{
    File.WriteAllText(filePath,"test");File.WriteAllText(game,"[InternetShortcut]\r\nURL=steam://run/0");
    dynamic script=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true)),link=null;
    try{link=script.CreateShortcut(linkFile);link.TargetPath=missing;link.Save();}
    finally{ReleaseHealthObject((object)link);ReleaseHealthObject((object)script);}
    var broken=entry(linkFile);broken.SetAttributeValue("art","sample");
    current=new XElement("group",new XAttribute("name","test"),broken);
    app.root=new XElement("layout",entry(filePath),entry(missing),entry(game),entry(@"\\offline\demo"),entry("steam://run/0"),entry(folder),current);
    var before=Draft();
    var first=ScanItems(app.root.Descendants("item").ToArray(),CancellationToken.None);
    if(first.Count(r=>r.state==Condition.Missing)!=2||first.Count(r=>r.state==Condition.Unknown)!=3||
       first.Count(r=>r.state==Condition.Found)!=2||!XNode.DeepEquals(before,app.root))throw new Exception("health classification");
    var state=CaptureEntries();
    if(ApplyEntry(broken,NameOf(broken),filePath,false)!=null||(string)broken.Attribute("art")!="sample")throw new Exception("relocate");
    Remember(state);
    if(ScanItems(app.root.Descendants("item").ToArray(),CancellationToken.None).Count(r=>r.copies==2)!=2)throw new Exception("duplicates");
    RemoveEntries(new[]{broken});RestoreEntries(true);RestoreEntries(true);
    if(!XNode.DeepEquals(app.root,before))throw new Exception("health undo");
    RestoreEntries(false);RestoreEntries(false);
    if(current.HasElements||!File.Exists(filePath)||!File.Exists(linkFile))throw new Exception("health redo");
   }finally{
    app.root=prior;current=prior;undo.Clear();redo.Clear();RefreshEntries(true);
    File.Delete(linkFile);File.Delete(filePath);File.Delete(game);Directory.Delete(folder);
   }
  }
  void Health(bool check=false){
   var frame=new DockPanel{Background=Ink("#191C22"),LastChildFill=true};
   var dlg=new Window{Owner=this,Title="Foldspace  /  入口健康检查",Background=frame.Background,FontFamily=FontFamily,
    Width=720,MinWidth=590,MinHeight=410,Height=Math.Min(606,SystemParameters.WorkArea.Height-20),
    WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,Content=frame};
   dlg.SourceInitialized+=(s,e)=>MatchCaption(dlg);
   var body=new DockPanel{Margin=new Thickness(24,20,18,14)};frame.Children.Add(body);
   var heading=Label("入口健康检查",22,"#F7F3EA");Side(body,heading,Dock.Top);
   var summary=Label("",13,"#E4C58F");summary.Margin=new Thickness(0,10,0,15);Side(body,summary,Dock.Top);
   var tabs=new WrapPanel();Side(body,tabs,Dock.Top);
   var foot=new DockPanel{Margin=new Thickness(0,12,0,0)};Side(body,foot,Dock.Bottom);
   var done=Btn("返回管理",dlg.Close,true);done.IsCancel=true;Side(foot,done,Dock.Right);
   foot.Children.Add(Label("只检查目标，不启动应用。修改会先放入草稿，返回后可撤销或保存。",12,"#B9BFCA"));
   var pane=Pane();var output=new StackPanel();pane.Content=output;body.Children.Add(pane);
   var cancel=new CancellationTokenSource();
   dlg.Closed+=(s,e)=>cancel.Cancel();
   int filter=0;
   Finding[] reports=new Finding[0];
   Action render=null;
   Func<Task> scan=null;
   render=()=>{
    summary.Text=Summary(reports);
    tabs.Children.Clear();output.Children.Clear();pane.ScrollToTop();
    var labels=new[]{"需查看","疑似失效","待确认","重复目标","全部"};
    for(int i=0;i<labels.Length;i++){
     int index=i;tabs.Children.Add(Btn(labels[i],()=>{filter=index;render();},filter==i));
    }
    tabs.Children.Add(Btn("重新检查",async ()=>await scan()));
    var visible=reports.Where(r=>filter==4||(filter==0&&(r.state!=Condition.Found||r.copies>1))||
     (filter==1&&r.state==Condition.Missing)||(filter==2&&r.state==Condition.Unknown)||(filter==3&&r.copies>1));
    if(filter==3)visible=visible.OrderBy(r=>r.key);
    if(!visible.Any())output.Children.Add(Label(reports.Length==0?"还没有入口。":"此分类下没有需要显示的入口。"));
    foreach(var report in visible){
     var item=report.item;
     var row=new DockPanel();
     var card=new Border{Background=Ink("#22262E"),CornerRadius=new CornerRadius(9),Child=row,
      Margin=new Thickness(0,4,7,3),Padding=new Thickness(12,10,3,10)};
     output.Children.Add(card);
     var remove=Btn("移除",async ()=>{
      if(MessageBox.Show(dlg,"从「"+Folder(item.Parent)+"」移除「"+NameOf(item)+"」？只移除这一条入口，保留原文件。","确认移除",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
      RemoveEntries(new[]{item});await scan();
     });
     Side(row,remove,Dock.Right);
     Side(row,Btn("重新定位",async ()=>{
      if(AddPicker(item,dlg))await scan();
     }),Dock.Right);
     var detail=new StackPanel{Margin=new Thickness(0,0,10,0)};row.Children.Add(detail);
     detail.Children.Add(Label(Folder(item.Parent)+"   /   "+NameOf(item),14,"#F7F3EA"));
     string prefix=report.state==Condition.Found?"已找到":report.state==Condition.Missing?"疑似失效":"待确认";
     detail.Children.Add(Label(prefix+" · "+report.reason,12,report.state==Condition.Found?"#AED3BE":"#E4C58F"));
     if(report.copies>1){
      string others=String.Join("、",reports.Where(r=>r!=report&&r.key==report.key).Select(r=>Folder(r.item.Parent)+" / "+NameOf(r.item)));
      detail.Children.Add(Label("相同目标还有  "+others,12,"#E4C58F"));
     }
     var path=Label(Target(item),11,"#AAB1C0");path.TextWrapping=TextWrapping.NoWrap;path.TextTrimming=TextTrimming.CharacterEllipsis;
     path.ToolTip=Target(item);detail.Children.Add(path);
    }
   };
   scan=async ()=>{
    summary.Text="正在检查全部分组…";output.Children.Clear();tabs.Children.Clear();
    try{
     reports=await ScanInBackground(app.root.Descendants("item").ToArray(),cancel.Token);
     if(!cancel.IsCancellationRequested)render();
    }catch(OperationCanceledException){}
    catch(Exception ex){
     if(check)throw;
     summary.Text="检查未完成："+ex.Message;
    }
   };
   dlg.Loaded+=async (s,e)=>{
    var before=Draft();
    await scan();
    if(!check)return;
    if(!XNode.DeepEquals(before,app.root)||reports.Length!=before.Descendants("item").Count())throw new Exception("scan mutation");
    File.WriteAllText("health.log",Summary(reports));
    dlg.UpdateLayout();
    var bmp=new RenderTargetBitmap((int)frame.ActualWidth,(int)frame.ActualHeight,96,96,PixelFormats.Pbgra32);
    bmp.Render(frame);
    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
    using(var stream=File.Create("health.local.png"))png.Save(stream);
    dlg.Close();
   };
   dlg.ShowDialog();
  }
 }
}
