using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Xml.Linq;

partial class Foldspace {
 bool Orbit {get{return (string)root.Attribute("layout")=="orbit";}}
 Canvas sky;
 ArcList innerArc,outerArc;
 Border hub;
 TextBlock orbitTitle;
 bool mirror;
 async System.Threading.Tasks.Task CheckOrbitMemory(){
  var sampleIcon=Symbol("cube");
  for(int i=0;i<IconLimit;i++)CacheIcon("demo"+i,sampleIcon);
  ReadIcon("demo0");CacheIcon("demo-extra",sampleIcon);
  if(icons.Count!=IconLimit||recentIcons.Count!=IconLimit||!icons.ContainsKey("demo0")||icons.ContainsKey("demo1"))
   throw new Exception("icon cache eviction");
  var group=new XElement("group",new XAttribute("name","Large"));
  for(int i=0;i<120;i++)
   group.Add(new XElement("item",new XAttribute("name","Test "+i),new XAttribute("target","demo0")));
  root=new XElement("layout",new XAttribute("layout","orbit"),group);
  Build();Reveal();Expand(group);UpdateLayout();
  var items=group.Elements().ToArray();
  Action<int> check=start=>{
   var tiles=outerArc.Children.OfType<Border>().Where(b=>b.Tag!=null).ToList();
   var shown=tiles.Where(b=>b.Visibility==Visibility.Visible).OrderBy(b=>Canvas.GetTop(b)).Select(b=>b.Tag);
   if(tiles.Count>10||!shown.SequenceEqual(items.Skip(start).Take(7)))throw new Exception("orbit range "+start);
  };
  check(0);outerArc.Shift(113,false);check(113);
  outerArc.Shift(-50,false);check(63);
  outerArc.Shift(2,true);await System.Threading.Tasks.Task.Delay(70);
  outerArc.Shift(-4,true);await System.Threading.Tasks.Task.Delay(420);
  check(61);outerArc.Shift(-120,false);check(0);
  HidePanel();
 }
 sealed class ArcList : Canvas {
  readonly Border[] tiles;
  readonly XElement[] entries;
  readonly Foldspace owner;
  readonly bool isOuter;
  int first,last;
  XElement selectedGroup;
  readonly double radius,step;
  readonly int slots;
  readonly bool left;
  readonly string style;
  readonly System.Windows.Shapes.Path marker;
  public int Goal;
  public int Limit {get{return Math.Max(0,tiles.Length-slots);}}
  public static readonly DependencyProperty PhaseProperty=DependencyProperty.Register("Phase",typeof(double),typeof(ArcList),
   new PropertyMetadata(0.0,(d,e)=>((ArcList)d).ArrangeTiles((double)e.NewValue)));
  public ArcList(Foldspace app,XElement parent,bool outer){
   Width=350;Height=600;
   style=app.StyleKey;left=app.dockLeft;radius=outer?284:178;slots=outer?7:5;step=outer?.30:.465;
   owner=app;isOuter=outer;
   entries=parent.Elements().ToArray();
   tiles=new Border[entries.Length];
   double end=End;
   var skin=Box(null,0);app.Skin(skin);
   Band(radius,-end,end,86,skin.BorderBrush);
   Band(radius,-end,end,84,skin.Background);
   Band(radius+38,-end,end,1,Ink("#44"+app.Accent.Substring(1)));
   marker=Band(radius+38,-end,end,2.5,Ink(app.Accent));
   if(Limit==0)marker.Visibility=Visibility.Hidden;
   if(tiles.Length==0){
    var hint=app.Heading("拖入文件",12);hint.Width=76;
    Children.Add(hint);SetLeft(hint,X(radius,0)-38);SetTop(hint,291);
   }
   ArrangeTiles(0);
   PreviewMouseWheel+=(s,e)=>{
    e.Handled=true;app.pending=null;app.away=0;
    if(!outer)app.HidePanel();
    Shift(-Math.Sign(e.Delta),true);
   };
   if(outer){
    AllowDrop=true;
    var target=new Border{Background=Brushes.Transparent,Width=78,Height=60};
    app.DropOn(target,parent);Children.Insert(4,target);
    SetLeft(target,X(radius,0)-39);SetTop(target,270);
    if(tiles.Length==0)Children[Children.Count-1].IsHitTestVisible=false;
   }
  }
  double End {get{return Math.Max(.018,(Math.Min(tiles.Length,slots)-1)*step/2);}}
  double X(double r,double a){return left?r*Math.Cos(a):Width-r*Math.Cos(a);}
  Geometry Curve(double r,double a,double b){
   var geo=new StreamGeometry();
   using(var ctx=geo.Open()){
    ctx.BeginFigure(new Point(X(r,a),300+r*Math.Sin(a)),false,false);
    ctx.ArcTo(new Point(X(r,b),300+r*Math.Sin(b)),new Size(r,r),0,false,left?SweepDirection.Clockwise:SweepDirection.Counterclockwise,true,false);
   }
   geo.Freeze();return geo;
  }
  System.Windows.Shapes.Path Band(double r,double a,double b,double size,Brush brush){
   var path=new System.Windows.Shapes.Path{Data=Curve(r,a,b),Stroke=brush,StrokeThickness=size,
    StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
   Children.Add(path);return path;
  }
  // Keep the same controls while visible. One extra slot on each side
  // prepares the next icon before it starts fading into the arc.
  void UpdateRange(double phase){
   int pad=owner.previewOnly?0:1;
   int start=Math.Max(0,(int)Math.Floor(phase)-pad);
   int end=Math.Min(entries.Length,(int)Math.Ceiling(phase)+slots+pad);
   if(start==first&&end==last)return;
   for(int i=first;i<last;i++){
    if(i>=start&&i<end)continue;
    Children.Remove(tiles[i]);tiles[i]=null;
   }
   first=start;last=end;
   for(int i=first;i<last;i++){
    if(tiles[i]!=null)continue;
    var tile=owner.Tile(entries[i],!isOuter);
    tile.RenderTransformOrigin=new Point(.5,.5);
    tile.RenderTransform=new ScaleTransform();
    tiles[i]=tile;
    SetZIndex(tile,i+1);
    Children.Add(tile);
    if(entries[i]==selectedGroup)HighlightTile(tile);
   }
  }
  void ArrangeTiles(double phase){
   UpdateRange(phase);
   double center=(Math.Min(tiles.Length,slots)-1)*.5;
   for(int i=first;i<last;i++){
    double n=i-phase-center;
    double fade=Clamp(1-(Math.Abs(n)-center)/.72,1);
    fade=fade*fade*(3-2*fade);
    var t=tiles[i];
    t.Opacity=fade;
    t.Visibility=fade>0?Visibility.Visible:Visibility.Hidden;
    if(fade<=0)continue;
    t.IsHitTestVisible=fade>.7;
    double angle=step*Math.Sign(n)*Math.Min(Math.Abs(n),center+.42);
    SetLeft(t,X(radius,angle)-t.Width/2);
    SetTop(t,300+radius*Math.Sin(angle)-t.Height/2);
    var scale=(ScaleTransform)t.RenderTransform;
    scale.ScaleX=scale.ScaleY=(.88+.12*fade)*(1-.035*Math.Abs(n));
   }
   if(Limit>0){
    double start=-End+2*End*phase/tiles.Length;
    marker.Data=Curve(radius+38,start,start+2*End*slots/tiles.Length);
   }
  }
  void HighlightTile(Border tile){
     tile.Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=style=="phantom"?6:14,ShadowDepth=0,Color=style=="mist"?Color.FromRgb(134,224,247):Color.FromRgb(242,196,110),Opacity=style=="phantom"?.56:.95};
  }
  public void SelectGroup(XElement selected){
   selectedGroup=selected;
   for(int i=first;i<last;i++){
    var tile=tiles[i];
    if(entries[i]==selected)HighlightTile(tile);
    else tile.Effect=null;
   }
  }
  public void DragEdge(){
   if(Limit==0||!IsVisible)return;
   Point p=Mouse.GetPosition(this);
   double x=left?p.X:Width-p.X,y=p.Y-300;
   double angle=Math.Atan2(y,x);
   if(Math.Abs(Math.Sqrt(x*x+y*y)-radius)>44||Math.Abs(angle)>End+.24||Math.Abs(angle)<End+.05)return;
   Shift(Math.Sign(angle),true);
  }
  public void Shift(int amount,bool animate){
   int next=(int)Clamp(Goal+amount,Limit);
   if(animate&&next==Goal)return;
   Goal=next;
   double from=(double)GetValue(PhaseProperty);
   // Replace the animation before updating the base value so fast wheel
   // reversals don't briefly build tiles at the previous destination.
   if(animate&&SystemParameters.ClientAreaAnimation&&Math.Abs(from-Goal)>.001)
    BeginAnimation(PhaseProperty,new DoubleAnimation(from,Goal,TimeSpan.FromMilliseconds(225)){
     EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
   else BeginAnimation(PhaseProperty,null);
   SetValue(PhaseProperty,(double)Goal);
  }
 }
 void OrbitBuild(){
  int offset=innerArc==null?0:innerArc.Goal;
  bar.Background=null;bar.BorderThickness=bar.Padding=new Thickness(0);
  sky=new Canvas{Width=350,Height=600};
  bar.Child=sky;
  innerArc=new ArcList(this,root,false);
  innerArc.Shift(offset,false);
  sky.Children.Add(innerArc);
  var stack=new StackPanel();
  var grip=new Border{Height=34,Background=Brushes.Transparent,Child=new Image{Source=Symbol(pin?"pin":"cube"),Width=23,Height=23}};
  MakeGrip(grip,true);stack.Children.Add(grip);
  orbitTitle=Text("星轨",11,Accent);orbitTitle.Height=22;stack.Children.Add(orbitTitle);
  var plus=new Border{Height=30,Cursor=Cursors.Hand,Background=Brushes.Transparent,ToolTip="新建分组",Child=new Image{Source=Symbol("plus"),Width=19,Height=19}};
  plus.MouseLeftButtonUp+=(s,e)=>GroupName(null);stack.Children.Add(plus);
  hub=Box(stack,20);Skin(hub,false,true);hub.Width=76;
  sky.Children.Add(hub);Canvas.SetLeft(hub,dockLeft?20:254);Canvas.SetTop(hub,250);
  mirror=dockLeft;
  var scale=Math.Min(1,Height/600);
  sky.LayoutTransform=new ScaleTransform(scale,scale);
  bar.ContextMenu=Menu(null);handle.ContextMenu=Menu(null);
 }
 // Sample the current animation before replacing it so reversing direction stays continuous.
 static void Fade(UIElement layer,double target,int ms,Action done=null){
  double start=layer.Opacity;
  layer.BeginAnimation(OpacityProperty,null);
  layer.Opacity=target;
  if(!SystemParameters.ClientAreaAnimation||Math.Abs(start-target)<.005){
   if(done!=null)done();return;
  }
  var animation=new DoubleAnimation(start,target,TimeSpan.FromMilliseconds(ms)){
   EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop};
  if(done!=null)animation.Completed+=(s,e)=>done();
  layer.BeginAnimation(OpacityProperty,animation);
 }
 void RetireArc(){
  var old=outerArc;
  if(old==null)return;
  var host=sky;
  outerArc=null;
  old.IsHitTestVisible=false;
  Fade(old,0,175,()=>host.Children.Remove(old));
 }
 void OrbitExpand(XElement group){
  RetireArc();
  innerArc.SelectGroup(group);
  outerArc=new ArcList(this,group,true){Opacity=0};
  sky.Children.Add(outerArc);
  orbitTitle.Text=NameOf(group)+" · "+group.Elements().Count();
  Fade(outerArc,1,210);
 }
 void OrbitClose(){
  if(outerArc!=null){RetireArc();innerArc.SelectGroup(null);}
  if(orbitTitle!=null)orbitTitle.Text="星轨";
 }
 bool folding;
 void FoldAway(){
  if(folding)return;
  folding=true;pending=null;away=0;
  var layer=sky;
  layer.IsHitTestVisible=false;
  Fade(layer,0,185,()=>{
   if(folding&&sky==layer)Collapse();
  });
 }
 void ResetFold(){
  folding=false;
  if(sky==null)return;
  sky.BeginAnimation(OpacityProperty,null);
  sky.Opacity=1;sky.IsHitTestVisible=true;
 }
}
