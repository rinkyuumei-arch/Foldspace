using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;

internal static class Diagnostics {
    public const string Version="0.20.0-beta.3";
    const int Limit=500000;
    static readonly Stopwatch clock=new Stopwatch();
    static string current,previous;
    internal static long StartupMs {get;private set;}
    internal static bool Failed {get;private set;}
    // Only fixed event names and numeric measurements may cross the log boundary.
    internal enum Event {
        启动,登录启动,就绪,主屏参数,全屏静默,静默解除,正常退出,
        布局已回退,桌面跟随异常,桌面跟随恢复,搜索热键冲突,
        启动失败,设置保存失败,监测已暂停,整理或复原中断,备份或迁移失败,未处理异常
    }
    static string Level(Event e){
        if((int)e>=(int)Event.启动失败)return "ERROR";
        if(e==Event.桌面跟随恢复)return "INFO";
        return (int)e>=(int)Event.布局已回退?"WARN":"INFO";
    }
    internal static void Begin(string home,bool login){
        clock.Restart();
        if(String.IsNullOrEmpty(home)){Failed=true;return;}
        try{
            string folder=Path.Combine(home,"Foldspace","Logs");
            Directory.CreateDirectory(folder);
            current=Path.Combine(folder,"events.log");
            previous=Path.Combine(folder,"previous.log");
            Record(login?Event.登录启动:Event.启动);
        }catch(Exception){Failed=true;}
    }
    internal static void Ready(){
        clock.Stop();StartupMs=clock.ElapsedMilliseconds;
        Record(Event.就绪);
    }
    internal static void Record(Event e,int width=0,int height=0,int scale=0){
        if(current==null)return;
        try{
            string detail=e==Event.就绪?"  "+StartupMs+" ms":
                e==Event.主屏参数?"  "+width+" × "+height+(scale>0?"  "+scale+"%":""):
                e==Event.启动||e==Event.登录启动?"  "+Version:"";
            byte[] bytes=Encoding.UTF8.GetBytes(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture)
                +"  "+Level(e)+"  "+e+detail+"\r\n");
            lock(clock){
                if(File.Exists(current)&&new FileInfo(current).Length+bytes.Length>Limit){
                    if(File.Exists(previous))File.Replace(current,previous,null);
                    else File.Move(current,previous);
                }
                using(var output=new FileStream(current,FileMode.Append,FileAccess.Write,FileShare.Read))
                    output.Write(bytes,0,bytes.Length);
                Failed=false;
            }
        }catch(Exception){Failed=true;}
    }
    internal static string Recent(){
        if(current==null)return "日志目录不可用。";
        try{
            lock(clock){
                var lines=new List<string>();
                foreach(string file in new[]{current,previous}){
                    if(!File.Exists(file))continue;
                    if(new FileInfo(file).Length>Limit)return "日志大小异常，已跳过读取。";
                    lines.AddRange(File.ReadLines(file,Encoding.UTF8).Reverse().Take(100-lines.Count));
                    if(lines.Count==100)break;
                }
                return lines.Count==0?"暂无记录。":String.Join(Environment.NewLine,lines);
            }
        }catch(Exception){return "日志暂时无法读取，请稍后重试。";}
    }
    internal static void Verify(string folder){
        string saved=current,old=previous;
        bool failed=Failed;
        try{
            current=Path.Combine(folder,"rotation.log");previous=Path.Combine(folder,"prior.log");
            for(int i=0;i<2;i++){
                using(var f=File.Create(current))f.SetLength(Limit-1);
                Record(Event.布局已回退);
                if(Failed||new FileInfo(previous).Length!=Limit-1||
                    new FileInfo(current).Length+new FileInfo(previous).Length>2*Limit)
                    throw new Exception("log rotation");
            }
            Record(Event.设置保存失败);
            if(!Recent().StartsWith(File.ReadAllLines(current).Last())||!Recent().Contains("WARN")||!Recent().Contains("ERROR"))
                throw new Exception("diagnostic sequence");
            using(var locked=File.Open(current,FileMode.Open,FileAccess.Read,FileShare.None)){
                Record(Event.主屏参数);
                if(!Failed)throw new Exception("log lock");
            }
            Record(Event.主屏参数,2048,1476,125);
            if(Failed)throw new Exception("log retry");
        }finally{current=saved;previous=old;Failed=failed;}
    }
}
