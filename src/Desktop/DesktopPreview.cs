using System;
using System.IO;
using System.Xml.Linq;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

public static class DesktopPreview {
    public class Entry {
        internal string Stamp;
        public string Source {get;set;}
        public string Name {get;set;}
        public string Category {get;set;}
        public string Reason {get;set;}
    }

    static readonly Dictionary<string,string> apps = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
        {"steam.exe","游戏"},{"EpicGamesLauncher.exe","游戏"},{"WeGame.exe","游戏"},{"UbisoftConnect.exe","游戏"},
        {"ChatGPT.exe","AI"},{"Codex.exe","AI"},{"ollama.exe","AI"},{"LM Studio.exe","AI"},{"ComfyUI.exe","AI"},
        {"SLDWORKS.exe","学习"},{"GD2.exe","学习"},{"WINWORD.exe","学习"},{"EXCEL.exe","学习"},{"POWERPNT.exe","学习"},
        {"WeChat.exe","日常"},{"Weixin.exe","日常"},{"QQ.exe","日常"},{"cloudmusic.exe","日常"},
        {"chrome.exe","工具"},{"msedge.exe","工具"},{"Bandizip.exe","工具"},{"Code.exe","工具"}
    };

    static string LinkTarget(string path) {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
        try {
            dynamic link = shell.CreateShortcut(path);
            try {
                if (!String.IsNullOrWhiteSpace((string)link.Arguments)) return null;
                return (string)link.TargetPath;
            } finally { Marshal.ReleaseComObject(link); }
        } finally { Marshal.ReleaseComObject(shell); }
    }

    static bool Local(string path) {
        return !String.IsNullOrEmpty(path) && path.Length>2 && path[1]==':' && path[2]=='\\'
            && new DriveInfo(path.Substring(0,3)).DriveType==DriveType.Fixed;
    }

    static void Inspect(Entry row,string path) {
        var flags=File.GetAttributes(path);
        if ((flags & (FileAttributes.System|FileAttributes.Hidden|FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Directory|FileAttributes.ReadOnly))!=0
            || row.Name.StartsWith("~$")) {
            row.Category="跳过";
            row.Reason=(flags & FileAttributes.Directory)!=0?"文件夹 · 不展开":"受保护、临时或非本地项目";
            return;
        }
        string ext=Path.GetExtension(path).ToLowerInvariant();
        switch(ext) {
            case ".lnk":
                string target=LinkTarget(path);
                if(!Local(target) || !File.Exists(target) || (File.GetAttributes(target)&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0) {
                    row.Reason="有启动参数或无法确认本地目标"; return;
                }
                string name=Path.GetFileName(target), category;
                row.Reason="指向 "+name;
                if(!apps.TryGetValue(name,out category)) return;
                var info=FileVersionInfo.GetVersionInfo(target);
                if(String.IsNullOrWhiteSpace(info.OriginalFilename) ||
                   !String.Equals(name,info.OriginalFilename,StringComparison.OrdinalIgnoreCase)) {
                    row.Reason+=" · 原始程序名未能核对"; return;
                }
                row.Category=category;
                row.Reason+=" · 原始程序名一致";
                return;
            case ".doc": case ".docx": case ".xlsx": case ".pptx": case ".pdf": case ".odt":
                row.Category="文档"; break;
            case ".png": case ".jpg": case ".jpeg": case ".webp": case ".mp4": case ".mp3": case ".wav": case ".mov":
                row.Category="媒体"; break;
            case ".exe": case ".msi": case ".bat": case ".cmd": case ".ps1": case ".ini": case ".json": case ".config": case ".dll":
                row.Category="跳过"; row.Reason="程序、脚本或配置"; return;
            default: row.Reason="没有明确规则"; return;
        }
        row.Reason="文件类型 "+ext;
    }

    public static List<Entry> Scan(string personal,string shared) {
        var rows=new List<Entry>();
        foreach(bool common in new[]{false,true}) {
            string dir=common?shared:personal;
            string source=common?"公共":"个人";
            if(common && String.Equals(personal,shared,StringComparison.OrdinalIgnoreCase)) continue;
            try {
                if(!Local(dir)) throw new IOException();
                foreach(string path in Directory.EnumerateFileSystemEntries(dir)) {
                    var row=new Entry{Source=source,Name=Path.GetFileName(path),Category="待确认"};
                    try {
                        Inspect(row,path);
                        if(Eligible(row)){
                            row.Stamp=ArrivalQueue.Stamp(path);
                            if(row.Stamp==""){row.Category="跳过";row.Reason="空文件、临时文件或状态已变化";}
                        }
                    }
                    catch(Exception) { row.Category="待确认"; row.Reason="无法读取属性或快捷方式"; }
                    rows.Add(row);
                }
            } catch(Exception) {
                rows.Add(new Entry{Source=source,Name="桌面目录",Category="跳过",Reason="非固定磁盘或无法完整读取"});
            }
        }
        return rows.OrderBy(x=>x.Category=="跳过"?2:x.Category=="待确认"?1:0).ThenBy(x=>x.Category).ThenBy(x=>x.Name).ToList();
    }

    public static bool Eligible(Entry e) {
        return e.Source=="个人" && new[]{"游戏","AI","学习","工具","日常","文档","媒体"}.Contains(e.Category);
    }
    public static void Open(Window owner) {
        var win=new Window{Owner=owner,Title="Foldspace  /  桌面整理预览",Width=810,Height=500,
            WindowStartupLocation=WindowStartupLocation.CenterScreen};
        var panel=new DockPanel{Margin=new Thickness(18)};
        win.Content=panel;
        var header=new DockPanel{Margin=new Thickness(0,0,0,14)};
        DockPanel.SetDock(header,Dock.Top);
        panel.Children.Add(header);
        var refresh=new Button{Content="重新扫描",Padding=new Thickness(14,6,14,6)};
        DockPanel.SetDock(refresh,Dock.Right);
        header.Children.Add(refresh);
        var status=new TextBlock{VerticalAlignment=VerticalAlignment.Center,FontSize=15,TextWrapping=TextWrapping.Wrap};
        header.Children.Add(status);
        var note=new TextBlock{Text="Ctrl 多选个人文件。公共、待确认和跳过项不移动。整理前自动建立快照。",Margin=new Thickness(0,12,0,0)};
        DockPanel.SetDock(note,Dock.Bottom);
        panel.Children.Add(note);
        var grid=new GridView{AllowsColumnReorder=false};
        Action<string,string,int> column=(label,key,width)=>grid.Columns.Add(new GridViewColumn{
            Header=label,Width=width,DisplayMemberBinding=new Binding(key)});
        column("来源","Source",60); column("名称","Name",260); column("建议","Category",85); column("依据","Reason",330);
        var list=new ListView{View=grid};
        panel.Children.Add(list);
        RoutedEventHandler scan=async (s,e)=>{
            if(!refresh.IsEnabled)return;
            refresh.IsEnabled=false;
            list.ItemsSource=null;
            status.Text="正在扫描本地桌面…";
            try {
                var rows=await Task.Run(()=>Scan(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)));
                int unknown=rows.Count(x=>x.Category=="待确认"), skipped=rows.Count(x=>x.Category=="跳过");
                status.Text=String.Format("分类建议  {0}      待确认  {1}      跳过  {2}",rows.Count-unknown-skipped,unknown,skipped);
                list.ItemsSource=rows;
            } catch(Exception) {status.Text="扫描失败，请重试。";}
            finally {refresh.IsEnabled=true;}
        };
                var footer=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,12,0,0)};
        DockPanel.SetDock(footer,Dock.Bottom);
        panel.Children.Insert(1,footer);
        var organize=new Button{Content="整理选中项…",Padding=new Thickness(12,6,12,6)};
        var undo=new Button{Content="复原上次整理…",Margin=new Thickness(10,0,0,0),Padding=organize.Padding};
        footer.Children.Add(organize); footer.Children.Add(undo);
        bool busy=false;
        win.Closing+=(s,e)=>{if(busy)e.Cancel=true;};
        Func<bool,Task> run=async restoring=>{
            if(busy||!refresh.IsEnabled)return;
            busy=true;
            footer.IsEnabled=refresh.IsEnabled=list.IsEnabled=false;
            try {
                var db=Snapshots.Current();
                if(restoring) {
                    var batch=db.Latest();
                    if(batch==null){MessageBox.Show(win,"没有尚未复原的记录。");return;}
                    var plan=db.Load(batch);
                    if(MessageBox.Show(win,(string)plan.Attribute("time")+"\n将此批文件和图标恢复到原位置。遇到冲突会停止。\n\n"+
                        String.Join("\n",plan.Elements("file").Take(10).Select(f=>(string)f.Attribute("name")))+
                        "\n共 "+plan.Elements("file").Count()+" 项","复原上次整理",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
                    status.Text="正在核对并复原…";
                    await Task.Run(()=>db.Transfer(batch,true));
                    var wanted=db.Positions(batch);
                    using(var view=new DesktopView()){
                        XElement actual=null;
                        for(int i=0;i<12;i++){
                            await Task.Delay(300);
                            actual=view.Read(null);
                            if(Snapshots.Matches(wanted,actual))break;
                            if(i==2||i==8)view.Read(wanted);
                        }
                        await Task.Run(()=>db.Complete(batch,actual));
                    }
                    MessageBox.Show(win,"文件已归位，图标坐标核对通过。");
                } else {
                    var selected=list.SelectedItems.Cast<Entry>().ToArray();
                    if(selected.Length==0||selected.Any(x=>!Eligible(x))){
                        MessageBox.Show(win,"请只选择有分类建议的个人文件。可按 Ctrl 多选。");return;
                    }
                    var layout=FirstRun.Read(Foldspace.LayoutPath);
                    string desk=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    var protectedPaths=ArrivalQueue.ProtectedPaths(layout);
                    if(selected.Any(x=>protectedPaths.Contains(Path.GetFullPath(Path.Combine(desk,x.Name)))))
                        throw new IOException("选中项包含侧栏正在使用的路径，请取消选择该项。");
                    if(MessageBox.Show(win,"将从个人桌面移走 "+selected.Length+" 项，按类别存入 %LOCALAPPDATA%\\Foldspace\\Snapshots 下的本次归档。其他地方引用旧路径的链接可能失效。可逐批复原。\n\n"+
                        String.Join("\n",selected.Take(10).Select(x=>x.Name+" → "+x.Category)),"确认整理",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
                    status.Text="正在建立快照并整理…";
                    XElement icons;
                    using(var view=new DesktopView())icons=view.Read(null);
                    var batch=await Task.Run(()=>db.Prepare(selected,icons));
                    await Task.Run(()=>db.Transfer(batch,false));
                    MessageBox.Show(win,"已整理 "+selected.Length+" 项。归档位置可在资源管理器中打开。\n"+batch);
                }
            } catch(Exception ex){Diagnostics.Record(Diagnostics.Event.整理或复原中断);MessageBox.Show(win,ex.Message+"\n操作已停止。若有部分移动，请检查文件后使用「复原上次整理」。","Foldspace");}
            finally {
                busy=false;footer.IsEnabled=refresh.IsEnabled=list.IsEnabled=true;
                scan(null,null);
            }
        };
        organize.Click+=async (s,e)=>await run(false);
        undo.Click+=async (s,e)=>await run(true);
win.Loaded+=scan;
        refresh.Click+=scan;
        win.ShowDialog();
    }
}
