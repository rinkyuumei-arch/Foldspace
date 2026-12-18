using System;
using System.IO;
using System.Runtime.InteropServices;

internal static class LoginShortcut {
    const string marker="Foldspace - launch at login";
    public static string Location {
        get{
            string dir=Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            if(String.IsNullOrEmpty(dir))throw new IOException("未找到当前用户的启动文件夹。");
            return Path.Combine(dir,"Foldspace.lnk");
        }
    }
    public static bool Read(string path){
        if(!File.Exists(path))return false;
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("启动项路径被占用。");
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
        try{
            dynamic link=shell.CreateShortcut(path);
            try{
                if(link.Description!=marker||link.Arguments!="--login"||!String.Equals((string)link.TargetPath,
                    System.Reflection.Assembly.GetExecutingAssembly().Location,StringComparison.OrdinalIgnoreCase))
                    throw new IOException("已有其他同名启动项，请先在启动文件夹中检查。");
                return true;
            }finally{Marshal.ReleaseComObject(link);}
        }finally{Marshal.ReleaseComObject(shell);}
    }
    public static void Set(string path,bool on){
        if(Read(path)==on)return;
        if(!on){File.Delete(path);return;}
        string exe=System.Reflection.Assembly.GetExecutingAssembly().Location;
        string tmp=Path.Combine(Path.GetDirectoryName(path),Guid.NewGuid().ToString("N")+".lnk");
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
        try{
            dynamic link=shell.CreateShortcut(tmp);
            try{
                link.TargetPath=exe;link.Arguments="--login";link.Description=marker;
                link.WorkingDirectory=Path.GetDirectoryName(exe);
                link.Save();
            }finally{Marshal.ReleaseComObject(link);}
            if(!Read(tmp))throw new IOException("自启动快捷方式创建失败。");
            File.Move(tmp,path);
        }finally{
            Marshal.ReleaseComObject(shell);
            if(File.Exists(tmp))File.Delete(tmp);
        }
    }
    public static void Test(){
        string path=Path.Combine(Path.GetTempPath(),"Foldspace-"+Guid.NewGuid().ToString("N")+".lnk");
        Set(path,true);
        if(!Read(path))throw new Exception("login enable");
        Set(path,false);
        if(File.Exists(path))throw new Exception("login disable");
    }
}

internal static class PrimaryWorkArea {
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds {public int left,top,right,bottom;}
    [DllImport("user32.dll",EntryPoint="SystemParametersInfoW")]
    static extern bool SystemParametersInfo(uint action,uint param,out Bounds bounds,uint flags);
    public static System.Windows.Rect Read(System.Windows.Media.Visual visual){
        // SPI_GETWORKAREA tracks the primary desktop after login, scaling and taskbar changes.
        Bounds b;
        if(!SystemParametersInfo(0x0030,0,out b,0)||b.right<=b.left||b.bottom<=b.top)
            return System.Windows.Rect.Empty;
        var dpi=System.Windows.Media.VisualTreeHelper.GetDpi(visual);
        return new System.Windows.Rect(b.left/dpi.DpiScaleX,b.top/dpi.DpiScaleY,
            (b.right-b.left)/dpi.DpiScaleX,(b.bottom-b.top)/dpi.DpiScaleY);
    }
}

internal static class FullScreen {
    [StructLayout(LayoutKind.Sequential)]
    struct Box {public int left,top,right,bottom;}
    [StructLayout(LayoutKind.Sequential)]
    struct Info {public int size; public Box bounds,work; public int flags;}
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Box rect);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd,int flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor,ref Info info);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,System.Text.StringBuilder text,int max);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out Box rect,int size);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    static bool supportsDpiContext=true;
    static bool Covers(Box r,Box screen){
        return r.left<=screen.left&&r.top<=screen.top&&r.right>=screen.right&&r.bottom>=screen.bottom;
    }
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
    internal static string Display(IntPtr window,bool record=false){
        IntPtr before=IntPtr.Zero;
        try{
            before=SetThreadDpiAwarenessContext(new IntPtr(-3));
            if(before==IntPtr.Zero)return "暂不可用";
            var monitor=MonitorFromWindow(window,1);
            var info=new Info{size=Marshal.SizeOf(typeof(Info))};
            if(!GetMonitorInfo(monitor,ref info))return "暂不可用";
            uint x,y;
            int scale=GetDpiForMonitor(monitor,0,out x,out y)==0?(int)Math.Round(x*100.0/96):0;
            int width=info.bounds.right-info.bounds.left,height=info.bounds.bottom-info.bounds.top;
            if(record)Diagnostics.Record(Diagnostics.Event.主屏参数,width,height,scale);
            return width+" × "+height+(scale>0?"   /   "+scale+"%":"");
        }catch(EntryPointNotFoundException){return "暂不可用";}
        finally{if(before!=IntPtr.Zero)SetThreadDpiAwarenessContext(before);}
    }
    static bool CoversMonitor(IntPtr self,IntPtr hwnd){
        // DWM frames are physical pixels. Request monitor bounds in the same units.
        // Older Windows builds can use both User32 rectangles in the caller's units.
        IntPtr previous=IntPtr.Zero;
        if(supportsDpiContext){
            try{previous=SetThreadDpiAwarenessContext(new IntPtr(-3));} // PER_MONITOR_AWARE
            catch(EntryPointNotFoundException){supportsDpiContext=false;}
        }
        try{
            var info=new Info{size=Marshal.SizeOf(typeof(Info))};
            if(!GetMonitorInfo(MonitorFromWindow(self,1),ref info))return false;
            Box rect;
            if(previous==IntPtr.Zero||DwmGetWindowAttribute(hwnd,9,out rect,16)!=0){
                if(!GetWindowRect(hwnd,out rect))return false;
            }
            return Covers(rect,info.bounds);
        }finally{
            if(previous!=IntPtr.Zero)SetThreadDpiAwarenessContext(previous);
        }
    }
    public static bool Active(IntPtr self){
        IntPtr hwnd=GetForegroundWindow();
        if(hwnd==IntPtr.Zero||hwnd==self||hwnd==GetShellWindow())return false;
        if(!CoversMonitor(self,hwnd))return false;
        var name=new System.Text.StringBuilder(128);
        GetClassName(hwnd,name,name.Capacity);
        switch(name.ToString()){
            case "Progman":case "WorkerW":case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":return false;
            default:return true;
        }
    }
    public static void Test(){
        var native=new Box{right=2560,bottom=1600};
        if(Covers(new Box{right=2560,bottom=1528},native)||!Covers(native,native))
            throw new Exception("maximized vs fullscreen at 150% scale");
        var screen=new Box{right=1920,bottom=1080};
        if(!Covers(screen,screen)||Covers(new Box{right=1920,bottom=1040},screen)||
           Covers(new Box{left=1920,right=3840,bottom=1080},screen))throw new Exception("fullscreen bounds");
    }
}


internal sealed class DesktopFollower {
    [ComImport,Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Manager {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr hwnd,out int current);
        [PreserveSig] int GetWindowDesktopId(IntPtr hwnd,out Guid id);
        [PreserveSig] int MoveWindowToDesktop(IntPtr hwnd,ref Guid id);
    }
    Manager api;
    DateTime next;
    bool away;
    Manager Connect(){
        if(api==null)api=(Manager)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A"),true));
        return api;
    }
    // A non-activating window identifies the active desktop even when it has no apps.
    static System.Windows.Window Marker(){
        return new System.Windows.Window{Width=1,Height=1,Left=0,Top=0,Opacity=0,
            WindowStyle=System.Windows.WindowStyle.None,ResizeMode=System.Windows.ResizeMode.NoResize,
            ShowActivated=false,ShowInTaskbar=false,IsHitTestVisible=false};
    }
    static IntPtr Handle(System.Windows.Window window){
        return new System.Windows.Interop.WindowInteropHelper(window).Handle;
    }
    System.Windows.Window probe;
    int pendingQueries;
    void Clear(){
        pendingQueries=0;
        if(probe!=null){probe.Close();probe=null;}
    }
    Guid Destination(){
        if(probe==null){probe=Marker();probe.Show();}
        Guid id;
        int hr=Connect().GetWindowDesktopId(Handle(probe),out id);
        // The shell may not have registered the new probe yet. Retry on
        // the next scheduled check without sleeping on the UI thread.
        if(hr==unchecked((int)0x8002802B)&&pendingQueries++<2)return Guid.Empty;
        Marshal.ThrowExceptionForHR(hr);
        if(id!=Guid.Empty)Clear();
        return id;
    }
    internal bool Failed {get;private set;}
    public bool Away(IntPtr hwnd,bool testing=false){
        if(DateTime.UtcNow<next)return away;
        next=DateTime.UtcNow.AddMilliseconds(350);
        try{
            int current;
            Marshal.ThrowExceptionForHR(Connect().IsWindowOnCurrentVirtualDesktop(hwnd,out current));
            if(current!=0){
                if(Failed){Failed=false;Diagnostics.Record(Diagnostics.Event.桌面跟随恢复);}
                Clear();return away=false;
            }
            away=true;
            Guid id=Destination();
            if(id==Guid.Empty)return true;
            Marshal.ThrowExceptionForHR(api.MoveWindowToDesktop(hwnd,ref id));
            Marshal.ThrowExceptionForHR(api.IsWindowOnCurrentVirtualDesktop(hwnd,out current));
            return away=current==0;
        }catch(Exception){
            Clear();if(testing)throw;
            if(!Failed)Diagnostics.Record(Diagnostics.Event.桌面跟随异常);
            Failed=true;
            if(api!=null)Marshal.ReleaseComObject(api);
            api=null;next=DateTime.UtcNow.AddSeconds(4);
            return away=false;
        }
    }
    public string Test(){
        var marker=Marker();
        try{
            marker.Show();
            var h=Handle(marker);
            Guid id=Destination(),original;
            for(int n=0;n<8 && id==Guid.Empty;n++){System.Threading.Thread.Sleep(100);id=Destination();}
            Marshal.ThrowExceptionForHR(api.GetWindowDesktopId(h,out original));
            if(original==Guid.Empty||id!=original)throw new Exception("desktop marker");
            byte[] ids=Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops","VirtualDesktopIDs",null) as byte[];
            for(int i=0;ids!=null&&i+16<=ids.Length;i+=16){
                var bytes=new byte[16];Array.Copy(ids,i,bytes,0,16);
                var other=new Guid(bytes);
                if(other==original||other==Guid.Empty)continue;
                Marshal.ThrowExceptionForHR(api.MoveWindowToDesktop(h,ref other));
                Guid actual;
                Marshal.ThrowExceptionForHR(api.GetWindowDesktopId(h,out actual));
                if(actual!=other)throw new Exception("outbound desktop");
                for(int n=0;n<8 && Away(h,true);n++)System.Threading.Thread.Sleep(150);
                Marshal.ThrowExceptionForHR(api.GetWindowDesktopId(h,out actual));
                if(actual!=original)throw new Exception("return desktop");
                return "Desktop roundtrip OK. ";
            }
            return "Desktop marker only. ";
        }finally{marker.Close();}
    }
}
