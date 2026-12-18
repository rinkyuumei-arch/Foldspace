using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Xml.Linq;

public sealed class WatchRules {
    public static readonly string[] Allowed="pdf doc docx xlsx pptx odt png jpg jpeg webp mp4 mp3 wav mov".Split(' ');
    public readonly HashSet<string> Types=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public readonly HashSet<string> Ignore=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public int Mode;
    public WatchRules(int mode,string types,string ignore) {
        if(mode<0||mode>2)throw new IOException("模式无效");
        Mode=mode;
        foreach(string ext in types.ToLowerInvariant().Split(new[]{' ', ',', '，',';','\n','\r','\t'},StringSplitOptions.RemoveEmptyEntries)){
            string key=ext.TrimStart('.');
            if(!Allowed.Contains(key))throw new IOException("不支持的类型 "+ext);
            Types.Add(key);
        }
        if(mode!=0&&Types.Count==0)throw new IOException("请至少选择一种文件类型。");
        foreach(string name in ignore.Split('\n').Select(x=>x.Trim()).Where(x=>x.Length>0)){
            if(name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)throw new IOException("排除项请填写完整文件名，不使用路径或通配符。");
            Ignore.Add(name);
        }
    }
    static string Config {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Foldspace","rules.xml");}}
    public static WatchRules Load(){
        if(!File.Exists(Config))return new WatchRules(0,"pdf png jpg","");
        var x=XElement.Load(Config);
        return new WatchRules((int)x.Attribute("mode"),(string)x.Element("types"),(string)x.Element("ignore"));
    }
    internal XElement ToXml(){
        return new XElement("rules",new XAttribute("mode",Mode),new XElement("types",String.Join(" ",Types)),new XElement("ignore",String.Join("\n",Ignore)));
    }
    internal void Save(){
        SaveAt(Config);
    }
    void SaveAt(string path){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp=path+"."+Guid.NewGuid().ToString("N");
        try{
            ToXml().Save(tmp);
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal void ImportAt(string path,Action saveLayout){
        if(Mode!=0)throw new InvalidDataException("导入时必须使用手动模式。");
        string previous=File.Exists(path)?path+"."+Guid.NewGuid().ToString("N")+".previous":null;
        if(previous!=null)File.Copy(path,previous);
        bool keep=false;
        try{
            SaveAt(path);
            try{saveLayout();}
            catch{
                keep=true;
                if(previous!=null)File.Replace(previous,path,null);else File.Delete(path);
                throw;
            }
        }finally{
            if(!keep&&previous!=null&&File.Exists(previous)){
                try{File.Delete(previous);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
    internal void Import(Action saveLayout){ImportAt(Config,saveLayout);}
    public WatchRules Edit(Window owner) {
        var win=new Window{Owner=owner,Title="Foldspace  /  自动整理规则",Width=480,Height=490,WindowStartupLocation=WindowStartupLocation.CenterScreen};
        var p=new StackPanel{Margin=new Thickness(20)};
        win.Content=new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        Action<string> label=t=>p.Children.Add(new TextBlock{Text=t,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,7)});
        var mode=new ComboBox{ItemsSource=new[]{"手动 · 不监测","提醒 · 询问是否归档","自动 · 按规则直接归档"},SelectedIndex=Mode,Height=30};
        p.Children.Add(mode);
        label("监测类型（用空格分隔）\n"+String.Join("  ",Allowed));
        var types=new TextBox{Text=String.Join(" ",Types),Padding=new Thickness(6)};
        p.Children.Add(types);
        label("始终排除的完整文件名（每行一个，含扩展名）");
        var ignore=new TextBox{Text=String.Join(Environment.NewLine,Ignore),Height=88,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        p.Children.Add(ignore);
        label("只检查运行期间新出现的个人桌面文件，稳定 30 秒后按文档或媒体归档。已有文件、公共桌面和快捷方式不参与。设置重启后保留。");
        var save=new Button{Content="保存规则",Height=34};
        p.Children.Add(save);
        WatchRules result=this;
        save.Click+=(s,e)=>{
            try {
                var next=new WatchRules(mode.SelectedIndex,types.Text,ignore.Text);
                if(next.Mode==2&&MessageBox.Show(win,"符合规则的新文件将自动移出桌面，存入 %LOCALAPPDATA%\\Foldspace\\Snapshots。旧路径会失效。确定开启？","启用自动整理",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                next.Save();result=next;win.Close();
            } catch(Exception ex){MessageBox.Show(win,ex.Message);}
        };
        win.ShowDialog();return result;
    }
}

public sealed class ArrivalQueue {
    public static string Stamp(string path){
        var f=new FileInfo(path);
        if(!f.Exists||f.Length==0||(f.Attributes&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReadOnly|FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Temporary))!=0)return "";
        return f.Length+"/"+f.LastWriteTimeUtc.Ticks+"/"+f.CreationTimeUtc.Ticks;
    }
    readonly Dictionary<string,DateTime> pending=new Dictionary<string,DateTime>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string> stamps=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    public DateTime? Next {get{return pending.Count==0?(DateTime?)null:pending.Values.Min();}}
    public void Notice(string dir,WatchRules rules,string name,WatcherChangeTypes change,DateTime now){
        if(String.IsNullOrEmpty(name)||Path.GetFileName(name)!=name)return;
        if(change==WatcherChangeTypes.Deleted){pending.Remove(name);stamps.Remove(name);return;}
        if(change==WatcherChangeTypes.Changed&&!pending.ContainsKey(name))return;
        if(rules.Mode==0||!rules.Types.Contains(Path.GetExtension(name).TrimStart('.'))||rules.Ignore.Contains(name)||name.StartsWith("~$"))return;
        string path=Path.Combine(dir,name);
        if(Directory.Exists(path))return;
        stamps[name]=Stamp(path);
        pending[name]=now.AddSeconds(30);
    }
    public Dictionary<string,string> Due(string dir,DateTime now,string layout){
        var ready=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(string name in pending.Where(p=>p.Value<=now).Select(p=>p.Key).ToArray()){
            string path=Path.Combine(dir,name),stamp=Stamp(path);
            if(stamp!=""&&stamp!=stamps[name]){
                stamps[name]=stamp;pending[name]=now.AddSeconds(30);continue;
            }
            if(stamp!=""){
                try {using(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None)){} ready[name]=stamp;}
                catch(IOException){pending[name]=now.AddSeconds(30);continue;}
                catch(UnauthorizedAccessException){}
            }
            pending.Remove(name);stamps.Remove(name);
        }
        if(ready.Count>0)Protect(ready,dir,layout);
        return ready;
    }

    internal static HashSet<string> ProtectedPaths(XElement layout){
        var targets=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var item in layout.Descendants("item")){
            string target=(string)item.Attribute("target");
            // Only drive-rooted files can refer to the local desktop. Don't
            // try to resolve shell identifiers, URLs or network paths.
            if(target.Length<3||target[1]!=':'||(target[2]!='\\'&&target[2]!='/'))continue;
            targets.Add(Path.GetFullPath(target));
        }
        return targets;
    }
    public static void Protect(Dictionary<string,string> ready,string dir,string layout){
        var targets=ProtectedPaths(FirstRun.Read(layout));
        foreach(string name in ready.Keys.ToArray()){
            string path=Path.Combine(dir,name);
            if(targets.Contains(Path.GetFullPath(path))||Stamp(path)!=ready[name])ready.Remove(name);
        }
    }
}

public sealed class AutoSort {
    readonly Window owner;
    readonly string layout,desk=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    DesktopEvents events;
    void Stop(){if(events!=null){events.Dispose();events=null;}}
    WatchRules rules=new WatchRules(0,"pdf png jpg","");

    bool busy;
    string last="";
    public AutoSort(Window window,string file){
        owner=window;layout=file;

        owner.Closed+=(s,e)=>Stop();
        owner.Closing+=(s,e)=>{if(busy)e.Cancel=true;};
        try{rules=WatchRules.Load();Start();}
        catch(Exception ex){Pause(ex);}
    }
    void Pause(Exception ex){
        Diagnostics.Record(Diagnostics.Event.监测已暂停);
        Stop();
        bool active=rules.Mode!=0;
        rules.Mode=0;last="监测已暂停 · "+ex.Message;
        if(active)try{rules.Save();}catch{last+="（暂停设置未能保存，重启前请检查规则）";}
        MessageBox.Show(owner,last+"\n请检查归档与复原记录。重新保存规则可恢复监测。","Foldspace");
    }
    void Start(){
        if(rules.Mode==0)return;
        if(String.IsNullOrEmpty(desk)||desk.StartsWith(@"\\")||new DriveInfo(Path.GetPathRoot(desk)).DriveType!=DriveType.Fixed)
            throw new IOException("仅支持本地固定磁盘。");
        events=new DesktopEvents(desk,layout,rules,Check,Pause);
    }
    public string Description {get{return Label.TrimEnd('…')+"\n类型    "+String.Join("  ",rules.Types)+"\n排除    "+(rules.Ignore.Count==0?"无":String.Join("、",rules.Ignore));}}
    public void Open(bool edit,Window parent=null){
        if(busy){MessageBox.Show(parent??owner,"正在检查新文件，请稍后再试。");return;}
        Stop();
        try{
            if(edit)rules=rules.Edit(parent??owner);
            else DesktopPreview.Open(parent??owner);
            Start();
        }catch(Exception ex){Pause(ex);}
    }
    public string ModeName {get{return new[]{"手动","提醒","自动"}[rules.Mode];}}
    public string Label {get{return "自动整理规则 · "+ModeName+"…";}}
    public string Status {get{return last;}}
    internal void ImportPaused(WatchRules next,Action saveLayout){
        if(busy||next.Mode!=0)throw new IOException("正在整理或规则不符合手动模式，无法导入。");
        try{next.Import(saveLayout);}
        catch{Stop();rules.Mode=0;last="导入失败，本次运行已暂停监测，请核对规则。";throw;}
        Stop();rules=next;last="已导入规则，当前为手动模式。";
    }
    async Task Check(Dictionary<string,string> ready){
        var source=events;
        while(!owner.IsEnabled&&source==events&&owner.IsVisible)await Task.Delay(400);
        if(busy||source!=events||!owner.IsEnabled)return;
        busy=true;
        try{

            if(ready.Count==0)return;
            if(ready.Count>12)throw new IOException("一次出现超过 12 个文件，请使用手动预览核对。");
            if(rules.Mode==1&&MessageBox.Show(owner,"归档以下 "+ready.Count+" 个新文件？\n"+String.Join("\n",ready.Keys.Take(12))+
                "\n移至 %LOCALAPPDATA%\\Foldspace\\Snapshots，可逐批复原。","Foldspace",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            XElement icons;
            using(var view=new DesktopView())icons=view.Read(null);
            int count=await Task.Run(()=>Archive(desk,layout,ready,icons,Snapshots.Current()));
            last=DateTime.Now.ToString("HH:mm")+" · 已归档 "+count+" 项";
        }catch(Exception ex){Pause(ex);}
        finally{busy=false;}
    }
    public static int Archive(string dir,string layout,Dictionary<string,string> ready,XElement icons,Snapshots db){
        ArrivalQueue.Protect(ready,dir,layout);
        var rows=DesktopPreview.Scan(dir,dir).Where(x=>DesktopPreview.Eligible(x)&&ready.ContainsKey(x.Name)&&(x.Category=="文档"||x.Category=="媒体")).ToArray();
        if(rows.Length==0)return 0;
        var batch=db.Prepare(rows,icons);
        ArrivalQueue.Protect(ready,dir,layout);
        if(rows.Any(x=>!ready.ContainsKey(x.Name)))throw new IOException("文件或侧栏入口已变化。");
        db.Transfer(batch,false);
        return rows.Length;
    }
}



public sealed class DesktopEvents : IDisposable {
    readonly Dispatcher dispatcher=Dispatcher.CurrentDispatcher;
    readonly DispatcherTimer timer=new DispatcherTimer();
    readonly FileSystemWatcher watcher;
    readonly ArrivalQueue queue=new ArrivalQueue();
    // Keep the original names protected for this session. Editors may
    // replace a document via delete + rename instead of a Changed event.
    readonly HashSet<string> existing=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly string dir,layout;
    readonly WatchRules rules;
    readonly Func<Dictionary<string,string>,Task> handle;
    readonly Action<Exception> fail;
    bool disposed,running;
    public DesktopEvents(string dir,string layout,WatchRules rules,Func<Dictionary<string,string>,Task> handle,Action<Exception> fail){
        this.dir=dir;this.layout=layout;this.rules=rules;this.handle=handle;this.fail=fail;
        if(rules.Mode==0)return;
        watcher=new FileSystemWatcher(dir){
            NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size,
            IncludeSubdirectories=false
        };
        watcher.Created+=Notice;watcher.Changed+=Notice;watcher.Deleted+=Notice;
        watcher.Renamed+=(s,e)=>Post(e.Name,WatcherChangeTypes.Renamed,e.OldName);
        watcher.Error+=(s,e)=>dispatcher.BeginInvoke(new Action(()=>{if(!disposed)fail(e.GetException());}));
        timer.Tick+=Tick;
        try{
            watcher.EnableRaisingEvents=true;
            foreach(var path in Directory.EnumerateFileSystemEntries(dir))existing.Add(Path.GetFileName(path));
        }catch{Dispose();throw;}
    }
    void Notice(object sender,FileSystemEventArgs e){Post(e.Name,e.ChangeType);}
    void Post(string name,WatcherChangeTypes type,string oldName=null){
        dispatcher.BeginInvoke(new Action(()=>{
            if(disposed)return;
            try{
                var now=DateTime.UtcNow;
                if(type==WatcherChangeTypes.Renamed){
                    queue.Notice(dir,rules,oldName,WatcherChangeTypes.Deleted,now);
                    if(String.IsNullOrEmpty(oldName)||existing.Contains(oldName))existing.Add(name);
                    type=WatcherChangeTypes.Created;
                }
                queue.Notice(dir,rules,name,existing.Contains(name)?WatcherChangeTypes.Deleted:type,now);
                Schedule();
            }
            catch(Exception ex){fail(ex);}
        }));
    }
    void Schedule(){
        timer.Stop();
        if(disposed||running)return;
        var next=queue.Next;
        if(!next.HasValue)return;
        timer.Interval=TimeSpan.FromMilliseconds(Math.Max(100,(next.Value-DateTime.UtcNow).TotalMilliseconds+250));
        timer.Start();
    }
    async void Tick(object sender,EventArgs e){
        timer.Stop();
        if(disposed||running)return;
        running=true;
        try{
            var ready=queue.Due(dir,DateTime.UtcNow,layout);
            if(ready.Count>0)await handle(ready);
        }catch(Exception ex){fail(ex);}
        finally{running=false;Schedule();}
    }
    public void Dispose(){
        disposed=true;timer.Stop();
        if(watcher!=null)watcher.Dispose();
    }
}
