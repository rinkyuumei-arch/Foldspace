using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

partial class Foldspace {
 sealed partial class Center {
  string summary;
  TextBox logBox;
  Button logButton;
  void ToggleLog(){
   bool show=logBox.Visibility!=Visibility.Visible;
   logBox.Text=show?Diagnostics.Recent():"";
   logBox.Visibility=show?Visibility.Visible:Visibility.Collapsed;
   logButton.Content=show?"收起日志":"查看日志";
   if(show){logBox.ScrollToHome();logBox.BringIntoView();}
  }
  void StatusPage(){
   var handle=new WindowInteropHelper(live).Handle;
   bool follow=live.EnabledOption("follow");
   bool issue=Diagnostics.Failed||(follow&&live.follower.Failed);
   var head=new DockPanel{Margin=new Thickness(0,0,8,14)};
   Side(head,Label(issue?"●  需检查":"●  运行中",13,issue?"#F3C887":"#92D6B6"),Dock.Right);
   head.Children.Add(Label("Foldspace    /    v"+Diagnostics.Version,14,"#E4C58F"));
   body.Children.Add(head);
   var rows=new StackPanel();
   body.Children.Add(new Border{Background=Ink("#21252D"),CornerRadius=new CornerRadius(12),
    Padding=new Thickness(18,7,18,7),Margin=new Thickness(0,0,7,16),Child=rows});
   summary="Foldspace "+Diagnostics.Version;
   Action<string,string> add=(key,value)=>{
    var row=new DockPanel{Height=38};
    Side(row,Label(value,13,"#F1F0EC"),Dock.Right);
    row.Children.Add(Label(key,13,"#B9BFCA"));
    rows.Children.Add(row);
    summary+=Environment.NewLine+key+"  "+value;
   };
   add("启动耗时",Diagnostics.StartupMs+" ms");
   add("主屏分辨率与缩放",FullScreen.Display(handle));
   add("全屏静默",!live.EnabledOption("quiet")?"已关闭":live.fullscreenQuiet?"已触发":"未触发");
   add("自动整理",live.sorting==null?"测试模式":live.sorting.ModeName);
   add("虚拟桌面跟随",!follow?"已关闭":live.follower.Failed?"异常，等待重试":"已开启");
   add("本地日志",Diagnostics.Failed?"写入失败":"可用");
   var tools=new WrapPanel();body.Children.Add(tools);
   var feedback=Label("",12,"#E4C58F");
   logBox=new TextBox{Visibility=Visibility.Collapsed,IsReadOnly=true,Height=175,
    FontFamily=new FontFamily("Microsoft YaHei UI"),FontSize=12,Foreground=Ink("#E0E3EA"),
    Background=Ink("#111419"),BorderThickness=new Thickness(0),Padding=new Thickness(10),
    VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
   logButton=Btn("查看日志",ToggleLog);
   tools.Children.Add(logButton);
   tools.Children.Add(Btn("复制诊断信息",()=>{
    try{Clipboard.SetText(summary);feedback.Text="已复制状态摘要，未包含日志。";}
    catch(System.Runtime.InteropServices.ExternalException){feedback.Text="剪贴板被占用，请重试。";}
   },true));
   tools.Children.Add(Btn("刷新",RenderPage));
   body.Children.Add(feedback);
   Note("显示已生效的状态。启动耗时从程序启动计至侧栏加载，不含系统登录等待。");
   Note("日志仅保存在本机，最多 1 MB。此处显示最近 100 条，新记录在前。");
   body.Children.Add(logBox);
  }
 }
}
