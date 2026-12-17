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
        if((f.Attributes&(FileAttributes.Directory|FileAttributes.System|FileAttributes.Hidden|FileAttributes.ReparsePoint|FileAttributes.ReadOnly|FileAttributes.Offline))!=0)
            throw new IOException("文件属性不允许移动："+f.Name);
        using(var input=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var sha=SHA256.Create())
            return f.LastWriteTimeUtc.Ticks+"-"+f.Length+"-"+BitConverter.ToString(sha.ComputeHash(input));
    }
    static bool Same(string a,string b) {return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    public string Latest() {
        Plain(store);
        if(!Directory.Exists(store))return null;
        return Directory.GetDirectories(store).Where(d=>File.Exists(Path.Combine(d,"snapshot.xml"))&&!File.Exists(Path.Combine(d,"restored")))
            .OrderByDescending(d=>d).FirstOrDefault();
    }
    public XElement Load(string batch) {
        Plain(batch);
        var snap=XElement.Load(Path.Combine(batch,"snapshot.xml"));
        if(!Same(desktop,(string)snap.Attribute("desktop")))throw new IOException("桌面路径已发生变化。");
        return snap;
    }
    public string Prepare(DesktopPreview.Entry[] entries,XElement icons) {
        Plain(desktop);Plain(store);
        if(!(bool)icons.Attribute("manual"))throw new IOException("桌面自动排列已启用，无法保证坐标复原。");
        var snap=new XElement("snapshot",new XAttribute("desktop",desktop),new XAttribute("time",DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));
        var fresh=DesktopPreview.Scan(desktop,desktop);
        foreach(var e in entries) {
            if(!DesktopPreview.Eligible(e)||!fresh.Any(x=>x.Name==e.Name&&x.Category==e.Category))throw new IOException("分类变化，请重新扫描。");
            string path=Child(desktop,e.Name);
            var icon=icons.Elements().SingleOrDefault(x=>Same(path,(string)x.Attribute("path")));
            if(icon==null)throw new IOException("无法读取图标坐标："+e.Name);
            snap.Add(new XElement("file",new XAttribute("name",e.Name),new XAttribute("group",e.Category),
                new XAttribute("signature",Fingerprint(path)),new XElement(icon)));
        }
        if(!snap.HasElements)throw new IOException("没有可整理的项目。");
        string batch=Path.Combine(store,DateTime.UtcNow.ToString("yyyyMMddHHmmssfffffff")+"-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(batch);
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
            if(here==undo)continue;
            var icon=new XElement(f.Element("icon"));
            icon.SetAttributeValue("path",original);
            positions.Add(icon);
            moves.Add(()=>{
                if(!undo)Directory.CreateDirectory(dir);
                Plain(dir);
                if(Fingerprint(src)!=signature)throw new IOException("文件发生变化："+name);
                File.Move(src,dst);
            });
        }
        foreach(var move in moves)move();
        return positions;
    }
    public XElement Positions(string batch) {
        return new XElement("icons",Load(batch).Elements("file").Select(f=>new XElement("icon",
            new XAttribute("path",Child(desktop,(string)f.Attribute("name"))),f.Element("icon").Attribute("x"),f.Element("icon").Attribute("y"))));
    }
    public static bool Matches(XElement expected,XElement actual) {
        return expected.Elements().All(e=>actual.Elements().Any(a=>Same((string)a.Attribute("path"),(string)e.Attribute("path"))
            &&(int)a.Attribute("x")== (int)e.Attribute("x")&&(int)a.Attribute("y")== (int)e.Attribute("y")));
    }
    public void Complete(string batch,XElement actual) {
        if(!Matches(Positions(batch),actual))throw new IOException("坐标未完全恢复。请检查自动排列和显示设置后重试。");
        using(File.Open(Path.Combine(batch,"restored"),FileMode.CreateNew)){}
    }
}
