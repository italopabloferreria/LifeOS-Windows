using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Plano2027.Core;

namespace Plano2027.App;

public partial class MainWindow
{
    private List<Reading> library=[];
    private StudyPlan? studyPlan;
    private DateOnly? trackDate;
    private bool newChart=true;
    private int libraryPage;
    private const int PageSize=8;
    private static readonly string[] StatusFilters=["Todo o acervo","Ainda não vi","Em andamento","Concluídos","Já estudei",
        "Sem 1ª revisão","Revisão pendente","Já revisei","Com erros","Conferir versões","Comuns","Específicas","Bônus"];

    private void StudyShortcut_Click(object sender,RoutedEventArgs e)
    {
        selectedCollectionId=journal?.Plan()?.CollectionId;
        trackDate=null;
        Studies_Click(sender,e);
    }

    private Button StudyAction(string text,Action action,string? hint=null)
    {
        var b=new Button{Content=text,Style=(Style)FindResource("Quiet"),Padding=new(9,4,9,4),Margin=new(0,3,6,2)};
        AutomationProperties.SetName(b,hint??text);
        b.Click+=(_,_)=>Run(action);
        return b;
    }

    private void RefreshStudies()
    {
        if(journal is null || StudiesScroll.Visibility!=Visibility.Visible || loadingStudyCollections) return;
        loadingStudyCollections=true;
        try
        {
            var collections=journal.StudyCollections();
            var preferred=selectedCollectionId??journal.Plan()?.CollectionId;
            var active=collections.FirstOrDefault(x=>x.Id==preferred)??collections.FirstOrDefault();
            StudyCollectionPicker.ItemsSource=collections;
            StudyCollectionPicker.SelectedItem=active;
            StudiesEmpty.Visibility=active==null?Visibility.Visible:Visibility.Collapsed;
            StudiesWorkspace.Visibility=StudyCollectionPicker.Visibility=active==null?Visibility.Collapsed:Visibility.Visible;
            RescanStudyFolderButton.IsEnabled=active!=null;
            studyPlan=active==null?null:journal.Plan(active.Id);
            TrackPanel.Visibility=studyPlan==null?Visibility.Collapsed:Visibility.Visible;
            Grid.SetColumn(FocusCard,studyPlan==null?0:1);
            Grid.SetColumnSpan(FocusCard,studyPlan==null?2:1);
            library=active==null?[]:journal.Readings(active.Id);
            selectedCollectionId=active?.Id;
            UpdateEnergy();
            UpdatePomodoroDisplay();
            if(active==null){ ApplyTab();return; }
            static void Set(ComboBox picker,IEnumerable<string> options)
            {
                var previous=picker.SelectedItem as string;
                var names=options.ToArray();
                picker.ItemsSource=names;
                picker.SelectedIndex=Math.Max(0,Array.IndexOf(names,previous));
            }
            var courses=library.SelectMany(x=>x.Courses).Distinct().OrderBy(x=>x).ToList();
            Set(CoursePicker,["Todos os cursos",..courses]);
            Set(ChartCourse,["Todos os cursos",..courses]);
            ChartCourse.Visibility=courses.Count>0?Visibility.Visible:Visibility.Collapsed;
            Set(ChartMetric,["Leitura (%)","Tempo estudado","Acertos (%)","Revisões feitas","Páginas restantes"]);
            if(newChart) ChartMetric.SelectedIndex=2;
            newChart=false;
            Set(ChartPeriod,["Todo o período","Últimos 7 dias","Últimos 30 dias"]);
            CoursePicker.Visibility=courses.Count>0?Visibility.Visible:Visibility.Collapsed;
            Set(SubjectPicker,["Todas as matérias",..library.Select(x=>x.Subject).Distinct().OrderBy(x=>x)]);
            Set(StatusPicker,StatusFilters);
            var current=library.FirstOrDefault(x=>x.Pdf.Id==pomodoroPdf?.Id)??library.FirstOrDefault(x=>!x.Pdf.Completed);
            var attempts=library.Sum(x=>x.Attempts);
            StudyCollectionSummary.ToolTip=$"{library.Sum(x=>x.Pdf.PagesRead):N0} / {library.Sum(x=>x.Pdf.TotalPages??0):N0} páginas da coleção";
            StudyCollectionSummary.Text=(courses.Count>0?$"{courses.Count} cursos   ·   ":"")+
                 $@"{SubjectPicker.Items.Count-1} matérias   ·   {(attempts==0?"Sem questões":$"{100.0*library.Sum(x=>x.Hits)/attempts:0}% de acertos")}   ·   {current?.Pdf.Title}   {current?.Pdf.PagesLabel}";
            if(pomodoroPdf!=null && library.FirstOrDefault(x=>x.Pdf.Id==pomodoroPdf.Id) is Reading fresh)
                SetTarget(fresh);
            else if(!pomodoroRunning && pomodoroElapsedSeconds==0 && studyPlan!=null)
            {
                UseDefaultFocus();
                PickNextBlock(studyPlan,trackDate??(shownToday<studyPlan.Start?studyPlan.Start:shownToday));
            }
            ApplyTab();
        }
        finally { loadingStudyCollections=false; }
    }

    private void DrawPlan()
    {
        if(studyPlan is not { } plan) return;
        var date=trackDate??(shownToday<plan.Start?plan.Start:shownToday);
        TrackPrev.IsEnabled=date>plan.Start;
        PlanDay.Text=(date==shownToday?"Hoje":date==plan.Start?"Início":date.ToString("dddd",PtBr))+$"  ·  {date:dd/MM/yyyy}";
        TrackReset.Content=shownToday<plan.Start?"Ir ao início":"Hoje";
        PlanTip.Text=date<shownToday?"Histórico dos blocos concluídos nesta data.":date!=shownToday?"Prévia do plano. O que você registrar agora contará para hoje.":"Selecione um bloco para trocar o material do Pomodoro.";
        PlanSubtitle.Text="Ciclo flexível   ·   sem horário fixo   ·   seg–sáb";
        PlanBlocks.Children.Clear();
        var blocks=journal!.Cycle(plan,library,date,shownToday);
        var checkedBlocks=journal!.CheckedBlocks(plan.CollectionId,date);
        if(date==shownToday && blocks.Count>0)
            PlanTip.Text=$"{checkedBlocks.Count}/3 blocos feitos. Marcar o bloco não conclui o PDF nem adiciona minutos.";
        if(blocks.Count==0)
            PlanBlocks.Children.Add(Label("Domingo livre. Retome na segunda, sem acumular blocos.",15,"#37614D",false,new(0,12,0,18)));
        int index=0;
        foreach(var suggestion in blocks)
        {
            int pos=index++;
            var done=checkedBlocks.TryGetValue(pos,out var saved);
            var block=done?new StudyBlock(suggestion.Time,saved.Action,library.FirstOrDefault(x=>x.Pdf.Id==saved.PdfId)):suggestion;
            var target=block.Material;
            bool selected=target!=null && target.Pdf.Id==pomodoroPdf?.Id && blockSelection==pos;
            var panel=new DockPanel();
            var clock=Label($"Bloco {pos+1}",13,"#315F4B",true,new(0,0,13,0));
            DockPanel.SetDock(clock,Dock.Left); panel.Children.Add(clock);
            var lines=new StackPanel();
            bool active=block.Action is not ("Estudar" or "Retomar");
            lines.Children.Add(Label(active?block.Action:target?.Subject??block.Action,15,"#20382F",true,new(0)));
            var detail=Label(active?(target?.Subject??"Sem material"):(target?.Pdf.Title??"Recorde e confira seus erros"),13,"#526A5D",false,new(0,2,0,0));
            detail.TextWrapping=TextWrapping.NoWrap; detail.TextTrimming=TextTrimming.CharacterEllipsis;
            lines.Children.Add(detail);
            if(selected)
            {
                var dot=Label("●",13,"#35704D",true,new(5,0,0,0));
                DockPanel.SetDock(dot,Dock.Right);dot.VerticalAlignment=VerticalAlignment.Center;panel.Children.Add(dot);
            }
            panel.Children.Add(lines);
            var btn=new Button {Content=panel,Style=(Style)FindResource("BotanicalCard"),Background=Brush(selected?"#FFFFFF":"#F3F8F1"),BorderBrush=Brush(selected?"#568968":"#DFEBDF"),
                HorizontalContentAlignment=HorizontalAlignment.Stretch,Margin=new(0,0,0,8),Padding=new(12,12,12,12),ToolTip=target?.Pdf.Title};
            AutomationProperties.SetName(btn,$"{clock.Text}, {block.Action}: {target?.Pdf.Title}");
            btn.Click+=(_,_)=>Run(()=>{if(target!=null) FocusOn(target,pos);});
            if(date!=shownToday) { PlanBlocks.Children.Add(btn); continue; }
            var pair=new DockPanel();
            var check=StudyAction(done?"✓":"○",()=>{
                if(date!=shownToday)return;
                if(!done && LowMode.IsChecked==true && !journal!.ReadRhythm().Qualifies(date)){Notify("Para fechar o primeiro bloco, registre 25 min ou 10 questões.");return;}
                journal!.MarkBlock(plan.CollectionId,date,pos,done?null:block);
                if(!done && !pomodoroRunning && pomodoroElapsedSeconds==0) PickNextBlock(plan,date);
                DrawPlan(); DrawLearnSummary(); UpdateEnergy();
            },(done?"Desmarcar":"Concluir")+$" {clock.Text}");
            check.ToolTip=done?"Desmarcar bloco":"Concluir só este bloco";
            check.Margin=new(7,0,0,8);check.Padding=new(9,4,9,4);check.FontSize=18;
            Tint(check,done);
            DockPanel.SetDock(check,Dock.Right);pair.Children.Add(check);pair.Children.Add(btn);
            PlanBlocks.Children.Add(pair);
        }
    }
    private void TrackPrev_Click(object sender,RoutedEventArgs e) => BrowseTrack(-1);
    private void TrackNext_Click(object sender,RoutedEventArgs e) => BrowseTrack(1);
    private void TrackReset_Click(object sender,RoutedEventArgs e) { trackDate=null; SelectPlanDate(); }
    private void BrowseTrack(int days)
    {
        if(studyPlan is not { } p) return;
        trackDate=(trackDate??(shownToday<p.Start?p.Start:shownToday)).AddDays(days);
        SelectPlanDate();
    }

    private void PickNextBlock(StudyPlan plan,DateOnly date)
    {
        var list=journal!.Cycle(plan,library,date,shownToday);
        var completed=journal!.CheckedBlocks(plan.CollectionId,date);
        int n=Enumerable.Range(0,list.Count).FirstOrDefault(i=>!completed.ContainsKey(i) && list[i].Material!=null,-1);
        if(n>=0)
        {
            SetTarget(list[n].Material!); blockSelection=n;
            PomodoroStatus.Text=list[n].Action is not ("Estudar" or "Retomar")?"Relembre sem olhar e confira as respostas.":"Ao terminar, confirme o registro da sessão.";
        }
        else
        {
            pomodoroPdf=null;FocusActions.Visibility=Visibility.Collapsed;UpdatePomodoroDisplay();
            PomodoroStatus.Text=completed.Count==3?"Você concluiu os três blocos.":"Foco livre.";
        }
    }

    private void SelectPlanDate()
    {
        if(studyPlan!=null && !pomodoroRunning && pomodoroElapsedSeconds==0)
        {
            var date=trackDate??(shownToday<studyPlan.Start?studyPlan.Start:shownToday);
            PickNextBlock(studyPlan,date);
        }
        DrawPlan();
    }

    private void TrackHour_Click(object sender,RoutedEventArgs e) => Run(()=>
    {
        if(studyPlan is not { } p) return;
        var fields=new StackPanel{Margin=new(22)};
        fields.Children.Add(Label("Preferência opcional",20,"#20382F",false,new(0,0,0,8),"Georgia"));
        fields.Children.Add(Label("Apenas referência pessoal (HH:mm). Os blocos continuam livres.",13,"#526A5D",false,new(0)));
        var box=new TextBox{Text=p.Hour.ToString("HH:mm")}; fields.Children.Add(box);
        AutomationProperties.SetName(box,"Início da rotina");
        var win=GardenDialog("Horário de estudos",fields);
        var save=StudyAction("Salvar horário",()=>{
            if(!TimeOnly.TryParseExact(box.Text.Trim(),"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var h))
                throw new ArgumentException("Digite um horário como 06:00.");
            journal!.SetPlanHour(p.CollectionId,h); win.DialogResult=true;
        });
        save.IsDefault=true; fields.Children.Add(save);
        if(win.ShowDialog()==true) RefreshStudies();
    });
    private void TrackGuide_Click(object sender,RoutedEventArgs e)
    {
        if(studyPlan is not { } p) return;
        var fields=new StackPanel{Margin=new(20)};
        fields.Children.Add(Label($"A partir de {p.Start:dd/MM/yyyy}",21,"#20382F",false,new(0,0,0,9),"Georgia"));
        foreach(var group in library.GroupBy(x=>x.Phase).OrderBy(x=>x.Key))
            fields.Children.Add(Label($"{group.First().Stage}   ·   {group.Count(x=>x.Pdf.Completed)}/{group.Count()} PDFs   ·   {group.Sum(x=>x.Pdf.TotalPages??0):N0} págs.",14,"#315F4B",true,new(0,2,0,2)));
        foreach(var paragraph in new[]{
            "Primeiro a base comum, depois as demais interseções e as específicas. O bônus é opcional. Os blocos se alternam por matéria, retomam a leitura e se ajustam quando você conclui um PDF.",
            "Sem horário fixo. Só os blocos concluídos saem da fila. Se faltar, retome do mesmo ponto no próximo dia de estudo. As datas futuras são previsões. Domingo é livre.",
            "Para manter a sequência, conclua um bloco, estude 50 minutos ou faça 20 questões. Em baixa energia, bastam 25 minutos ou 10 questões.",
            "Tente responder sem olhar e anote o erro. Questões e PDFs concluídos geram revisões em 1, 7 e 30 dias. Se cair no domingo, retome na segunda.",
            "Os filtros só mudam a biblioteca. Um mesmo PDF conta uma vez em todos os cursos. Títulos iguais com conteúdo diferente aparecem em Conferir versões.",p.Caveat})
            fields.Children.Add(Label(paragraph,13,"#40574B",false,new(0,10,0,0)));
        var win=GardenDialog("Estratégia da trilha",fields);
        win.Width=515; win.MaxHeight=SystemParameters.WorkArea.Height-40;
        win.Content=null; win.Content=new ScrollViewer{Content=fields,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        win.ShowDialog();
    }

    private void ClearStudyFilters_Click(object sender,RoutedEventArgs e)
    {
        loadingStudyCollections=true;
        CoursePicker.SelectedIndex=SubjectPicker.SelectedIndex=StatusPicker.SelectedIndex=0;
        StudyQuery.Clear(); loadingStudyCollections=false; RestartLibrary();
    }
    private void LibraryFilter_Changed(object sender,SelectionChangedEventArgs e) => RestartLibrary();
    private void LibraryQuery_Changed(object sender,TextChangedEventArgs e) => RestartLibrary();
    private void RestartLibrary()
    {
        if(loadingStudyCollections || !IsLoaded) return;
        libraryPage=0; Run(RenderLibrary);
    }
    private void PrevPdfs_Click(object sender,RoutedEventArgs e){libraryPage--; RenderLibrary();}
    private void NextPdfs_Click(object sender,RoutedEventArgs e){libraryPage++; RenderLibrary();}

    private void RenderLibrary()
    {
        StudyQueryHint.Visibility=StudyQuery.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        bool Contains(string? text)=>PtBr.CompareInfo.IndexOf(text??"",StudyQuery.Text.Trim(),CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)>=0;
        var rows=library.Where(x=>(CoursePicker.SelectedIndex<=0||x.Courses.Contains(CoursePicker.SelectedItem as string)) &&
            (SubjectPicker.SelectedIndex<=0||x.Subject==SubjectPicker.SelectedItem as string) &&
            x.Matches(StatusPicker.SelectedIndex,shownToday) && (Contains(x.Pdf.Title)||Contains(x.Subject)||Contains(x.Mistake))).ToList();
        libraryPage=Math.Clamp(libraryPage,0,Math.Max(0,(rows.Count-1)/PageSize));
        int start=libraryPage*PageSize;
        PrevPdfs.IsEnabled=libraryPage>0; NextPdfs.IsEnabled=start+PageSize<rows.Count;
        LibraryCount.Text=rows.Count==0?"Nenhum PDF com esses filtros.":$"{start+1}–{Math.Min(start+PageSize,rows.Count)} de {rows.Count} PDFs   ·   {rows.Sum(x=>x.Pdf.PagesRead):N0} de {rows.Sum(x=>x.Pdf.TotalPages??0):N0} páginas";
        StudiesPdfsPanel.Children.Clear();
        foreach(var x in rows.Skip(start).Take(PageSize))
        {
            var pdf=x.Pdf;
            var panel=new StackPanel();
            var head=new DockPanel();
            var status=Label(pdf.PagesLabel,13,"#315F4B",true,new(10,0,0,0));
            DockPanel.SetDock(status,Dock.Right); head.Children.Add(status);
            var title=Label((x.Phase>0?$"{x.Rank:000}   ":"")+pdf.Title,15,"#20382F",true,new(0));
            title.ToolTip=pdf.FilePath; head.Children.Add(title); panel.Children.Add(head);
            string meta=x.Subject+(x.Phase>0?$"   ·   {x.Stage}   ·   {string.Join(", ",x.Courses)}":"");
            if(x.Compare) meta+="   ·   Conferir versão";
            panel.Children.Add(Label(meta,13,"#53685E",false,new(0,3,0,6)));
            panel.Children.Add(new ProgressBar{Value=100.0*pdf.PagesRead/Math.Max(1,pdf.TotalPages??1),Height=4,BorderThickness=new(0),Foreground=Brush("#67927C"),Background=Brush("#E6EEE7"),Focusable=false});
            if(x.Seen || x.Next!=null)
            {
                string review=x.Next is DateOnly next?$"Revisão {next:dd/MM/yyyy}":x.Reviews>0?"Ciclo encerrado":"Sem revisão agendada";
                panel.Children.Add(Label($"{review}   ·   {x.Reviews} feita(s)   ·   {x.Minutes} min"+(x.Attempts>0?$"   ·   {x.Hits}/{x.Attempts} acertos":"")+
                    (x.Mistake==null?"":"\nÚltima nota: "+x.Mistake),13,x.Next<=shownToday?"#93462D":"#42634F",false,new(0,6,0,1)));
            }
            var actions=new WrapPanel{Margin=new(0,5,0,0)};
            AddActions(actions,x);
            actions.Children.Add(StudyAction("Focar",()=>FocusOn(x),"Focar em "+pdf.Title));
            actions.Children.Add(StudyAction(pdf.Completed?"✓ Concluído · desfazer":"Concluir PDF",()=>{
                journal!.SetPdfCompleted(pdf.Id,!pdf.Completed,shownToday); RefreshStudies();
            },"Alternar conclusão de "+pdf.Title));
            panel.Children.Add(actions);
            StudiesPdfsPanel.Children.Add(new Border{Child=panel,Style=(Style)FindResource("Surface"),Margin=new(0,0,0,9),Padding=new(15,12,15,11),
                Background=Brush(pdf.Completed?"#ECF3EC":"#FFFFFF")});
        }
    }

    private void AddActions(WrapPanel panel,Reading x)
    {
        var pdf=x.Pdf;
        panel.Children.Add(StudyAction("Abrir PDF",()=>{
            if(!pdf.FilePath.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase) || !File.Exists(pdf.FilePath))
                throw new FileNotFoundException("PDF local não encontrado.",pdf.FilePath);
            Process.Start(new ProcessStartInfo(pdf.FilePath){UseShellExecute=true});
        },"Abrir "+pdf.Title));
        if(panel==FocusActions) ((Button)panel.Children[0]).Style=(Style)FindResource("Primary");
        panel.Children.Add(StudyAction("Páginas",()=>EditPdfPagesDialog(pdf,x.Subject),"Registrar páginas de "+pdf.Title));
        panel.Children.Add(StudyAction("Questões",()=>PracticeDialog(x),"Questões de "+pdf.Title));
    }

    private void SetTarget(Reading x)
    {
        pomodoroPdf=x.Pdf;
        FocusActions.Children.Clear(); AddActions(FocusActions,x); FocusActions.Visibility=Visibility.Visible;
        UpdatePomodoroDisplay();
    }
    private void FocusOn(Reading x,int block=-1)
    {
        if(pomodoroRunning || pomodoroElapsedSeconds>0){Notify("Registre ou zere a sessão atual antes de trocar de PDF.");return;}
        if(pomodoroPresetMinutes<=10){UseDefaultFocus();}
        blockSelection=block; SetTarget(x); ShowStudyTab(0);
        PomodoroStatus.Text=x.Pdf.PagesLabel+"   ·   "+(x.Next<=shownToday?"Tente lembrar antes de abrir.":"Escolha o tempo e inicie.");
    }

    private void PracticeDialog(Reading x)
    {
        var fields=new StackPanel{Margin=new(22)};
        fields.Children.Add(Label(x.Pdf.Title,18,"#20382F",true,new(0,0,0,8),"Georgia"));
        fields.Children.Add(Label("Responda sem consulta. Depois confira o gabarito e registre esta rodada.",13,"#53685E",false,new(0,0,0,8)));
        TextBox Field(string name,int length)
        {
            fields.Children.Add(Label(name,13,"#20382F",true,new(0)));
            var box=new TextBox{MaxLength=length}; fields.Children.Add(box); AutomationProperties.SetName(box,name); return box;
        }
        var attempts=Field("Questões feitas",4); var hits=Field("Acertos",4); var mistake=Field("O que errei e como corrigir (opcional)",1000);
        mistake.Height=80; mistake.TextWrapping=TextWrapping.Wrap; mistake.AcceptsReturn=true; mistake.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        var win=GardenDialog("Prática de recuperação",fields);
        var save=StudyAction("Registrar rodada",()=>{
            if(!int.TryParse(attempts.Text,out var a)||!int.TryParse(hits.Text,out var h)) throw new ArgumentException("Informe o total e os acertos.");
            journal!.Practice(x.Pdf.Id,shownToday,a,h,mistake.Text); win.DialogResult=true;
        });
        fields.Children.Add(save);
        if(win.ShowDialog()==true) RefreshStudies();
    }
}
