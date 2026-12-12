using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Diagnostics;

namespace Plano2027.App;

// Três planos estáticos a 2x. Só há quadros de animação durante uma rajada.
public sealed class LivingTree : FrameworkElement
{
    private readonly DispatcherTimer pulse=new(DispatcherPriority.Background);
    private readonly Stopwatch elapsed=new();
    private static readonly Rect Frame=new(0,0,480,300);
    private static readonly Geometry Leaf=Geometry.Parse("M-9,0 Q-3,-8 9,0 Q1,8 -9,0Z");
    private BitmapSource[]? art;
    private Brush[] colors=[];
    private bool allowed,leaves;
    private int strength;
    private double progress;
    private string? tone;
    public LivingTree()
    {
        IsHitTestVisible=false;ClipToBounds=true;
        pulse.Tick+=(_,_)=>{
            if(!elapsed.IsRunning){Gust();return;}
            progress=elapsed.Elapsed.TotalSeconds/6.4;
            if(progress>=1){StopWind();Schedule();}
            InvalidateVisual();
        };
        IsVisibleChanged+=(_,_)=>Schedule();
        Unloaded+=(_,_)=>StopWind();
    }
    private void StopWind(){pulse.Stop();elapsed.Reset();progress=0;InvalidateVisual();}
    private void Schedule()
    {
        StopWind();
        if(!allowed || !IsVisible || strength==0)return;
        pulse.Interval=TimeSpan.FromSeconds(Random.Shared.Next(18,37));pulse.Start();
    }
    public void SetMotion(bool on,int level,bool falling)
    {
        allowed=on;strength=level;leaves=falling;Schedule();
    }
    public void Gust()
    {
        if(!allowed || !IsVisible || strength==0)return;
        pulse.Stop();elapsed.Restart();progress=.001;
        pulse.Interval=TimeSpan.FromMilliseconds(50);pulse.Start();InvalidateVisual();
    }
    public void Paint(string hex)
    {
        if(tone==hex)return;tone=hex;
        var baseColor=(Color)ColorConverter.ConvertFromString(hex);
        Brush Blend(string target,double amount)
        {
            var dest=(Color)ColorConverter.ConvertFromString(target);
            byte Mix(byte x,byte y)=>(byte)(x*(1-amount)+y*amount);
            var b=new SolidColorBrush(Color.FromRgb(Mix(baseColor.R,dest.R),Mix(baseColor.G,dest.G),Mix(baseColor.B,dest.B)));b.Freeze();return b;
        }
        colors=[Blend("#142F31",.37),Blend("#284937",.08),Blend("#DBECA7",.24),Blend("#E6F4BA",.43),Blend("#FFF3AC",.65),Blend("#E7AB57",.96)];
        var rng=new Random(197);
        BitmapSource Layer(Action<DrawingContext> draw)
        {
            var dv=new DrawingVisual();
            using(var d=dv.RenderOpen())draw(d);
            var bm=new RenderTargetBitmap(960,600,192,192,PixelFormats.Pbgra32);bm.Render(dv);bm.Freeze();return bm;
        }
        var wood=Blend("#544631",.72);
        var tree=Layer(d=>{
            d.PushOpacity(.35);
            d.DrawEllipse(Blend("#FFE299",.96),null,new(178,130),78,78);
            d.DrawGeometry(colors[3],null,Geometry.Parse("M0,278 Q70,255 160,265 C270,275 360,222 480,230 V300 H0Z"));
            d.Pop();
            d.DrawGeometry(colors[2],null,Geometry.Parse("M0,300 Q160,260 285,269 Q388,272 480,249 V300Z"));
            d.DrawGeometry(colors[1],null,Geometry.Parse("M145,300 Q321,253 480,279 V300Z"));
            d.DrawGeometry(wood,null,Geometry.Parse("M228,279 Q270,273 272,238 C274,204 231,192 233,150 Q241,180 264,187 Q284,199 279,165 L272,118 Q296,159 294,200 Q325,188 354,138 Q344,181 314,203 Q285,226 295,258 Q300,274 337,280 Q293,274 277,281 Q281,273 228,279Z"));
            d.DrawGeometry(Blend("#AF8054",.79),null,Geometry.Parse("M259,273 Q291,249 271,208 Q299,250 281,267 L285,276 Q282,270 259,273Z"));
            void Twig(Point start,double length,double angle,double width,int depth)
            {
                var end=start+new Vector(Math.Sin(angle)*length,-Math.Cos(angle)*length);
                var branch=new StreamGeometry();
                using(var g=branch.Open()){
                    g.BeginFigure(start,false,false);
                    g.QuadraticBezierTo(new((start.X+end.X)/2,(start.Y+end.Y)/2+length*.16),end,true,false);
                }
                d.DrawGeometry(null,new Pen(wood,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},branch);
                if(depth>0) foreach(int s in new[]{-1,1})Twig(end,length*.66,angle+s*(.25+rng.NextDouble()*.47),width*.62,depth-1);
            }
            Twig(new(279,211),76,-1.02,9,3);Twig(new(284,185),63,-.1,8,3);Twig(new(292,220),83,.99,9,3);
            for(int i=0;i<110;i++){
                double x=140+rng.NextDouble()*340,y=300-22*Math.Sin((x-140)/340*Math.PI*.8)+rng.NextDouble()*16;
                var top=new Point(x-5+rng.NextDouble()*12,y-5-rng.NextDouble()*15);
                d.DrawLine(new Pen(colors[i%4],1),new(x,y),top);
                if(i%4==0)d.DrawEllipse(colors[4+i%2],null,top,2.2,2.1);
            }
        });
        BitmapSource Crown(int level)=>Layer(d=>{
            (int x,int y,int w,int h)[] tufts=level==0?
             [(164,139,53,30),(221,135,70,37),(303,119,85,44),(387,146,68,35),(358,90,55,38),(204,94,54,28)]:
             [(191,115,56,25),(250,87,63,36),(310,67,63,34),(369,102,57,28),(420,134,34,28),(140,148,42,18),(271,137,39,20)];
            foreach(var (x,y,w,h) in tufts)
            {
                for(int i=0;i<60;i++)
                {
                    double a=rng.NextDouble()*6.28,r=Math.Sqrt(rng.NextDouble());
                    var at=new Point(x+w*r*Math.Cos(a),y+h*r*Math.Sin(a));
                    int shade=Math.Clamp(level+1+(int)((y-at.Y)*1.4/h)+rng.Next(-1,1),0,3);
                    d.DrawEllipse(colors[shade],null,at,7+rng.NextDouble()*14,5+rng.NextDouble()*10);
                }
                for(int i=0;i<170;i++)
                {
                    double a=rng.NextDouble()*6.28,r=Math.Sqrt(rng.NextDouble())*1.24;
                    var at=new Point(x+w*r*Math.Cos(a),y+h*r*Math.Sin(a));
                    int shade=Math.Clamp(level+1+(int)((y-at.Y)*1.5/h)+rng.Next(-1,2),0,4);
                    var m=Matrix.Identity;m.Scale(.35+rng.NextDouble()*.67,.35+rng.NextDouble()*.5);m.Rotate(rng.Next(-50,37));m.Translate(at.X,at.Y);
                    d.PushTransform(new MatrixTransform(m));d.DrawGeometry(colors[i%38==0?5:shade],null,Leaf);d.Pop();
                }
            }
        });
        art=[tree,Crown(0),Crown(1)];InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        if(art==null)return;
        double scale=Math.Min(ActualWidth/480,ActualHeight/300);
        dc.PushTransform(new TranslateTransform(ActualWidth-480*scale,ActualHeight-300*scale));
        dc.PushTransform(new ScaleTransform(scale,scale));
        dc.DrawImage(art[0],Frame);
        double t=progress, gust=Math.Sin(t*Math.PI)*(1.8+Math.Sin(4*Math.PI*t))*strength;
        for(int i=1;i<3;i++){
            dc.PushTransform(new RotateTransform(-gust*i*.45,282,216));dc.DrawImage(art[i],Frame);dc.Pop();
        }
        if(leaves && t>0)
        for(int i=0;i<2+strength*2;i++)
        {
            double f=(t-i*.048)/.73;
            if(f<=0||f>=1)continue;
            var m=Matrix.Identity;
            m.Scale(.85,.6+.32*Math.Cos(f*11+i));m.Rotate(300*f+60*i);
            m.Translate(150+i*44-112*f+15*Math.Sin(12*f+i),125+Math.Cos(i*2)*25+163*f);
            dc.PushOpacity(Math.Min(1,6*Math.Min(f,1-f)));dc.PushTransform(new MatrixTransform(m));
            dc.DrawGeometry(colors[i%2==0?5:2],null,Leaf);dc.Pop();dc.Pop();
        }
        dc.Pop();dc.Pop();
    }
}
