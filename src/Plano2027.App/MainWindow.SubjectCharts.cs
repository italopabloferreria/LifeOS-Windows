using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Plano2027.Core;

namespace Plano2027.App;

public partial class MainWindow
{
    private int studyTab;
    private int blockSelection;
    private void Tab_Click(object sender,RoutedEventArgs e)=>Run(()=>ShowStudyTab(int.Parse((string)((Button)sender).Tag)));
    private void GoCharts_Click(object sender,RoutedEventArgs e)=>Run(()=>{
        SetNavigation(StudiesNav);
        studyTab=3;
        RefreshStudies();
        StudiesScroll.ScrollToTop();
    });
    private void QuickFocus_Click(object sender,RoutedEventArgs e)=>Run(()=>ManualDialog(shownToday,pomodoroPdf?.SubjectId));
    private void ShowStudyTab(int tab)
    {
        studyTab=tab;
        ApplyTab();
        StudiesScroll.ScrollToTop();
    }

    private void ApplyTab()
    {
        Button[] buttons=[LearnTab,LibraryTab,RecapTab,ChartTab];
        FrameworkElement[] pages=[LearnView,LibraryView,ReviewView,ChartsView];
        for(int i=0;i<pages.Length;i++)
        {
            var selected=studyTab==i;
            pages[i].Visibility=selected?Visibility.Visible:Visibility.Collapsed;
            buttons[i].BorderBrush=selected?Brush("#27644D"):Brush("#00FFFFFF");
            buttons[i].FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
            buttons[i].Foreground=Brush(selected?"#204E3D":"#52695D");
        }
        int due=library.Count(x=>x.Next<=shownToday);
        RecapTab.Content=due>0?$"Revisões  ·  {due}":"Revisões";
        switch(studyTab)
        {
            case 0: DrawPlan(); DrawLearnSummary(); break;
            case 1: RenderLibrary(); break;
            case 2: RenderSpacedReviews(); break;
            case 3: DrawSubjectBars(); break;
        }
    }

    private Button MetricTile(string caption,string value,string detail,string fill,Action? open=null)
    {
        var body=new StackPanel{Margin=new(14,12,12,12)};
        var heading=new DockPanel();
        if(open!=null)
        {
            var arrow=Label("→",15,"#44735A",false,Zero);
            DockPanel.SetDock(arrow,Dock.Right);
            heading.Children.Add(arrow);
        }
        heading.Children.Add(Label(caption,13,"#425D50",true,Zero));
        body.Children.Add(heading);
        body.Children.Add(Label(value,24,"#214735",false,new(0,4,0,3),"Georgia"));
        body.Children.Add(Label(detail,12,"#56685F",false,Zero));
        var button=Tile($"{caption} · {value} · {detail}",body,()=>open?.Invoke(),fill,fill);
        button.Margin=new(0,0,7,0);
        button.VerticalContentAlignment=VerticalAlignment.Top;
        if(open==null){button.IsHitTestVisible=false;button.Focusable=false;button.ToolTip=null;}
        return button;
    }

    private void DrawLearnSummary()
    {
        var stats=journal!.ReadRhythm();
        int minutes=stats.Activity.Where(x=>x.Day==shownToday).Sum(x=>x.Minutes);
        int due=library.Count(x=>x.Next<=shownToday);
        var streak=stats.Streak(shownToday);
        LearnSummary.Children.Clear();
        LearnSummary.Children.Add(MetricTile("Foco de hoje",TimeLabel(minutes),
            LowMode.IsChecked==true?"25 min ou 10 questões":"Todas as matérias","#E9F0E9",()=>GoCharts_Click(this,new())));
        LearnSummary.Children.Add(MetricTile("Revisões de hoje",due.ToString(),due==0?"Tudo em dia":"Relembrar e avaliar","#F6ECE4",()=>ShowStudyTab(2)));
        LearnSummary.Children.Add(MetricTile("Sequência",streak.Current==1?"1 dia":$"{streak.Current} dias","Ver humor e calendário","#F3F0E4",()=>Rhythm_Click(this,new())));
    }

    private void Chart_Changed(object sender, SelectionChangedEventArgs e)
    {
        if(!loadingStudyCollections && studyTab==3 && IsLoaded) Run(DrawSubjectBars);
    }

    private void DrawSubjectBars()
    {
        int metric=Math.Max(0,ChartMetric.SelectedIndex);
        bool snapshot=metric is 0 or 4;
        ChartPeriod.Visibility=snapshot?Visibility.Collapsed:Visibility.Visible;
        var from=snapshot?DateOnly.MinValue:ChartPeriod.SelectedIndex switch{1=>shownToday.AddDays(-6),2=>shownToday.AddDays(-29),_=>DateOnly.MinValue};
        string? course=ChartCourse.SelectedIndex>0?ChartCourse.SelectedItem as string:null;
        var subjects=journal!.ReadRhythm().BySubject(library,from,shownToday,course);
        var read=subjects.Sum(x=>x.Pages);
        var total=subjects.Sum(x=>x.Total);
        var attempts=subjects.Sum(x=>x.Attempts);
        var hits=subjects.Sum(x=>x.Hits);
        var time=subjects.Sum(x=>x.Minutes);
        var period=from==DateOnly.MinValue?"Todo o período":$"{from:dd/MM} a {shownToday:dd/MM}";
        ChartSummary.Children.Clear();
        var relevant=library.Where(x=>course==null||x.Courses.Contains(course)).ToList();
        var pdf=(relevant.FirstOrDefault(x=>x.Pdf.Id==pomodoroPdf?.Id)??relevant.FirstOrDefault(x=>!x.Pdf.Completed))?.Pdf;
        var tile=MetricTile("PDF em foco",pdf?.PagesLabel??"—",pdf?.Title??"Escolha um PDF","#E6EFE5");
        tile.ToolTip=$"Coleção: {read:N0} de {total:N0} páginas conhecidas";tile.IsHitTestVisible=true;
        ChartSummary.Children.Add(tile);
        ChartSummary.Children.Add(MetricTile("Foco por matéria",TimeLabel(time),period,"#F3EFE3"));
        ChartSummary.Children.Add(MetricTile("Acertos",attempts>0?$"{hits*100.0/attempts:0.#}%":"—",attempts>0?$"{hits} de {attempts} questões":"Sem questões registradas","#F7EAE2"));
        int Value(SubjectBar bar)=>metric switch {0=>bar.ReadPercent,1=>bar.Minutes,2=>bar.Accuracy,3=>bar.Reviews,_=>bar.Total-bar.Pages};
        int max=metric is 0 or 2?100:Math.Max(1,subjects.Select(Value).DefaultIfEmpty().Max());
        ChartHeading.Text=metric switch {0=>"Avanço de leitura",1=>"Tempo de estudo",2=>"Desempenho nas questões",3=>"Revisões realizadas",_=>"Páginas que faltam"};
        ChartLegend.Text=metric switch {
            0=>"Páginas lidas sobre o total conhecido. Clique na matéria para abrir seus PDFs.",
            1=>course==null?"Minutos por matéria, sem foco livre. As barras comparam com o maior tempo.":"Somente foco com PDF deste curso. O tempo manual sem PDF aparece em Todos os cursos.",
            2=>"Acertos sobre tentativas. Um traço indica que ainda não há respostas.",
            3=>"Revisões por PDF e dia. A contagem de pendências é de hoje.",
            _=>"Carga restante pelo total de páginas conhecido. Clique na matéria para abrir os materiais."
        };
        SubjectBars.Children.Clear();
        var colors=new[]{"#518469","#487974","#B98354","#867796","#718B5F","#9E6454"};
        int index=0;
        foreach(var bar in subjects.OrderByDescending(Value).ThenByDescending(x=>x.Total).ThenBy(x=>x.Name))
        {
            int value=Value(bar);
            var line=new Grid{Margin=new(5,9,5,9)};
            line.ColumnDefinitions.Add(new(){Width=new GridLength(1.2,GridUnitType.Star)});
            line.ColumnDefinitions.Add(new(){Width=new GridLength(1.55,GridUnitType.Star)});
            line.ColumnDefinitions.Add(new(){Width=new GridLength(152)});
            var caption=Label(bar.Name,14,"#223D32",true,new(0,0,12,0));
            caption.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(caption);
            double ratio=Math.Clamp((double)value/max,0,1);
            var columns=new Grid();
            columns.ColumnDefinitions.Add(new(){Width=new GridLength(ratio,GridUnitType.Star)});
            columns.ColumnDefinitions.Add(new(){Width=new GridLength(1-ratio,GridUnitType.Star)});
            if(value>0) columns.Children.Add(new Border{CornerRadius=new(5),Background=Brush(colors[index%colors.Length])});
            var track=new Border{Child=columns,Background=Brush("#E9EEE8"),Height=11,CornerRadius=new(5),VerticalAlignment=VerticalAlignment.Center};
            Grid.SetColumn(track,1);line.Children.Add(track);
            string text=metric switch {
                0=>bar.Total>0?$"{value}%":"Total desconhecido",
                1=>TimeLabel(value),
                2=>bar.Attempts==0?"—":$"{bar.Hits}/{bar.Attempts} • {value}%",
                3=>$"{bar.Reviews} • {bar.Pending} a fazer",
                _=>bar.Total>0?$"{value:N0} págs.":"Total desconhecido"
            };
            var info=Label(text,13,"#395944",true,Zero);info.TextAlignment=TextAlignment.Right;info.VerticalAlignment=VerticalAlignment.Center;
            Grid.SetColumn(info,2);line.Children.Add(info);
            SubjectBars.Children.Add(Tile($"{bar.Name} · {text} · Abrir biblioteca",line,()=>FilterSubject(bar.Name,course),index++%2==0?"#F7F9F5":"#FFFFFF"));
        }
    }

    private void FilterSubject(string name,string? course)
    {
        loadingStudyCollections=true;
        try
        {
            StudyQuery.Clear();StatusPicker.SelectedIndex=0;
            CoursePicker.SelectedItem=course??"Todos os cursos";SubjectPicker.SelectedItem=name;libraryPage=0;
        }
        finally {loadingStudyCollections=false;}
        ShowStudyTab(1);
    }
}
