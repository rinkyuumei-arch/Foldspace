using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

partial class Foldspace {
 bool welcome,checkOpening;
 static bool NeedsWelcome(string path,bool test,bool login){
  return !login&&!test&&!File.Exists(path)&&!File.Exists(path+".bak")&&!File.Exists(path+".new");
 }
 sealed partial class Center {
  static Stream ArtStream(string name){
   return typeof(Center).Assembly.GetManifestResourceStream(name);
  }
  void Opening(bool first){
   var settings=Content;
   var scene=new Grid{Background=Ink("#101012"),ClipToBounds=true,Focusable=true};
   Content=scene;
   var picture=new Image{Stretch=Stretch.Uniform};
   RenderOptions.SetBitmapScalingMode(picture,BitmapScalingMode.HighQuality);
   var movie=new MediaElement{LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,
    Stretch=Stretch.Uniform,IsMuted=true};
   scene.Children.Add(movie);
   var skip=Label("单击或按 Esc 跳过",12,"#BCB4A6");
   skip.HorizontalAlignment=HorizontalAlignment.Right;skip.VerticalAlignment=VerticalAlignment.Bottom;
   skip.Margin=new Thickness(20);scene.Children.Add(skip);
   var limit=new DispatcherTimer{Interval=TimeSpan.FromSeconds(6)};
   bool done=false,opened=false;
   string path=null;
   Action finish=null;
   KeyEventHandler key=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;finish();}};
   EventHandler closed=null;
   Action cleanup=()=>{
    limit.Stop();PreviewKeyDown-=key;Closed-=closed;
    movie.Close();
    if(path!=null)try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
   };
   closed=(s,e)=>{if(!done){done=true;cleanup();}};
   Closed+=closed;
   Action<int> go=next=>{
    Content=settings;page=next;RenderPage();links[page].Focus();
    if(live.checkOpening){
     if(page!=0||preview.Child==null)throw new Exception("Missing layout preview");
     File.AppendAllText("opening.log","Layout ready\n");
     page=tabs.Length-1;RenderPage();Opening(false);
    }
   };
   finish=()=>{
    if(done)return;
    done=true;cleanup();
    if(live.checkOpening)File.AppendAllText("opening.log","Finished opened="+opened+"\n");
    if(!first){
     Content=settings;links[page].Focus();
     if(live.checkOpening){
      if(page!=tabs.Length-1)throw new Exception("Replay did not return to About");
      File.AppendAllText("opening.log","Replay skipped, About restored\n");Close();
     }
     return;
    }
    scene.Children.Clear();
    var size=new ScaleTransform(1,1);
    var shift=new TranslateTransform();
    var transforms=new TransformGroup();
    transforms.Children.Add(size);transforms.Children.Add(shift);
    picture.RenderTransform=transforms;picture.RenderTransformOrigin=new Point(.5,.5);
    scene.Children.Add(picture);
    var panel=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,
     Margin=new Thickness(0,140,0,0)};
    scene.Children.Add(panel);
    var heading=Label("Welcome to Foldspace.",29,"#F7F3EA");
    heading.FontFamily=new FontFamily("Segoe UI");heading.HorizontalAlignment=HorizontalAlignment.Center;
    panel.Children.Add(heading);
    var motto=Label("把常用应用留在手边，把桌面还给壁纸。",14,"#D8BC8A");
    motto.HorizontalAlignment=HorizontalAlignment.Center;motto.Margin=new Thickness(0,10,0,26);panel.Children.Add(motto);
    var choices=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
    panel.Children.Add(choices);
    var start=Btn("选择布局",()=>go(0),true);
    choices.Children.Add(start);choices.Children.Add(Btn("从备份迁移",()=>go(4)));
    choices.Children.Add(Btn("使用默认设置",Close));
    start.Focus();
    double ratio=Math.Min(.63,255/Math.Max(1,scene.ActualHeight));
    if(SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast){
     var shrink=new DoubleAnimation(1,ratio,TimeSpan.FromSeconds(.46)){EasingFunction=new CubicEase()};
     size.BeginAnimation(ScaleTransform.ScaleXProperty,shrink);
     size.BeginAnimation(ScaleTransform.ScaleYProperty,shrink);
     shift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,-94,shrink.Duration){EasingFunction=new CubicEase()});
     panel.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromSeconds(.32)){BeginTime=TimeSpan.FromSeconds(.22)});
     panel.Opacity=0;
    }else{size.ScaleX=size.ScaleY=ratio;shift.Y=-94;}
    if(live.checkOpening)Dispatcher.BeginInvoke(new Action(async ()=>{
     await System.Threading.Tasks.Task.Delay(850);
     if(!IsVisible)return;
     var bitmap=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
     bitmap.Render(scene);
     var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
     using(var output=File.Create("welcome.local.png"))encoder.Save(output);
     go(0);
    }));
   };
   scene.MouseLeftButtonDown+=(s,e)=>{if(!done){e.Handled=true;finish();}};
   PreviewKeyDown+=key;scene.Focus();
   limit.Tick+=(s,e)=>finish();
   movie.MediaOpened+=(s,e)=>{opened=true;};
   movie.MediaFailed+=(s,e)=>finish();
   movie.MediaEnded+=(s,e)=>finish();
   try{
    using(var stream=ArtStream("Still.png")){
     picture.Source=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
    }
    if(first&&(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast)){finish();return;}
    var temp=Path.Combine(Path.GetTempPath(),"Foldspace-"+Guid.NewGuid().ToString("N")+".mp4");
    using(var source=ArtStream("Opening.mp4"))
    using(var dest=new FileStream(temp,FileMode.CreateNew,FileAccess.Write)){
     path=temp;source.CopyTo(dest);
    }
    limit.Start();movie.Source=new Uri(path);movie.Play();
    if(live.checkOpening&&!first)Dispatcher.BeginInvoke(new Action(()=>{
     if(done)return;
     var ev=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this),0,Key.Escape){
      RoutedEvent=Keyboard.PreviewKeyDownEvent};
     RaiseEvent(ev);
     if(!ev.Handled)throw new Exception("Escape not handled");
    }));
   }catch(IOException){finish();}
   catch(UnauthorizedAccessException){finish();}
   catch(InvalidOperationException){finish();}
   catch(NotSupportedException){finish();}
  }
 }
}
