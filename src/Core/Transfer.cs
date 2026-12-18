using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Linq;

partial class Foldspace {
 // The payload is data only. Never extract paths or copy launcher targets from a backup.
 sealed class Transfer {
  const int Limit=32*1024*1024;
  const string Signature="Foldspace/1 ";
  public XElement Layout;
  public WatchRules Rules;
  public int Remapped;
  public readonly Dictionary<string,BitmapSource> Icons=new Dictionary<string,BitmapSource>();
  static readonly string[] Places={"DesktopDirectory","MyDocuments","MyPictures","MyMusic","MyVideos","LocalApplicationData","ApplicationData","UserProfile"};
  internal static Dictionary<string,string> Roots(){
   var roots=new Dictionary<string,string>();
   foreach(string key in Places){
    var kind=(Environment.SpecialFolder)Enum.Parse(typeof(Environment.SpecialFolder),key);
    string dir=Environment.GetFolderPath(kind);
    if(!String.IsNullOrEmpty(dir))roots.Add(key,dir.TrimEnd('\\')+"\\");
   }
   return roots;
  }
  static string Hash(byte[] data,int start){
   using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(data,start,data.Length-start)).Replace("-","");
  }
  static IEnumerable<XAttribute> Artwork(XElement layout){return layout.Descendants().Attributes("art");}
  public static void Write(string path,XElement original,WatchRules rules,string location,Dictionary<string,string> roots){
   var layout=new XElement(original);
   FirstRun.Validate(layout);
   var package=new XElement("backup",layout,rules.ToXml());
   foreach(var item in layout.Descendants("item")){
    string value=Target(item);
    foreach(var pair in roots.OrderByDescending(p=>p.Value.Length)){
     bool direct=String.Equals(value,pair.Value.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);
     if(!direct&&!value.StartsWith(pair.Value,StringComparison.OrdinalIgnoreCase))continue;
     string tail=direct?"":value.Substring(pair.Value.Length);
     if(tail.Split('\\','/').Any(p=>p==".."||p=="."))break;
     item.SetAttributeValue("base",pair.Key);
     item.SetAttributeValue("target",tail.Length==0?".":tail);
     break;
    }
   }
   int bytes=0;
   foreach(var id in Artwork(layout).Select(a=>a.Value).Distinct()){
    Guid guid;
    if(!Guid.TryParseExact(id,"N",out guid))throw new InvalidDataException("自定义图标编号无效。");
    string icon=Path.Combine(IconDir(location),id+".png");
    if(!File.Exists(icon))throw new IOException("有自定义图标缺失，请先在入口管理中恢复默认图标。");
    var info=new FileInfo(icon);
    if(info.Length>262144||(info.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("无法备份此图标。");
    var raw=File.ReadAllBytes(icon);bytes+=raw.Length;
    if(bytes>Limit*3/4)throw new IOException("图标总大小超出备份限制。");
    package.Add(new XElement("icon",new XAttribute("id",id),Convert.ToBase64String(raw)));
   }
   byte[] content;
   using(var buffer=new MemoryStream()){
    package.Save(buffer,SaveOptions.DisableFormatting);content=buffer.ToArray();
   }
   var header=Encoding.ASCII.GetBytes(Signature+Hash(content,0)+"\n");
   if(header.Length+content.Length>Limit)throw new IOException("配置超过 32 MB。");
   var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
    using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
     output.Write(header,0,header.Length);output.Write(content,0,content.Length);output.Flush(true);
    }
    Read(temp,roots);
    File.Move(temp,path);
   }finally{if(File.Exists(temp))File.Delete(temp);}
  }
  public static Transfer Read(string path,Dictionary<string,string> roots){
   byte[] data;
   using(var input=new BinaryReader(File.OpenRead(path))){
    if(input.BaseStream.Length>Limit)throw new InvalidDataException("配置超过 32 MB。");
    data=input.ReadBytes((int)input.BaseStream.Length);
   }
   int offset=Signature.Length+65;
   if(data.Length<=offset||Encoding.ASCII.GetString(data,0,offset)!=Signature+Hash(data,offset)+"\n")
    throw new InvalidDataException("文件损坏或版本不兼容。请选择 Foldspace 导出的配置。");
   XElement package;
   var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=Limit,IgnoreWhitespace=true};
   using(var stream=new MemoryStream(data,offset,data.Length-offset)){
    using(var reader=XmlReader.Create(stream,settings))
     while(reader.Read())if(reader.Depth>5)throw new InvalidDataException("备份层级无效。");
    stream.Position=0;
    using(var reader=XmlReader.Create(stream,settings))package=XElement.Load(reader);
   }
   if(package.Name!="backup"||package.Elements("layout").Count()!=1||package.Elements("rules").Count()!=1||
      package.Elements().Any(n=>n.Name!="layout"&&n.Name!="rules"&&n.Name!="icon"))
    throw new InvalidDataException("备份内容不完整。");
   var result=new Transfer{Layout=new XElement(package.Element("layout"))};
   var layout=result.Layout;
   FirstRun.Validate(layout);
   if(layout.Descendants("item").Count()>4096||layout.Elements("group").Count()>256)throw new InvalidDataException("入口数量超出导入限制。");
   var rules=package.Element("rules");
   result.Rules=new WatchRules((int)rules.Attribute("mode"),(string)rules.Element("types"),(string)rules.Element("ignore"));
   result.Rules.Mode=0;
   foreach(var item in layout.Descendants("item")){
    var key=(string)item.Attribute("base");
    if(key==null)continue;
    string root,tail=Target(item);
    if(!roots.TryGetValue(key,out root)||Path.IsPathRooted(tail)||tail.Contains(":")||tail.Split('\\','/').Contains(".."))
     throw new InvalidDataException("无法迁移此用户目录。");
    var target=Path.GetFullPath(Path.Combine(root,tail));
    if(tail==".")target=root.Length>3?root.TrimEnd('\\'):root;
    else if(!target.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("迁移路径无效。");
    item.SetAttributeValue("target",target);item.SetAttributeValue("base",null);result.Remapped++;
   }
   var images=package.Elements("icon").ToDictionary(x=>(string)x.Attribute("id"));
   var groups=Artwork(layout).GroupBy(a=>a.Value).ToArray();
   if(groups.Length!=images.Count||images.Count>512)throw new InvalidDataException("备份图标清单不匹配。");
   foreach(var group in groups){
    XElement icon;
    if(!images.TryGetValue(group.Key,out icon)||icon.Value.Length>350000)throw new InvalidDataException("图标数据无效。");
    string fresh=Guid.NewGuid().ToString("N");
    using(var stream=new MemoryStream(Convert.FromBase64String(icon.Value))){
     var decoder=new PngBitmapDecoder(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
     var frame=decoder.Frames[0];
     if(frame.PixelWidth>128||frame.PixelHeight>128)throw new InvalidDataException("图标尺寸过大。");
     var converted=new FormatConvertedBitmap(frame,System.Windows.Media.PixelFormats.Pbgra32,null,0);
     int stride=frame.PixelWidth*4;var pixels=new byte[stride*frame.PixelHeight];converted.CopyPixels(pixels,stride,0);
     var bitmap=BitmapSource.Create(frame.PixelWidth,frame.PixelHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32,null,pixels,stride);
     bitmap.Freeze();result.Icons.Add(fresh,bitmap);
    }
    foreach(var att in group)att.Value=fresh;
   }
   FirstRun.Validate(layout);return result;
  }
 }

 sealed partial class Center {
  Transfer incoming;
  string backupStatus="";
  string BackupFolder {get{return Path.Combine(testing?Path.GetDirectoryName(file):Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Foldspace"),"Backups");}}
  static string BackupName(){return "Foldspace-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".foldspace";}
  WatchRules CurrentRules(){return testing?new WatchRules(0,"pdf png jpg",""):WatchRules.Load();}
  string BackupNow(){
   Directory.CreateDirectory(BackupFolder);
   string path=Path.Combine(BackupFolder,BackupName());
   Transfer.Write(path,FirstRun.Read(file),CurrentRules(),file,Transfer.Roots());
   return path;
  }
  void CheckTransfer(){
   var before=Draft();
   var active=new XElement(live.root);
   var unchangedLayout=File.ReadAllBytes(file);
   string folder=Path.Combine(Path.GetDirectoryName(file),Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(folder);
   var origin=Path.Combine(folder,"old.xml");
   var destination=Path.Combine(folder,"new.xml");
   var archive=Path.Combine(folder,"test.foldspace");
   var rulesPath=Path.Combine(folder,"rules.xml");
   var oldRoots=new Dictionary<string,string>{{"UserProfile",@"C:\Users\Demo\"},{"DesktopDirectory",@"C:\Users\Demo\Desktop\"}};
   var newRoots=new Dictionary<string,string>{{"UserProfile",@"D:\Person\"},{"DesktopDirectory",@"D:\桌面\"}};
   var sample=XElement.Parse(@"<layout layout='orbit' theme='glaze' side='left'><item name='A' target='shell:AppsFolder\Demo'/><group name='小说' symbol='星轨'><item name='草稿' target='C:\Users\Demo\Desktop\草稿.txt'/><item name='其它' target='C:\Users\Demo2\a.txt'/></group></layout>");
   string key=app.ImportArt("center.local.png");
   sample.Element("group").SetAttributeValue("art",key);
   app.SaveArt(sample,origin);
   var rules=new WatchRules(2,"pdf jpg","保留.pdf");
   Transfer.Write(archive,sample,rules,origin,oldRoots);
   var data=Transfer.Read(archive,newRoots);
   try{Transfer.Write(archive,before,rules,origin,newRoots);throw new Exception("overwrite accepted");}catch(IOException){}
   var localBackup=BackupNow();
   if(Transfer.Read(localBackup,Transfer.Roots()).Layout.Descendants("item").Count()!=FirstRun.Read(file).Descendants("item").Count())throw new Exception("local copy");
   var targets=data.Layout.Descendants("item").Select(Target).ToArray();
   if(data.Remapped!=1||targets[0]!=@"shell:AppsFolder\Demo"||targets[1]!=@"D:\桌面\草稿.txt"||targets[2]!=@"C:\Users\Demo2\a.txt"||
     data.Rules.Mode!=0||!data.Rules.Ignore.Contains("保留.pdf")||data.Icons.Count!=1)throw new Exception("portable round trip");
   LoadDraft(data);
   if(!app.Orbit||app.StyleKey!="glaze"||!XNode.DeepEquals(live.root,active)||!unchangedLayout.SequenceEqual(File.ReadAllBytes(file)))throw new Exception("import preview");
   app.SaveArt(Draft(),destination);
   if(!File.Exists(Path.Combine(IconDir(destination),data.Icons.Keys.Single()+".png")))throw new Exception("import artwork");
   rules.ToXml().Save(rulesPath);
   var unchanged=File.ReadAllBytes(rulesPath);
   try{data.Rules.ImportAt(rulesPath,()=>{throw new IOException("simulated");});throw new Exception("rollback expected");}
   catch(IOException){}
   if(!unchanged.SequenceEqual(File.ReadAllBytes(rulesPath)))throw new Exception("rollback");
   before.Save(destination);
   data.Rules.ImportAt(rulesPath,()=>FirstRun.Save(destination,Draft()));
   if(!XNode.DeepEquals(FirstRun.Read(destination),Draft())||!XNode.DeepEquals(FirstRun.Read(destination+".bak"),before)||
    (int)XElement.Load(rulesPath).Attribute("mode")!=0)throw new Exception("restore save");
   var raw=File.ReadAllBytes(archive);raw[raw.Length-1]^=1;File.WriteAllBytes(archive,raw);
   try{Transfer.Read(archive,newRoots);throw new Exception("damage not detected");}catch(InvalidDataException){}
   page=4;RenderPage();UpdateLayout();
   var bmp=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);
   bmp.Render((UIElement)Content);
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
   using(var stream=File.Create("transfer.local.png"))png.Save(stream);
   app.root=before;current=app.root;incoming=null;backupStatus="";
   File.Delete(localBackup);
   foreach(var name in new[]{archive,rulesPath,destination,destination+".bak",Path.Combine(IconDir(destination),key+".png"),Path.Combine(IconDir(destination),data.Icons.Keys.Single()+".png")})File.Delete(name);
   Directory.Delete(IconDir(destination));Directory.Delete(folder);
   File.WriteAllText("transfer.log","PASS preview, path mapping, icons, rules, rollback, layout backup, corruption");
  }
  void LoadDraft(Transfer incomingDraft){
   incoming=incomingDraft;
   app.root=new XElement(incoming.Layout);
   foreach(var image in incoming.Icons)app.artwork[image.Key]=image.Value;
   undo.Clear();redo.Clear();current=app.root;query.Clear();RefreshEntries(true);
   backupStatus="";
  }
  void ImportBackup(string path){
   var data=Transfer.Read(path,Transfer.Roots());
   string summary=SummaryOf(data.Layout)+"\n将按本机用户目录定位 "+data.Remapped+" 个入口，其余目标保留原路径。\n"+
    "将导入 "+data.Icons.Count+" 枚图标、"+data.Rules.Types.Count+" 种监测类型和 "+data.Rules.Ignore.Count+" 个排除项。自动整理将切回手动。\n\n"+
    "载入会替换当前布局草稿并清空撤销记录。保存前自动备份原配置。请只导入可信来源的文件。";
   if(MessageBox.Show(this,summary,"载入配置预览？",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)LoadDraft(data);
  }
  static string SummaryOf(XElement layout){
   return layout.Elements("group").Count()+" 个分组   /   "+layout.Descendants("item").Count()+" 个入口   /   "+
    ((string)layout.Attribute("layout")=="orbit"?"星轨":"竖式")+" · "+Titles[Math.Max(0,Array.IndexOf(Styles,(string)layout.Attribute("theme")))];
  }
  void TransferPage(){
   var summaries=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Margin=new Thickness(0,2,0,14)};
   body.Children.Add(summaries);
   Action<string,XElement> describe=(titleText,layout)=>{
    var details=new StackPanel();
    details.Children.Add(Label(titleText,12,"#E4C58F"));
    var line=Label(SummaryOf(layout),13,"#F7F3EA");line.Margin=new Thickness(0,6,0,0);details.Children.Add(line);
    summaries.Children.Add(new Border{Background=Ink("#22262E"),CornerRadius=new CornerRadius(10),Padding=new Thickness(14),Margin=new Thickness(0,0,7,0),Child=details});
   };
   describe("本机已保存",live.root);
   if(incoming!=null){
    describe("导入预览 · 待保存",app.root);
    Note("已按本机目录定位 "+incoming.Remapped+" 项。可前往入口管理核对。保存时会自动备份原配置，取消则放弃修改。");
   }
   var tools=new WrapPanel();body.Children.Add(tools);
   Action<Action> perform=action=>{
    try{action();RenderPage();}
    catch(Exception ex){Diagnostics.Record(Diagnostics.Event.备份或迁移失败);MessageBox.Show(this,ex.Message,"备份与迁移");}
   };
   tools.Children.Add(Btn("立即备份",()=>perform(()=>backupStatus="已备份到 "+BackupNow()),true));
   tools.Children.Add(Btn("导出配置…",()=>perform(()=>{
    var save=new Microsoft.Win32.SaveFileDialog{Filter="Foldspace 配置|*.foldspace",FileName=BackupName(),DefaultExt=".foldspace",OverwritePrompt=false};
    if(save.ShowDialog(this)!=true)return;
    if(File.Exists(save.FileName))throw new IOException("已有同名文件，请换一个文件名。");
    Transfer.Write(save.FileName,FirstRun.Read(file),CurrentRules(),file,Transfer.Roots());
    backupStatus="已导出到 "+save.FileName;
   })));
   tools.Children.Add(Btn("导入配置…",()=>perform(()=>{
    var open=new Microsoft.Win32.OpenFileDialog{Filter="Foldspace 配置|*.foldspace",CheckFileExists=true};
    if(open.ShowDialog(this)==true)ImportBackup(open.FileName);
   })));
   Note("备份与导出包含已保存的布局、入口、图标和整理规则。文件未加密，可能包含个人路径。");
   if(backupStatus!="")Note(backupStatus);
   Section("本机备份");
   string[] recent;
   try{recent=Directory.Exists(BackupFolder)?Directory.GetFiles(BackupFolder,"*.foldspace").OrderByDescending(Path.GetFileName).Take(3).ToArray():new string[0];}
   catch(IOException){recent=new string[0];}
   catch(UnauthorizedAccessException){recent=new string[0];}
   if(recent.Length==0)Note("尚无备份。点击「立即备份」保存一份本机副本。");
   foreach(var path in recent){
    var row=new DockPanel();body.Children.Add(row);
    Side(row,Btn("恢复…",()=>perform(()=>ImportBackup(path))),Dock.Right);
    var time=Label(File.GetLastWriteTime(path).ToString("yyyy.MM.dd   HH:mm:ss"));
    time.ToolTip=Path.GetFileName(path);row.Children.Add(time);
   }
   if(recent.Length>0)body.Children.Add(Btn("打开备份目录",()=>perform(()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(BackupFolder){UseShellExecute=true}))));
   Section("换电脑时");
   Note("导入后请用「入口健康检查」核对应用和路径。程序、原文件、桌面归档和开机启动项不会迁移。导入规则后默认手动整理。");
  }
 }
}
