using System;
using System.IO;
using System.Xml.Linq;
using System.Linq;
using System.Runtime.InteropServices;

// Explorer's desktop is an IShellView. Use IFolderView on an STA.
internal sealed class DesktopView : IDisposable {
    IntPtr windows, dispatch, provider, browser, view, folder;
    [StructLayout(LayoutKind.Sequential)] struct Point {public int x,y;}
    delegate int Find(IntPtr self, [MarshalAs(UnmanagedType.Struct)] ref object loc,
        [MarshalAs(UnmanagedType.Struct)] ref object root,int kind,out int hwnd,int options,out IntPtr disp);
    delegate int Service(IntPtr self,ref Guid service,ref Guid iid,out IntPtr result);
    delegate int Query(IntPtr self,out IntPtr result);
    delegate int Count(IntPtr self,int flags,out int count);
    delegate int Item(IntPtr self,int index,out IntPtr pidl);
    delegate int Position(IntPtr self,IntPtr pidl,out Point point);
    delegate int Auto(IntPtr self);
    delegate int Place(IntPtr self,int n,ref IntPtr pidl,ref Point point,int flags);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern int SHGetNameFromIDList(IntPtr pidl,uint format,[MarshalAs(UnmanagedType.LPWStr)] out string name);
    static T Method<T>(IntPtr p,int slot) where T:class {
        return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(p),slot*IntPtr.Size),typeof(T)) as T;
    }
    static void Check(int hr) { if(hr!=0) throw new IOException("无法访问桌面视图，错误 "+hr); }
    static IntPtr Interface(IntPtr p,string id) {
        Guid g=new Guid(id); IntPtr result; Check(Marshal.QueryInterface(p,ref g,out result)); return result;
    }
    public DesktopView() {
        IntPtr unk;
        object shell=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")));
        unk=Marshal.GetIUnknownForObject(shell);
        try {
            windows=Interface(unk,"85CB6900-4D95-11CF-960C-0080C7F4EE85");
            object loc=0,root=null; int hwnd;
            Check(Method<Find>(windows,15)(windows,ref loc,ref root,8,out hwnd,1,out dispatch));
            provider=Interface(dispatch,"6D5140C1-7436-11CE-8034-00AA006009FA");
            Guid service=new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"), iid=new Guid("000214E2-0000-0000-C000-000000000046");
            Check(Method<Service>(provider,3)(provider,ref service,ref iid,out browser));
            Check(Method<Query>(browser,15)(browser,out view));
            folder=Interface(view,"CDE725B0-CCC9-4519-917E-325D72FAB4CE");
        } catch {Dispose();throw;} finally {Marshal.Release(unk);Marshal.ReleaseComObject(shell);}
    }
    public void Dispose() {
        foreach(var p in new[]{folder,view,browser,provider,dispatch,windows}) if(p!=IntPtr.Zero) Marshal.Release(p);
    }
    public XElement Read(XElement restore) {
        int count;
        Check(Method<Count>(folder,7)(folder,2,out count));
        var result=new XElement("icons",new XAttribute("manual",Method<Auto>(folder,14)(folder)==1));
        for(int i=0;i<count;i++) {
            IntPtr id;
            Check(Method<Item>(folder,6)(folder,i,out id));
            try {
                string name; Point pt;
                if(SHGetNameFromIDList(id,0x80058000,out name)!=0 || String.IsNullOrEmpty(name)) continue;
                Check(Method<Position>(folder,11)(folder,id,out pt));
                result.Add(new XElement("icon",new XAttribute("path",name),new XAttribute("x",pt.x),new XAttribute("y",pt.y)));
                if(restore==null || !(bool)result.Attribute("manual")) continue;
                var old=restore.Elements().FirstOrDefault(x=>String.Equals(name,(string)x.Attribute("path"),StringComparison.OrdinalIgnoreCase));
                if(old==null) continue;
                pt.x=(int)old.Attribute("x");pt.y=(int)old.Attribute("y");
                Check(Method<Place>(folder,16)(folder,1,ref id,ref pt,0x80));
            } finally { Marshal.FreeCoTaskMem(id); }
        }
        return result;
    }
}
