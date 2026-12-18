using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;

internal static class FirstRun {
    public static string Resolve(string program,string userData){
        string legacy=Path.Combine(program,"layout.xml");
        if(File.Exists(legacy)||File.Exists(legacy+".bak")||File.Exists(legacy+".new"))return legacy;
        if(String.IsNullOrWhiteSpace(userData))throw new IOException("无法定位当前用户的本地应用数据目录。");
        return Path.Combine(userData,"Foldspace","layout.xml");
    }

    internal static void Validate(XElement layout){
        if(layout.Name!="layout"||layout.Descendants().Any(n=>
            String.IsNullOrWhiteSpace((string)n.Attribute("name"))||
            (n.Name=="item" ? n.HasElements||String.IsNullOrWhiteSpace((string)n.Attribute("target"))
                            : n.Name!="group"||n.Parent!=layout)))
            throw new InvalidDataException("布局结构不完整。");
    }
    public static XElement Read(string path){
        // Layout data lives in attributes. Indentation must not become nodes when reordering entries.
        var settings=new System.Xml.XmlReaderSettings{DtdProcessing=System.Xml.DtdProcessing.Prohibit,MaxCharactersInDocument=8388608,IgnoreWhitespace=true};
        using(var input=File.OpenRead(path))
        using(var reader=System.Xml.XmlReader.Create(input,settings)){
            var layout=XElement.Load(reader);
            Validate(layout);
            return layout;
        }
    }
    static void Write(string path,XElement layout,string backup){
        Validate(layout);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        bool created=false;
        try{
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;
                layout.Save(output);output.Flush(true);
            }
            Read(temp);
            if(backup==null)File.Move(temp,path);
            else File.Replace(temp,path,backup);
            created=false;
        }finally{
            if(created&&File.Exists(temp))File.Delete(temp);
        }
    }
    public static void Save(string path,XElement layout){
        Read(path); // Never rotate an unreadable file into the last good backup.
        Write(path,layout,path+".bak");
    }
    public static string Ensure(string path){
        bool exists=File.Exists(path);
        if(exists){
            try{Read(path);return null;}
            catch(System.Xml.XmlException){}
            catch(InvalidDataException){}
        }
        if(File.Exists(path+".bak")){
            XElement backup;
            try{backup=Read(path+".bak");}
            catch(Exception ex){throw new IOException("布局和备份均无法读取，已保留原文件。\n"+path,ex);}
            string damaged=exists?path+".damaged-"+Guid.NewGuid().ToString("N"):null;
            Write(path,backup,damaged);
            return "已从上次有效的布局备份恢复。最近一次改动可能未保留。\n"+(damaged??path);
        }
        if(exists)throw new InvalidDataException("布局损坏且没有可用备份，已保留原文件。\n"+path);
        if(File.Exists(path+".bak")||File.Exists(path+".new"))
            throw new IOException("检测到旧配置的备份或未完成的保存。请先检查并恢复布局文件。\n"+path);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var layout=Create(Discover());
        // Publish only a complete XML file. A competing process cannot overwrite a layout.
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                layout.Save(output);output.Flush(true);
            }
            try{File.Move(temp,path);}
            catch(IOException){if(!File.Exists(path))throw;}
        }finally{if(File.Exists(temp))File.Delete(temp);}
        return null;
    }

    static readonly string[][] groups={
        new[]{"","Steam","ChatGPT"},
        new[]{"游戏","鸣潮","Epic Games Launcher","WeGame","Ubisoft Connect","Xbox","Minecraft Launcher"},
        new[]{"AI","Codex","DeepSeek","DeepSeek Harness","Gemini","Claude","Ollama","LM Studio","ComfyUI"},
        new[]{"学习","Word","Excel","PowerPoint","OneNote","计算器","Calculator","记事本","Notepad","SOLIDWORKS","GX Works2"},
        new[]{"日常","微信","WeChat","QQ","网易云音乐","Spotify","Discord","哔哩哔哩"},
        new[]{"工具","Microsoft Edge","Google Chrome","Firefox","Visual Studio Code","Bandizip","画图","Paint","终端","Terminal"}
    };
    internal static XElement Create(IDictionary<string,string> apps){
        var root=new XElement("layout");
        var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var row in groups){
            var parent=root;
            if(row[0]!=""){parent=new XElement("group",new XAttribute("name",row[0]));root.Add(parent);}
            foreach(var name in row.Skip(1)){
                string id;
                if(!apps.TryGetValue(name,out id)||String.IsNullOrWhiteSpace(id)||!used.Add(id))continue;
                parent.Add(new XElement("item",new XAttribute("name",name),new XAttribute("target",@"shell:AppsFolder\"+id)));
            }
        }
        return root;
    }

    static void Release(object item){
        if(item!=null&&Marshal.IsComObject(item))Marshal.ReleaseComObject(item);
    }
    internal static IDictionary<string,string> Discover(bool all=false){
        var found=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var wanted=new HashSet<string>(groups.SelectMany(row=>row.Skip(1)),StringComparer.OrdinalIgnoreCase);
        dynamic shell=null,folder=null,items=null;
        try{
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application",true));
            folder=shell.NameSpace("shell:AppsFolder");
            items=folder.Items();
            int count=items.Count;
            for(int i=0;i<count;i++){
                dynamic item=null,check=null;
                try{
                    item=items.Item(i);
                    string name=item.Name;
                    if(String.IsNullOrWhiteSpace(name)||(!all&&!wanted.Contains(name)))continue;
                    System.Xml.XmlConvert.VerifyXmlChars(name);
                    string id=item.Path;
                    if(String.IsNullOrWhiteSpace(id))continue;
                    System.Xml.XmlConvert.VerifyXmlChars(id);
                    check=folder.ParseName(id);
                    if(check==null)continue;
                    string prior;
                    if(found.TryGetValue(name,out prior)&&!String.Equals(prior,id,StringComparison.OrdinalIgnoreCase))
                        found[name]=null;
                    else found[name]=id;
                }catch(COMException){}catch(System.Xml.XmlException){}
                finally{if(!Object.ReferenceEquals((object)item,(object)check))Release((object)check);Release((object)item);}
            }
        }catch(COMException){}catch(Microsoft.CSharp.RuntimeBinder.RuntimeBinderException){}
        finally{Release((object)items);Release((object)folder);Release((object)shell);}
        return found;
    }
}
