using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Plano2027.Core;

namespace Plano2027.App;

public partial class MainWindow
{
    private static readonly string[] DefaultRadarPillars=["Saúde","Estudos","Trabalho","Finanças","Relações","Casa","Lazer"];

    private List<string> RadarPillars(IEnumerable<string> pins) =>
        DefaultRadarPillars.Concat(journal!.Areas()).Concat(journal.Garden().Select(p=>p.Pillar)).Concat(pins)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private void DrawRadar()
    {
        var values=journal!.PillarRatings();
        var labels=RadarPillars(values.Keys);
        var board=new Canvas{Width=352,Height=269};
        double cx=176,cy=135,r=92;
        Point At(int i,double radius)
        {
            double angle=-Math.PI/2+i*Math.PI*2/labels.Count;
            return new(cx+Math.Cos(angle)*radius,cy+Math.Sin(angle)*radius);
        }
        void Line(Point a,Point b,string hue,double thick)
        {
            board.Children.Add(new Line{X1=a.X,Y1=a.Y,X2=b.X,Y2=b.Y,Stroke=Brush(hue),StrokeThickness=thick});
        }
        void Words(string text,double x,double y,double width,double size,string color,bool bold,TextAlignment align)
        {
            var label=Label(text,size,color,bold,new(0));
            label.TextAlignment=align;label.Width=width;label.TextTrimming=TextTrimming.CharacterEllipsis;label.TextWrapping=TextWrapping.NoWrap;
            Canvas.SetLeft(label,x);Canvas.SetTop(label,y);board.Children.Add(label);
        }
        foreach(int tick in new[]{3,5,8,10})
        {
            double rr=r*(tick-1)/9;
            var ring=new Ellipse{Width=rr*2,Height=rr*2,Stroke=Brush("#D9E1D5"),StrokeThickness=1};
            Canvas.SetLeft(ring,cx-rr);Canvas.SetTop(ring,cy-rr);board.Children.Add(ring);
        }
        var points=new Dictionary<int,Point>();
        for(int i=0;i<labels.Count;i++)
        {
            Line(new(cx,cy),At(i,r),"#D1DBCE",1);
            if(values.TryGetValue(labels[i],out int v)) points[i]=At(i,Math.Max(3,r*(v-1)/9));
        }
        if(points.Count==labels.Count) board.Children.Add(new Polygon{Points=new PointCollection(Enumerable.Range(0,labels.Count).Select(i=>points[i])),
            Fill=Brush("#44699767"),Stroke=Brush("#3F6B49"),StrokeThickness=2.4,StrokeLineJoin=PenLineJoin.Round});
        else for(int i=0;i<labels.Count;i++)
        {
            if(points.TryGetValue(i,out var a) && points.TryGetValue((i+1)%labels.Count,out var b)) Line(a,b,"#3F6B49",2.4);
        }
        foreach(var pos in points.Values)
        {
            var dot=new Ellipse{Width=7,Height=7,Fill=Brush("#3F6B49"),Stroke=Brush("#FFFDF9"),StrokeThickness=1};
            Canvas.SetLeft(dot,pos.X-3.5);Canvas.SetTop(dot,pos.Y-3.5);board.Children.Add(dot);
        }
        bool compact=labels.Count>9;
        var detail=new List<string>();
        for(int i=0;i<labels.Count;i++)
        {
            var pos=At(i,r+19);
            string score=values.TryGetValue(labels[i],out int n)? n.ToString(PtBr):"—";
            string display=compact?(i+1).ToString(PtBr):labels[i];
            Words(display,pos.X-56,pos.Y-10,112,11,"#284433",true,TextAlignment.Center);
            if(!compact) Words(score,pos.X-48,pos.Y+4,96,10,"#57735C",false,TextAlignment.Center);
            detail.Add(compact?$"{i+1}. {labels[i]}: {score}":$"{labels[i]}: {score}");
        }
        Words("1",cx-28,cy-7,18,9,"#657B68",false,TextAlignment.Right);
        Words("10",cx+12,cy-r+4,26,9,"#657B68",false,TextAlignment.Left);
        AutomationProperties.SetName(board,"Radar de pilares, escala 1 a 10. "+string.Join("; ",detail));
        PillarRadar.Child=board;
        PillarRadar.ToolTip=string.Join("\n",detail);
        RadarLegend.Text=compact?string.Join("   ·   ",detail):"";
        RadarLegend.Visibility=compact?Visibility.Visible:Visibility.Collapsed;
        RadarHint.Text=values.Count==0 ? "Sem notas ainda. Preencha só os pilares que quiser." :
            $"{values.Count} de {labels.Count} pilares avaliados.";
    }

    private void RatePillars_Click(object sender,RoutedEventArgs e) => Run(()=>{
        var values=journal!.PillarRatings();
        var fields=new StackPanel{Margin=new Thickness(22)};
        fields.Children.Add(Label("Como cada pilar está para você?",21,"#263E2F",true,new(0,0,0,5),"Georgia"));
        fields.Children.Add(Label("Use notas de 1 a 10. Em branco significa sem nota.",13,"#526A52",false,new(0,0,0,12)));
        var inputs=new Dictionary<string,TextBox>();
        var list=new StackPanel();
        foreach(string name in RadarPillars(values.Keys))
        {
            var row=new DockPanel{Margin=new Thickness(0,0,0,7)};
            var box=new TextBox{Width=65,MaxLength=3,Text=values.TryGetValue(name,out int value)?value.ToString(PtBr):""};
            AutomationProperties.SetName(box,$"Nota de {name}");
            DockPanel.SetDock(box,Dock.Right); row.Children.Add(box);
            row.Children.Add(Label(name,14,"#263E2F",false,new(0,3,8,0))); list.Children.Add(row); inputs.Add(name,box);
        }
        fields.Children.Add(new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=350});
        var save=new Button{Content="Salvar notas",Style=(Style)FindResource("Primary"),IsDefault=true,
            HorizontalAlignment=HorizontalAlignment.Left,Margin=new(0,10,0,0)};
        fields.Children.Add(save);
        var dialog=GardenDialog("Radar dos pilares",fields);
        save.Click+=(_,_)=>Run(()=>{
            var result=new Dictionary<string,int?>();
            foreach(var (name,box) in inputs)
            {
                string raw=box.Text.Trim();
                if(raw==""){result.Add(name,null);continue;}
                if(!int.TryParse(raw,NumberStyles.None,PtBr,out int n) || n is <1 or >10)
                    throw new ArgumentException($"Use uma nota de 1 a 10 para {name}.");
                result.Add(name,n);
            }
            journal.SavePillarRatings(result); dialog.DialogResult=true;
        });
        if(dialog.ShowDialog()==true) DrawRadar();
    });
}
