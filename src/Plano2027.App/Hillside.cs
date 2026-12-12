using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Plano2027.App;

/// <summary>Vinheta do caderno, desenhada localmente. O lado esquerdo fica livre para o texto.</summary>
internal static class Hillside
{
    private static SolidColorBrush Ink(string hex) => new((Color)ColorConverter.ConvertFromString(hex)!);
    private static LinearGradientBrush Wash(string top, string bottom) =>
        new(Ink(top).Color, Ink(bottom).Color, new Point(0,0),new Point(0,1));

    public static Brush Create(double widthScale = 1)
    {
        var visual = new DrawingVisual();
        var random = new Random(8173);
        using (var dc = visual.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(new Rect(0,0,1000,184)));
            dc.DrawRectangle(Wash("#DFEBDC","#FBF2D8"), null, new Rect(0,0,1000,184));
            void Shape(string color,string path) => dc.DrawGeometry(Ink(color), null, Geometry.Parse(path));
            void Stroke(string color, double width, string path) =>
                dc.DrawGeometry(null,new Pen(Ink(color),width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},Geometry.Parse(path));
            void Sun(double r,string color) => dc.DrawEllipse(Ink(color),null,new Point(737,58),r / Math.Sqrt(widthScale),r * Math.Sqrt(widthScale));
            Sun(66,"#23FFF9D8"); Sun(50,"#47FFF4C9"); Sun(32,"#F6CB86"); Sun(30,"#F9D08A");
            Shape("#87FFF8E6","M440 45 Q500 42 516 40 C535 32 552 36 564 39 Q600 37 637 45 Z M693 63 Q720 59 745 61 Q772 54 796 60 L849 63 Z M828 23 Q859 20 876 21 C902 14 918 20 942 23Z");
            Shape("#C5D4BD","M300 109 Q427 50 480 68 T567 69 L625 46 L654 55 L673 53 L725 83 L787 63 L811 65 L878 27 L904 38 L926 31 L1000 48 V184 H300Z");
            Shape("#A5BFAC","M310 124 L414 81 L441 79 L512 48 L542 55 L563 51 L626 73 L671 68 L719 90 L756 85 L850 53 L869 59 L934 36 L980 25 L1000 37 V184 H310Z");
            Shape("#BCD0B8","M545 94 L624 62 L674 85 L735 97 L796 78 L847 66 L880 76 L1000 44 V184 H545 Z");
            Shape("#89AB98","M300 125 C436 115 480 56 533 68 C590 79 642 97 703 104 L746 110 Q830 54 885 68 Q935 38 1000 54 V184 H300Z");
            // Grupos de pinheiros: proporções e galhos irregulares, sem imagens externas.
            void Fir(double x, double y, double h, string color)
            {
                var brush=Ink(color);
                double lean=(random.NextDouble()-.5)*h*.05;
                dc.DrawLine(new Pen(brush,Math.Max(.45,h*.019)),new Point(x,y),new Point(x+lean,y-h));
                var foliage=new StreamGeometry();
                using (var g=foliage.Open())
                {
                    g.BeginFigure(new Point(x+lean,y-h),true,true);
                    int count=h<24 ? 5:13;
                    for (int dir=1;dir>=-1;dir-=2)
                    {
                        for(int j=0;j<count;j++)
                        {
                            int k=dir>0 ? j:count-j-1;
                            double t=(k+1d)/count, dy=y-h*(1-.85*t);
                            double w=dir*h*(.019+.129*t)*(.7+.45*random.NextDouble());
                            double center=x+lean*(1-t);
                            var point=new Point(center+w,dy);
                            var inner=new Point(center+w*.43,dy-h*.018);
                            if(dir>0) { g.LineTo(point,true,true); g.LineTo(inner,true,true); }
                            else { g.LineTo(inner,true,true); g.LineTo(point,true,true); }
                        }
                    }
                }
                dc.DrawGeometry(brush,null,foliage);
            }
            void Grove(double x1,double x2,Func<double,double> ground,double height,string color)
            {
                for(double x=x1;x<x2;x+=height*(.07+.18*random.NextDouble()))
                    Fir(x,ground(x),height*(.29+.76*random.NextDouble()),color);
            }
            Shape("#709785","M380 110 Q489 77 522 85 Q597 88 666 106 L771 111 Q864 74 937 67 L1000 63 V184 H380Z");
            Grove(537,680,x=>91+(x-537)*.14,11,"#709785");
            Grove(789,1000,x=>106-(x-789)*.2,17,"#638C79");
            dc.DrawRectangle(Wash("#D4DFCD","#86B3A5"),null,new Rect(300,108,700,80));
            Shape("#ECEDD6","M542 108 H888 L816 110 L705 111 L608 110Z");
            Shape("#B2C6AC","M482 105 Q591 109 653 115 L792 117 Q845 111 1000 109 V121 L805 132 L761 131 L665 124 L482 134Z");
            Shape("#739781","M778 114 L833 106 L892 87 L1000 80 V127 L899 125 L854 117Z");
            Shape("#F2E8BC","M701 109 L767 109 L741 111 L756 112 L717 114 L725 111Z M704 120 L753 119 L739 122Z");
            for(int i=0;i<85;i++)
            {
                double y=110+random.NextDouble()*66, x=582+random.NextDouble()*359;
                bool lit=Math.Abs(x-737)<20+(y-110)*.54;
                dc.DrawLine(new Pen(Ink(lit ? "#D5FFEDBB":"#7692B6A7"),.45+random.NextDouble()*.9),
                    new Point(x,y),new Point(x+random.NextDouble()*25+3,y));
            }
            Shape("#62917D","M383 112 Q531 95 574 109 Q619 122 684 129 L637 132 L430 146Z");
            Grove(470,639,x=>104+Math.Pow((x-490)/150,2)*24,18,"#62917D");
            Shape("#477865","M510 125 Q567 114 621 133 Q663 142 691 141 L717 147 L493 157Z");
            Grove(531,675,x=>125+(x-531)*.15,25,"#477865");
            Shape("#4D7861","M771 141 Q819 131 846 117 Q895 94 1000 74 V184 H898 Q889 139 771 141Z");
            Grove(805,1011,x=>140-(x-805)*.265,32,"#4D7861");
            // Um pequeno refúgio na margem e reflexos na água.
            Shape("#F4DCAE","M820 119 V107 L830 99 L839 107 V119Z");
            Shape("#BC8359","M839 107 H860 V119 H839Z");
            Shape("#764938","M816 109 L829 96 H851 L864 109 H839 L829 99 L820 109Z");
            Shape("#425F50","M826 119 V111 H831 V119Z M844 111 H848 V115 H844Z M853 111 H857 V115 H853Z M845 96 V92 H849 V96Z");
            Shape("#B8BC80","M794 120 Q841 115 883 120 L891 126 L802 124 L776 125Z");
            Shape("#365E50","M782 124 Q843 121 874 123 L926 112 L1000 112 V146 L887 139 L820 127Z");
            Grove(860,974,x=>126-(x-860)*.14,49,"#325F50");
            Shape("#59846A","M350 162 Q527 129 572 141 Q644 164 680 165 L720 184 H350Z");
            Grove(468,619,x=>142+(x-468)*.12,34,"#59846A");
            Shape("#285645","M785 184 Q845 157 898 150 Q952 143 1000 107 V184Z");
            foreach (var (x,y,h) in new[]{(882,159,74),(902,156,94),(925,159,78),(947,149,131),(975,146,105),(996,132,139)})
                Fir(x,y,h,"#234F42");
            Shape("#1C453A","M818 184 Q862 173 904 161 Q950 158 1000 130 V184Z");
            Grove(913,1010,x=>169-(x-920)*.21,67,"#1C453A");
            Shape("#38634F","M382 184 Q465 144 526 149 Q554 147 586 158 Q620 172 678 184Z");
            Grove(507,615,x=>153+(x-507)*.17,42,"#38634F");
            Fir(555,163,70,"#38634F"); Fir(576,168,53,"#38634F");
            for(int i=0;i<96;i++)
            {
                double x=836+random.NextDouble()*166,y=188-(x-836)*.25+random.NextDouble()*14;
                double h=4+random.NextDouble()*16;
                var tip=new Point(x+(random.NextDouble()-.5)*11,y-h);
                dc.DrawLine(new Pen(Ink("#8A8AA46C"),.85),new Point(x,y),tip);
                if(i%3==0) dc.DrawEllipse(Ink(i%2==0?"#D7A668":"#CED293"),null,tip,1.8,1.45);
            }
            Stroke("#3C5C50",1.5,"M628 31 Q634 30 639 36 Q640 31 647 29 M656 22 Q660 22 663 26 Q665 22 670 21 M676 39 Q681 38 684 42 Q686 38 691 38");
            var mist = new LinearGradientBrush();
            mist.StartPoint = new Point(0,0); mist.EndPoint = new Point(1,0);
            foreach (var (at,c) in new[]{(0d,"#E4EEDF"),(.31,"#E4EEDF"),(.45,"#F5E4EEDF"),(.56,"#8BE4EEDF"),(.66,"#00E4EEDF")})
                mist.GradientStops.Add(new GradientStop(Ink(c).Color,at));
            dc.DrawRectangle(mist,null,new Rect(0,0,1000,184));
            dc.Pop();
        }
        // Rasterizar uma vez a 2x evita redesenhar centenas de detalhes ao redimensionar.
        var bitmap = new RenderTargetBitmap(2000,368,192,192,PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        var brush = new ImageBrush(bitmap){Stretch=Stretch.Fill};
        brush.Freeze();
        return brush;
    }
}
