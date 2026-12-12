using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Plano2027.App;

public partial class MainWindow
{
    private string TourMarker=>Path.Combine(configDir,"tutorial.v1.done");
    private int tourIndex;
    private bool replayTour;
    private FrameworkElement? target;
    private Rect lastSpot;
    private (string Title,string Body,Func<FrameworkElement> Find)[] tour=[];
    private void ReplayTour_Click(object sender,RoutedEventArgs e)=>ShowTour(true);
    private void ShowTour(bool replay=false)
    {
        if(!IsLoaded){Loaded+=(_,_)=>ShowTour(replay);return;}
        replayTour=replay;
        tour=[
            ("Sua primeira tarefa","Escreva aqui e use Enter para salvar. A hora é opcional. Neste guia, clique na área iluminada ou em Próximo para continuar sem criar nada.",
                ()=>{Dashboard_Click(this,new());return QuickTitle;}),
            ("Seu diário rápido","É aqui que você registra uma ideia. O texto é salvo automaticamente no dia de hoje.",
                ()=>{Dashboard_Click(this,new());return QuickNote;}),
            ("Abra o Calendário","Clique no Calendário destacado para ver onde acessar os outros dias.",
                ()=>{Dashboard_Click(this,new());return WeekNav;}),
            ("Um dia, uma página","Clique na data em destaque para abrir sua lista. Fora do guia, escolha qualquer dia do mês.",
                ()=>{calendarView=2;selectedDate=null;Week_Click(this,new());return CalendarCells.Children.OfType<Button>().First(b=>Equals(b.Tag,shownToday));}),
            ("Planeje esta data","Neste campo você adiciona tarefas ao dia escolhido. A anotação e os estudos ficam na mesma página.",
                ()=>{SetNavigation(WeekNav);SelectCalendarDay(shownToday);return DateTask;}),
            ("Sua biblioteca","Em Estudos, a primeira pasta traz seus PDFs locais. Se já tem uma coleção, use a Biblioteca para escolher o material e iniciar o foco.",
                ()=>{Studies_Click(this,new());return StudiesEmpty.Visibility==Visibility.Visible?PickCourse:LibraryTab;}),
            ("Como você está?","Em Trackers, toque na carinha que melhor representa o seu dia. Ela também colore o mapa anual. Aqui no guia, o clique só avança.",
                ()=>{Rhythm_Click(this,new());return MoodOptions;}),
            ("Ano em pixels","Este botão abre o seu ano sem tirar as carinhas do lugar. Clique nele para conhecer o mapa.",
                ()=>{Rhythm_Click(this,new());return YearToggle;}),
            ("Uma cor para cada dia","Cada coluna é um mês. Selecione o dia e depois uma emoção na legenda. Você pode corrigir o registro quando quiser.",
                ()=>{Rhythm_Click(this,new());showYear=true;RefreshRhythm();return YearPixels;}),
            ("Projetos e prazos","Em Assistente, cadastre o projeto, o prazo final e a próxima ação. Essa lista funciona sem IA.",
                ()=>{Assistant_Click(this,new());return AddProject;}),
            ("IA só se você quiser","Em Configurações, escolha o provedor e valide a conexão. No Assistente, você confere a prévia antes de enviar. O guia não faz consultas.",
                ()=>{ConfigureAi_Click(this,new());return AiProvider;}),
            ("Guarde uma cópia","Em Meus dados, use este botão para criar um backup. Para rever o guia: Configurações → Rever tutorial.",
                ()=>{Data_Click(this,new());return CreateBackup;})
        ];
        TourProgress.Maximum=tour.Length;
        NotebookWorkspace.IsHitTestVisible=false;
        TourLayer.Visibility=Visibility.Visible;
        TourLayer.LayoutUpdated+=Reposition;
        RenderTour(0);
    }
    private void RenderTour(int page)
    {
        tourIndex=page;target=null;lastSpot=Rect.Empty;
        var item=tour[page];
        TourStep.Text=$"LifeOS   ·   {page+1} de {tour.Length}";
        TourProgress.Value=page+1;
        TourTitle.Text=item.Title;TourBody.Text=item.Body;
        TourBack.Visibility=page==0?Visibility.Hidden:Visibility.Visible;
        bool last=page==tour.Length-1;
        TourNext.Content=last?(replayTour?"Concluir":"Começar"):"Próximo";
        TourSkip.Content=replayTour?"Fechar":"Pular guia";
        AutomationProperties.SetHelpText(TourNext,$"{TourStep.Text}. {item.Title}. {item.Body}");
        AutomationProperties.SetName(TourSpot,item.Title+" · avançar");
        var next=item.Find();
        UpdateLayout();
        next.BringIntoView();UpdateLayout();
        target=next;TourNext.Focus();Reposition(null,EventArgs.Empty);
    }
    private void TourResize(object sender,SizeChangedEventArgs e){lastSpot=Rect.Empty;}
    private void Reposition(object? sender,EventArgs args)
    {
        if(target==null || !target.IsVisible || !TourLayer.IsVisible || TourTip.ActualHeight<1)return;
        double w=TourLayer.ActualWidth,h=TourLayer.ActualHeight;
        var area=new Rect(0,0,w,h);
        var r=target.TransformToVisual(TourLayer).TransformBounds(new Rect(target.RenderSize));
        r.Inflate(6,6);r.Intersect(area);
        if(r.IsEmpty||r==lastSpot)return;
        lastSpot=r;
        TourMask.Data=new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(area),new RectangleGeometry(r,10,10));
        TourSpot.Width=r.Width;TourSpot.Height=r.Height;
        Canvas.SetLeft(TourSpot,r.Left);Canvas.SetTop(TourSpot,r.Top);
        double bw=TourTip.ActualWidth,bh=TourTip.ActualHeight,x,y;
        double cx=r.Left+r.Width/2, cy=r.Top+r.Height/2;
        double Clamp(double val,double max)=>Math.Clamp(val,12,Math.Max(12,max-12));
        Point a,b,c;
        if(w-r.Right>bw+32 || r.Left>bw+32){
            bool right=w-r.Right>bw+32;
            x=right?r.Right+18:r.Left-bw-18;y=Clamp(cy-bh/2,h-bh);
            double edge=right?x:x+bw;double mid=Math.Clamp(cy,y+23,y+bh-23);
            a=new(edge,mid-9);b=new(edge+(right?-12:12),mid);c=new(edge,mid+9);
        }else{
            bool below=h-r.Bottom>=r.Top;
            x=Clamp(cx-bw/2,w-bw);y=Clamp(below?r.Bottom+18:r.Top-bh-18,h-bh);
            double edge=below?y:y+bh;double mid=Math.Clamp(cx,x+23,x+bw-23);
            a=new(mid-9,edge);b=new(mid,edge+(below?-12:12));c=new(mid+9,edge);
        }
        Canvas.SetLeft(TourTip,x);Canvas.SetTop(TourTip,y);
        var arrow=new StreamGeometry();
        using(var g=arrow.Open()){g.BeginFigure(a,true,true);g.LineTo(b,true,false);g.LineTo(c,true,false);}
        TourArrow.Data=arrow;
    }
    private void TourNext_Click(object sender,RoutedEventArgs e)
    {
        if(tourIndex+1<tour.Length)RenderTour(tourIndex+1);else CloseTour();
    }
    private void TourBack_Click(object sender,RoutedEventArgs e){if(tourIndex>0)RenderTour(tourIndex-1);}
    private void TourSkip_Click(object sender,RoutedEventArgs e)=>CloseTour();
    private void CloseTour()
    {
        TourLayer.LayoutUpdated-=Reposition;target=null;
        TourLayer.Visibility=Visibility.Collapsed;NotebookWorkspace.IsHitTestVisible=true;
        showYear=false;calendarView=2;selectedDate=null;AiSettings.IsExpanded=false;
        if(replayTour){Settings_Click(this,new());ReplayTour.Focus();}
        else{Dashboard_Click(this,new());QuickTitle.Focus();}
        try{if(!File.Exists(TourMarker))File.WriteAllText(TourMarker,"1");}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){Notify("O guia poderá aparecer novamente.");}
    }
}
