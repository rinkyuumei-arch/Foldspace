using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Security.Cryptography;
using System.Collections.Generic;

public sealed class Snapshots {
    readonly string desktop,store;
    public Snapshots(string desktop,string store) {
        this.desktop=desktop;this.store=store;
        if(String.IsNullOrEmpty(desktop)||String.IsNullOrEmpty(store) ||
            !String.Equals(Path.GetPathRoot(desktop),Path.GetPathRoot(store),StringComparison.OrdinalIgnoreCase))
            throw new IOException("仅支持桌面和本地归档位于同一磁盘。");
    }
    public static Snapshots Current() {
        return new Snapshots(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Foldspace","Snapshots"));
    }
    static void Plain(string path) {
        for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent)
            if(dir.Exists && (dir.Attributes&FileAttributes.ReparsePoint)!=0) throw new IOException("不处理重定向目录。");
    }
    static string Child(string parent,string name) {
        if(String.IsNullOrWhiteSpace(name)||name=="."||name==".."||name.TrimEnd(' ','.')!=name||
            name.IndexOfAny(Path.GetInvalidFileNameChars())>=0) throw new IOException("无效名称");
        return Path.Combine(parent,name);
    }
    static string Fingerprint(string path) {
        var f=new FileInfo(path);
        if((f.Attributes&(FileAttributes.Directory|FileAttributes.System|FileAttributes.Hidden|FileAttributes.ReparsePoint|FileAttributes.ReadOnly|FileAttributes.Offline|FileAttributes.Temporary))!=0)
            throw new IOException("文件属性不允许移动："+f.Name);
        using(var input=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var sha=SHA256.Create())
            return f.LastWriteTimeUtc.Ticks+"-"+f.Length+"-"+BitConverter.ToString(sha.ComputeHash(input));
    }
    static bool Same(string a,string b) {return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    static bool Pending(string batch){
        return File.Exists(Path.Combine(batch,"restoring"))||
            (File.Exists(Path.Combine(batch,"moving"))&&!File.Exists(Path.Combine(batch,"archived")));
    }
    static void Mark(string batch,string state){
        using(var flag=File.Open(Path.Combine(batch,state),FileMode.CreateNew,FileAccess.Write))flag.Flush(true);
    }
    public string Latest() {
        Plain(store);
        if(!Directory.Exists(store))return null;
        // A new plan can be abandoned before the first move. Legacy batches have no plan marker.
        return Directory.GetDirectories(store).Where(d=>File.Exists(Path.Combine(d,"snapshot.xml"))&&!File.Exists(Path.Combine(d,"restored"))
            &&(!File.Exists(Path.Combine(d,"planned"))||File.Exists(Path.Combine(d,"moving"))||File.Exists(Path.Combine(d,"restoring"))))
            .OrderByDescending(Pending).ThenByDescending(d=>d).FirstOrDefault();
    }
    static XElement ReadRecord(string log){
        if((File.GetAttributes(log)&FileAttributes.ReparsePoint)!=0)throw new IOException("无法读取重定向的快照。");
        using(var input=File.OpenRead(log))
        using(var reader=System.Xml.XmlReader.Create(input,new System.Xml.XmlReaderSettings{
            XmlResolver=null,DtdProcessing=System.Xml.DtdProcessing.Prohibit,MaxCharactersInDocument=16777216}))
            return XElement.Load(reader);
    }
    public XElement Load(string batch) {
        if(!Same(Path.GetDirectoryName(Path.GetFullPath(batch)),Path.GetFullPath(store).TrimEnd(Path.DirectorySeparatorChar)))
            throw new IOException("快照不在当前归档目录。");
        Plain(batch);
        var snap=ReadRecord(Path.Combine(batch,"snapshot.xml"));
        if(!Same(desktop,(string)snap.Attribute("desktop")))throw new IOException("桌面路径已发生变化。");
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if(snap.Name!="snapshot"||!snap.HasElements)throw new InvalidDataException("快照为空或格式错误。");
        foreach(var f in snap.Elements()){
            string name=(string)f.Attribute("name"),group=(string)f.Attribute("group");
            var icon=f.Element("icon");
            int coord;
            if(f.Name!="file"||!names.Add(name)||!DesktopPreview.Eligible(new DesktopPreview.Entry{Source="个人",Category=group})||
                icon==null||f.Elements().Count()!=1||!Same((string)icon.Attribute("path"),Child(desktop,name))||
                !Int32.TryParse((string)icon.Attribute("x"),out coord)||!Int32.TryParse((string)icon.Attribute("y"),out coord)||
                String.IsNullOrWhiteSpace((string)f.Attribute("signature")))
                throw new InvalidDataException("快照条目不完整或重复。");
        }
        return snap;
    }
    public string Prepare(DesktopPreview.Entry[] entries,XElement icons) {
        Plain(desktop);Plain(store);
        string previous=Latest();
        if(previous!=null&&Pending(previous))throw new IOException("有中断的整理或复原，请先完成「复原上次整理」。");
        if(!(bool)icons.Attribute("manual"))throw new IOException("桌面自动排列已启用，无法保证坐标复原。");
        var snap=new XElement("snapshot",new XAttribute("journal","2"),new XAttribute("desktop",desktop),new XAttribute("time",DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));
        var fresh=DesktopPreview.Scan(desktop,desktop);
        foreach(var e in entries) {
            if(!DesktopPreview.Eligible(e)||String.IsNullOrEmpty(e.Stamp)||!fresh.Any(x=>x.Name==e.Name&&x.Category==e.Category&&x.Stamp==e.Stamp))
                throw new IOException("文件或分类已变化，请重新扫描。");
            string path=Child(desktop,e.Name);
            var icon=icons.Elements().SingleOrDefault(x=>Same(path,(string)x.Attribute("path")));
            if(icon==null)throw new IOException("无法读取图标坐标："+e.Name);
            snap.Add(new XElement("file",new XAttribute("name",e.Name),new XAttribute("group",e.Category),
                new XAttribute("signature",Fingerprint(path)),new XElement(icon)));
            if(ArrivalQueue.Stamp(path)!=e.Stamp)throw new IOException("建立快照时文件已变化。");
        }
        if(!snap.HasElements)throw new IOException("没有可整理的项目。");
        string batch=Path.Combine(store,DateTime.UtcNow.ToString("yyyyMMddHHmmssfffffff")+"-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(batch);
        Mark(batch,"planned");
        string log=Path.Combine(batch,"snapshot.xml");
        using(var output=new FileStream(log+".tmp",FileMode.CreateNew,FileAccess.Write)){
            snap.Save(output);output.Flush(true);
        }
        File.Move(log+".tmp",log);
        return batch;
    }
    // The immutable plan precedes every move. File location determines progress after interruption.
    public XElement Transfer(string batch,bool undo) {
        Plain(desktop);
        var snap=Load(batch);
        if(File.Exists(Path.Combine(batch,"restored"))||(!undo&&new[]{"moving","archived","restoring"}.Any(n=>File.Exists(Path.Combine(batch,n)))))
            throw new IOException("该批次不能重复执行。");
        var positions=new XElement("icons");
        var moves=new List<Action>();
        foreach(var f in snap.Elements("file")) {
            string name=(string)f.Attribute("name"),dir=Child(batch,(string)f.Attribute("group"));
            Plain(dir);
            string original=Child(desktop,name),saved=Child(dir,name);
            bool here=File.Exists(original),there=File.Exists(saved);
            if(here==there||Directory.Exists(original)||Directory.Exists(saved))
                throw new IOException("重名或文件缺失，未覆盖任何文件："+name);
            string src=here?original:saved,dst=here?saved:original;
            string signature=(string)f.Attribute("signature");
            if(Fingerprint(src)!=signature)throw new IOException("内容或修改时间已变化："+name);
            if(here==undo){
                if(!undo)throw new IOException("归档位置已有文件："+name);
                continue;
            }
            var icon=new XElement(f.Element("icon"));
            icon.SetAttributeValue("path",original);
            positions.Add(icon);
            moves.Add(()=>{
                Plain(desktop);Plain(batch);Plain(dir);
                if(!undo)Directory.CreateDirectory(dir);
                Plain(dir);
                if(Fingerprint(src)!=signature)throw new IOException("文件发生变化："+name);
                File.Move(src,dst);
            });
        }
        if(!undo)Mark(batch,"moving");
        else if(File.Exists(Path.Combine(batch,"restoring"))){
            if(!Matches(positions,Positions(batch)))throw new InvalidDataException("待复原的文件与坐标记录不一致。");
        }else{
            // Persist the subset that actually needs moving before attempting the first undo.
            if(File.Exists(Path.Combine(batch,"archived")))positions=Positions(batch);
            positions.SetAttributeValue("count",positions.Elements().Count());
            string pending=Path.Combine(batch,"restoring."+Guid.NewGuid().ToString("N")+".tmp");
            using(var output=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                positions.Save(output);output.Flush(true);
            }
            File.Move(pending,Path.Combine(batch,"restoring"));
        }
        foreach(var move in moves)move();
        if(!undo)Mark(batch,"archived");
        return positions;
    }
    public XElement Positions(string batch) {
        var snapshot=Load(batch);
        var icons=new XElement("icons",snapshot.Elements("file").Select(f=>new XElement("icon",
            new XAttribute("path",Child(desktop,(string)f.Attribute("name"))),f.Element("icon").Attribute("x"),f.Element("icon").Attribute("y"))));
        string pending=Path.Combine(batch,"restoring");
        if(!File.Exists(pending))return icons;
        var subset=ReadRecord(pending);
        var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int count;
        if(subset.Name!="icons"||subset.Elements().Any(i=>i.Name!="icon"||!paths.Add((string)i.Attribute("path")))||
            (((string)snapshot.Attribute("journal")=="2"||subset.Attribute("count")!=null)&&
             (!Int32.TryParse((string)subset.Attribute("count"),out count)||count!=paths.Count))||
            (File.Exists(Path.Combine(batch,"archived"))&&paths.Count!=icons.Elements().Count())||
            !Matches(subset,icons))throw new InvalidDataException("复原记录与快照不一致。");
        return subset;
    }
    public static bool Matches(XElement expected,XElement actual) {
        return expected.Elements().All(e=>actual.Elements().Any(a=>Same((string)a.Attribute("path"),(string)e.Attribute("path"))
            &&(int)a.Attribute("x")== (int)e.Attribute("x")&&(int)a.Attribute("y")== (int)e.Attribute("y")));
    }
    public void Complete(string batch,XElement actual) {
        Plain(desktop);
        var snap=Load(batch);
        if(!File.Exists(Path.Combine(batch,"restoring")))throw new IOException("未开始复原。");
        foreach(var f in snap.Elements("file")){
            string name=(string)f.Attribute("name"),dir=Child(batch,(string)f.Attribute("group"));
            Plain(dir);
            if(File.Exists(Child(dir,name))||Fingerprint(Child(desktop,name))!=(string)f.Attribute("signature"))
                throw new IOException("文件复核失败，保留复原记录："+name);
        }
        if(!Matches(Positions(batch),actual))throw new IOException("坐标未完全恢复。请检查自动排列和显示设置后重试。");
        Mark(batch,"restored");
    }
}
