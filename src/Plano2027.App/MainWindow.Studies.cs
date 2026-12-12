using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using Plano2027.Core;

namespace Plano2027.App;

public partial class MainWindow
{
    private string? selectedCollectionId;
    private bool loadingStudyCollections;

    private DispatcherTimer? pomodoroTimer;
    private int pomodoroPresetMinutes = 50;
    private int pomodoroRemainingSeconds = 50 * 60;
    private int pomodoroElapsedSeconds;
    private bool pomodoroRunning;
    private StudyPdf? pomodoroPdf;

    private void ResetStudiesSelection()
    {
        selectedCollectionId = null;timerDay=null;
        newChart=true;
        trackDate=null;
        library=[]; studyPlan=null; libraryPage=0;
        FocusActions.Children.Clear(); FocusActions.Visibility=Visibility.Collapsed;
        pomodoroRemainingSeconds=pomodoroPresetMinutes*60; pomodoroElapsedSeconds=0;
        PomodoroStatus.Text="";
        pomodoroPdf = null;
        StudyQuery.Clear();
        StopPomodoroTimer();
    }

    private void StopPomodoroTimer()
    {
        pomodoroRunning = false;
        pomodoroTimer?.Stop();
    }

    private void Studies_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        studyTab=0;
        SetNavigation(StudiesNav);
        RefreshStudies();
        StudiesScroll.ScrollToTop();
    });

    private void StudyCollection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (loadingStudyCollections) return;
        if (StudyCollectionPicker.SelectedItem is StudyCollection col)
        {
            if(pomodoroRunning || pomodoroElapsedSeconds>0)
            {
                Notify("Encerre o foco atual antes de trocar de coleção."); Run(RefreshStudies); return;
            }
            selectedCollectionId = col.Id;
            newChart=true;
            trackDate=null; libraryPage=0;
            ClearStudyFilters_Click(this,new RoutedEventArgs());
            if(!pomodoroRunning && pomodoroElapsedSeconds==0) {pomodoroPdf=null; FocusActions.Visibility=Visibility.Collapsed;}
            Run(RefreshStudies);
        }
    }

    private void FocusReview(Reading target)
    {
        if(pomodoroRunning || pomodoroElapsedSeconds>0){Notify("Registre ou zere a sessão atual antes de revisar.");return;}
        FocusOn(target);
        pomodoroPresetMinutes=15;pomodoroRemainingSeconds=900;
        UpdatePomodoroDisplay();
        PomodoroStatus.Text="Revisão rápida: refaça as questões sem olhar e confira o erro.";
    }

    private void RenderSpacedReviews()
    {
        var keys=library.Select(x=>x.Pdf.Id).ToHashSet();
        var due=journal!.DueSpacedReviews(shownToday).Where(x=>keys.Contains(x.PdfId)).ToList();
        ReviewHeading.Text=due.Count==0?"Revisões em dia":$"Para hoje   ·   {due.Count}";
        ReviewPrompt.Text=due.Count==0?"Registrar leitura, questões ou uma sessão com PDF agenda a próxima revisão.":"Tente explicar sem consultar o PDF. Confira a resposta e avalie como foi lembrar.";
        SpacedReviewsPanel.Children.Clear();
        FutureReviews.Children.Clear();
        var notes=journal.ActiveNotes();
        var steps=journal.UpcomingSteps().Select(s=>(s.Date,s.Id)).Concat(library.Where(x=>x.Next!=null).Select(x=>(x.Next!.Value,x.Pdf.Id))).Distinct();
        var future=steps.Where(s=>s.Item1>shownToday && keys.Contains(s.Item2)).OrderBy(s=>s.Item1)
             .Select(s=>(Date:s.Item1,Row:library.First(x=>x.Pdf.Id==s.Item2))).ToList();
        if(future.Count==0) FutureReviews.Children.Add(Label("Nada agendado por enquanto.",14,"#53695D",false,Zero));
        foreach(var (date,row) in future)
        {
            var text=Label($"{date:dd/MM}   ·   10–15 min   ·   {row.Subject}  ·  {notes.GetValueOrDefault(row.Pdf.Id)??row.Mistake??row.Pdf.Title}",14,"#274934",false,new(12,9,12,9));
            FutureReviews.Children.Add(Tile(text.Text,text,()=>FocusReview(row),"#EFF3EC"));
        }
        foreach (var item in due)
        {
            var box = new Border
            {
                Background = Brush("#FFFDF9"),
                BorderBrush = Brush("#E4C6B6"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(11, 8, 11, 8),
                Margin = new Thickness(0, 0, 0, 7)
            };
            var row = new DockPanel();
            var btns = new WrapPanel { MaxWidth=330, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(btns, Dock.Right);

            void AddEase(string caption, ReviewEase ease)
            {
                var b = new Button { Content = caption, Style = (Style)FindResource("Quiet"), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(5, 0, 0, 0) };
                b.Click += (_, _) => Run(() =>
                {
                    journal!.CompleteSpacedReview(item.Id, ease, shownToday);
                    PomodoroStatus.Text = ease == ReviewEase.ConcluirCiclo
                        ? $"Ciclo de revisão concluído para “{item.PdfTitle}”."
                        : $"Revisão de “{item.PdfTitle}” registrada.";
                    RefreshStudies();
                    Notify("Revisão registrada.");
                });
                btns.Children.Add(b);
            }

            if(library.FirstOrDefault(x=>x.Pdf.Id==item.PdfId) is Reading target)
                btns.Children.Add(StudyAction("Focar 15 min",()=>FocusReview(target)));
            AddEase("Difícil", ReviewEase.Dificil);
            AddEase("Bom", ReviewEase.Bom);
            AddEase("Fácil", ReviewEase.Facil);
            AddEase("Encerrar", ReviewEase.ConcluirCiclo);
            row.Children.Add(btns);

            var info = new StackPanel();
            info.Children.Add(Label($"{item.PdfTitle}", 14, "#243028", true, new(0)));
            info.Children.Add(Label($"{item.SubjectName} · {item.CollectionName} · prevista para {item.NextDate:dd/MM} (intervalo {item.IntervalDays}d)", 12, "#5F6A5F", false, new(0, 2, 0, 0)));
            var reminder=notes.GetValueOrDefault(item.PdfId)??library.FirstOrDefault(x=>x.Pdf.Id==item.PdfId)?.Mistake;
            info.Children.Add(Label("10–15 min   ·   "+(reminder??"Refaça as questões sem consultar."),13,"#84442F",true,new(0,4,0,0)));
            row.Children.Add(info);
            box.Child = row;
            SpacedReviewsPanel.Children.Add(box);
        }
    }

    private async void ImportStudyFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Escolha a pasta do curso ou da trilha integrada" };
        if (dialog.ShowDialog() == true) await LoadStudyScan(dialog.FolderName,null);
    }

    private async System.Threading.Tasks.Task LoadStudyScan(string folderPath,StudyCollection? existing)
    {
        var db=journal;
        try
        {
            ImportStudyFolderButton.IsEnabled=RescanStudyFolderButton.IsEnabled=false;
            PomodoroStatus.Text="Conferindo os PDFs locais…";
            var scan=await System.Threading.Tasks.Task.Run(()=>Journal.ScanStudyFolder(folderPath));
            if(!IsLoaded || journal!=db || db==null) return;
            PomodoroStatus.Text="";
            if(existing==null){ShowStudyImportPreview(scan);return;}
            var res=db.ImportScan(scan,existing.Name,existing.Pillar,true,Today);
            Refresh();
            PomodoroStatus.Text=$"Atualização concluída. +{res.SubjectsAdded} matérias, +{res.PdfsAdded} PDFs.";
        }
        catch(Exception ex){PomodoroStatus.Text="Não foi possível importar.";Error(ex);}
        finally
        {
            ImportStudyFolderButton.IsEnabled=true;
            RescanStudyFolderButton.IsEnabled=StudyCollectionPicker.SelectedItem!=null;
        }
    }

    private void ShowStudyImportPreview(StudyFolderScan scan)
    {
        var fields = new StackPanel { Margin = new Thickness(22) };
        fields.Children.Add(Label("Importar pasta de estudos", 21, "#243028", true, new(0, 0, 0, 6), "Georgia"));
        fields.Children.Add(Label($"{scan.Subjects.Count} matéria(s) e {scan.TotalPdfs} PDF(s) encontrados. Nenhum arquivo será movido ou copiado.", 13, "#5F6A5F", false, new(0, 0, 0, 10)));

        fields.Children.Add(Label("Nome da coleção (concurso ou curso)", 13, "#243028", false, new(0, 4, 0, 3)));
        var nameBox = new TextBox { Text = scan.SuggestedName };
        AutomationProperties.SetName(nameBox, "Nome da coleção");
        fields.Children.Add(nameBox);

        fields.Children.Add(Label("Pilar no Jardim", 13, "#243028", false, new(0, 6, 0, 3)));
        var pillarBox = new TextBox { Text = "Estudos" };
        AutomationProperties.SetName(pillarBox, "Pilar da coleção");
        fields.Children.Add(pillarBox);

        var autoPlants = new CheckBox { Content = "Criar automaticamente 1 planta no Jardim para cada matéria", IsChecked = true, Margin = new Thickness(0, 8, 0, 8) };
        fields.Children.Add(autoPlants);

        var previewList = new StackPanel();
        foreach (var s in scan.Subjects.Take(10))
        {
            int knownPages = s.Pdfs.Sum(p => p.TotalPages ?? 0);
            string pagesNote = knownPages > 0 ? $" · {knownPages} págs detectadas" : "";
            previewList.Children.Add(Label($"• {s.Name} ({s.Pdfs.Count} PDFs{pagesNote})", 12, "#445D3A", false, new(0, 2, 0, 2)));
        }
        if (scan.Subjects.Count > 10)
            previewList.Children.Add(Label($"... e mais {scan.Subjects.Count - 10} matéria(s).", 12, "#5F6A5F", false, new(0, 2, 0, 2)));
        fields.Children.Add(new ScrollViewer { Content = previewList, MaxHeight = 160, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        var confirm = new Button { Content = "Importar coleção", Style = (Style)FindResource("Primary"), IsDefault = true, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
        fields.Children.Add(confirm);

        var win = GardenDialog("Confirmar importação de estudos", fields);
        StudyImportResult? result = null;
        confirm.Click += (_, _) => Run(() =>
        {
            result = journal!.ImportScan(scan, nameBox.Text, pillarBox.Text, autoPlants.IsChecked == true, Today);
            win.DialogResult = true;
        });

        if (win.ShowDialog() == true && result is not null)
        {
            selectedCollectionId = result.CollectionId;
            trackDate=null; libraryPage=0;
            ClearStudyFilters_Click(this,new RoutedEventArgs());
            if(!pomodoroRunning && pomodoroElapsedSeconds==0) {pomodoroPdf=null; FocusActions.Visibility=Visibility.Collapsed;}
            Refresh();
            PomodoroStatus.Text = $"Importado: {result.SubjectsAdded} matéria(s), {result.PdfsAdded} PDF(s) novo(s) e {result.PlantsCreated} planta(s) criada(s) no Jardim.";
        }
    }

    private async void RescanStudyFolder_Click(object sender, RoutedEventArgs e)
    {
        if(StudyCollectionPicker.SelectedItem is StudyCollection col) await LoadStudyScan(col.RootPath,col);
    }

    private void EditPdfPagesDialog(StudyPdf pdf, string subjectName)
    {
        var fields = new StackPanel { Margin = new Thickness(22) };
        fields.Children.Add(Label(pdf.Title, 18, "#243028", true, new(0, 0, 0, 4), "Georgia"));
        fields.Children.Add(Label(subjectName, 12, "#5F6A5F", false, new(0, 0, 0, 10)));

        fields.Children.Add(Label("Páginas lidas até agora", 13, "#243028", false, new(0, 4, 0, 3)));
        var readBox = new TextBox { Text = pdf.PagesRead.ToString(PtBr) };
        AutomationProperties.SetName(readBox, "Páginas lidas");
        fields.Children.Add(readBox);

        fields.Children.Add(Label("Total de páginas do PDF (opcional)", 13, "#243028", false, new(0, 6, 0, 3)));
        var totalBox = new TextBox { Text = pdf.TotalPages?.ToString(PtBr) ?? "" };
        AutomationProperties.SetName(totalBox, "Total de páginas");
        fields.Children.Add(totalBox);

        var scheduleRev = new CheckBox { Content = "Revisar amanhã ou na segunda (sem domingo)", IsChecked = true, Margin = new Thickness(0, 8, 0, 6) };
        fields.Children.Add(scheduleRev);

        var save = new Button { Content = "Salvar páginas", Style = (Style)FindResource("Primary"), IsDefault = true, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
        fields.Children.Add(save);

        var dlg = GardenDialog("Progresso de leitura", fields);
        dlg.Loaded += (_, _) => { readBox.Focus(); readBox.SelectAll(); };
        save.Click += (_, _) => Run(() =>
        {
            if (!int.TryParse(readBox.Text.Trim(), NumberStyles.None, PtBr, out int pr))
                throw new ArgumentException("Informe um número inteiro de páginas lidas.");
            int? tp = null;
            if (!string.IsNullOrWhiteSpace(totalBox.Text))
            {
                if (!int.TryParse(totalBox.Text.Trim(), NumberStyles.None, PtBr, out int parsedTp))
                    throw new ArgumentException("Informe um número inteiro para o total de páginas.");
                tp = parsedTp;
            }
            journal!.UpdatePdfPages(pdf.Id, pr, tp, shownToday, 0, scheduleRev.IsChecked == true);
            dlg.DialogResult = true;
        });

        if (dlg.ShowDialog() == true)
        {
            Refresh();
            PomodoroStatus.Text = $"Leitura salva até a página {readBox.Text}.";
        }
    }

    private void UpdatePomodoroDisplay()
    {
        PomodoroClock.Text = $"{pomodoroRemainingSeconds / 60:00}:{pomodoroRemainingSeconds % 60:00}";
        var ratio=Math.Clamp(pomodoroRemainingSeconds/(60.0*pomodoroPresetMinutes),0,0.99999);
        double angle=ratio*Math.PI*2;
        var arc=new System.Windows.Media.StreamGeometry();
        if(ratio>0) using(var g=arc.Open())
        {
            g.BeginFigure(new(68.5,4),false,false);
            g.ArcTo(new Point(68.5+64.5*Math.Sin(angle),68.5-64.5*Math.Cos(angle)),new Size(64.5,64.5),0,ratio>.5,System.Windows.Media.SweepDirection.Clockwise,true,false);
        }
        ClockArc.Data=arc;
        foreach(var b in Presets.Children.OfType<Button>()) Tint(b,b.Tag.ToString()==pomodoroPresetMinutes.ToString());
        TimerKind.Text=pomodoroPresetMinutes<=10?"PAUSA":"POMODORO";
        FocusTimerLink.Visibility = pomodoroRunning ? Visibility.Visible : Visibility.Collapsed;
        FocusTimerLink.Content = $"Foco   ·   {PomodoroClock.Text}";
        PomodoroStartPause.Content = pomodoroRunning ? "Pausar" : "Iniciar";
        PomodoroTargetLabel.Text = pomodoroPresetMinutes<=10 ? "Pausa · não registra tempo de foco" : pomodoroPdf is null
            ? "Foco livre"
            : $"{pomodoroPdf.Title}   ·   {pomodoroPdf.PagesLabel}";
    }

    private void PomodoroPreset_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        if (sender is not Button { Tag: string raw } || !int.TryParse(raw, out int mins)) return;
        if(pomodoroElapsedSeconds>0){ Notify("Registre a sessão ou zere o relógio antes de mudar o tempo."); UpdatePomodoroDisplay(); return; }
        StopPomodoroTimer();
        pomodoroPresetMinutes = mins;
        pomodoroRemainingSeconds = mins * 60;
        pomodoroElapsedSeconds = 0;
        UpdatePomodoroDisplay();
        PomodoroStatus.Text = $"Cronômetro ajustado para {mins} min.";
    });

    private void PomodoroStartPause_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        if (pomodoroRunning)
        {
            StopPomodoroTimer();
            UpdatePomodoroDisplay();
            PomodoroStatus.Text = "Pomodoro pausado.";
            return;
        }
        pomodoroTimer ??= CreatePomodoroTimer();
        if (pomodoroRemainingSeconds <= 0 && pomodoroElapsedSeconds>0){FinishPomodoroSession();return;}
        if (pomodoroRemainingSeconds <= 0) pomodoroRemainingSeconds = pomodoroPresetMinutes * 60;
        pomodoroRunning = true;
        pomodoroTimer.Start();
        UpdatePomodoroDisplay();
        PomodoroStatus.Text = pomodoroPresetMinutes<=10?"Pausa em andamento.":"Sessão de foco em andamento.";
    });

    private DispatcherTimer CreatePomodoroTimer()
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        t.Tick += (_, _) =>
        {
            if (!pomodoroRunning) return;
            pomodoroElapsedSeconds++;
            if (pomodoroRemainingSeconds > 0) pomodoroRemainingSeconds--;
            UpdatePomodoroDisplay();
            if (pomodoroRemainingSeconds == 0)
            {
                StopPomodoroTimer();
                UpdatePomodoroDisplay();
                Run(FinishPomodoroSession);
            }
        };
        return t;
    }

    private void PomodoroReset_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        StopPomodoroTimer();
        pomodoroRemainingSeconds = pomodoroPresetMinutes * 60;
        pomodoroElapsedSeconds = 0;
        UpdatePomodoroDisplay();
        PomodoroStatus.Text = "Cronômetro reiniciado.";
    });

    private void PomodoroFinish_Click(object sender, RoutedEventArgs e) => Run(FinishPomodoroSession);

    private DateOnly? timerDay;
    private void UseDefaultFocus()
    {
        pomodoroPresetMinutes=LowMode.IsChecked==true?25:50;
        pomodoroRemainingSeconds=pomodoroPresetMinutes*60;
    }
    private void UpdateEnergy()
    {
        bool low=journal!.LowEnergy(shownToday);
        LowMode.IsChecked=low;
        if(timerDay!=shownToday)
        {
            if(!pomodoroRunning && pomodoroElapsedSeconds==0)UseDefaultFocus();
            timerDay=shownToday;
        }
        var data=journal.ReadRhythm();
        var records=data.Activity.Where(x=>x.Day==shownToday).ToArray();
        var minutes=records.Sum(x=>x.Minutes);
        var questions=records.Sum(x=>x.Attempts);
        EnergyGoal.Text=shownToday.DayOfWeek==DayOfWeek.Sunday?"Domingo livre":low?
            (data.Qualifies(shownToday)?$"Meta atingida   ·   {minutes} min e {questions} questões":$"Só um bloco   ·   {minutes}/25 min ou {questions}/10 questões"):
            "Estude no seu ritmo. O próximo bloco espera por você.";
    }
    private void LowMode_Click(object sender,RoutedEventArgs e)=>Run(()=>{
        journal!.Energy(shownToday,LowMode.IsChecked==true);
        UpdateEnergy();
        if(!pomodoroRunning && pomodoroElapsedSeconds==0)UseDefaultFocus();
        else Notify("Tempo em andamento preservado. A mudança vale para o próximo ciclo.");
        UpdatePomodoroDisplay(); DrawLearnSummary();
    });
    private void StartNow_Click(object sender,RoutedEventArgs e)=>Run(()=>{
        if(pomodoroRunning || pomodoroElapsedSeconds>0)
        {
            Studies_Click(sender,e);
            if(!pomodoroRunning)PomodoroStartPause_Click(sender,e);
            return;
        }
        trackDate=null;
        var plan=journal!.Plan();
        if(plan!=null)selectedCollectionId=plan.CollectionId;
        Studies_Click(sender,e);
        if(selectedCollectionId==null){Notify("Adicione uma coleção para começar a estudar.");return;}
        if(plan!=null)
        {
            var day=Journal.NextNonSunday(shownToday<plan.Start?plan.Start:shownToday);
            trackDate=day;
            PickNextBlock(plan,day);
            DrawPlan();
        }
        else if(library.FirstOrDefault(x=>!x.Pdf.Completed) is Reading first)SetTarget(first);
        pomodoroPresetMinutes=15;pomodoroRemainingSeconds=900;
        PomodoroStartPause_Click(sender,e);
    });

    private bool recording;
    private void FinishPomodoroSession()
    {
        if(recording)return;
        StopPomodoroTimer();UpdatePomodoroDisplay();
        if(pomodoroPresetMinutes<=10)
        {
            UseDefaultFocus();pomodoroElapsedSeconds=0;
            UpdatePomodoroDisplay();PomodoroStatus.Text="Pausa encerrada.";return;
        }
        int minutes=pomodoroElapsedSeconds/60;
        var pdf=pomodoroPdf;
        var day=shownToday;
        bool low=journal!.LowEnergy(day);
        bool goalAlreadyMet=low && journal.ReadRhythm().Qualifies(day);
        int questionsSaved=0;
        var fields=new StackPanel{Margin=new(21)};
        fields.Children.Add(Label("Estudo ativo",23,"#233F32",false,new(0,0,0,7),"Georgia"));
        fields.Children.Add(Label($"{minutes} min   ·   {pdf?.Title??"Foco livre"}",14,"#345540",true,new(0,0,0,7)));
        fields.Children.Add(Label(pdf==null?"Sem PDF selecionado. Registre o tempo ou escolha um material para a próxima sessão.":"Tudo opcional. Registre só o que fez nesta sessão.",13,"#486756",false,new(0,0,0,10)));
        TextBox Field(string label,int length)
        {
            fields.Children.Add(Label(label,13,"#345342",true,new(0,4,0,2)));
            var box=new TextBox{MaxLength=length,IsEnabled=pdf!=null};
            fields.Children.Add(box);AutomationProperties.SetName(box,label);return box;
        }
        var pages=Field("Páginas lidas nesta sessão (+)",5);
        var attempts=Field("Acertos / questões feitas   ·   ex.: 12 / 15",16);
        var note=Field("Erro ou ponto de atenção",300);
        var msg=Label("",12,"#974432",false,Zero);fields.Children.Add(msg);
        var dialog=GardenDialog("Registrar estudo ativo",fields);
        var bar=new WrapPanel();fields.Children.Add(bar);
        var save=StudyAction("Salvar sessão",()=>{
            int added=0,hits=0,count=0;
            if(pages.Text.Trim().Length>0 && (!int.TryParse(pages.Text,out added)||added<0)){msg.Text="Use páginas inteiras, sem sinal negativo.";return;}
            if(attempts.Text.Trim().Length>0)
            {
                var pair=attempts.Text.Split('/');
                if(pair.Length!=2 || !int.TryParse(pair[0],out hits)||!int.TryParse(pair[1],out count)||hits<0||count<1||hits>count)
                {msg.Text="Use acertos / feitas. Exemplo: 8 / 10.";return;}
            }
            string line=note.Text.Replace('\r',' ').Replace('\n',' ').Trim();
            if(minutes+added+count==0 && line.Length==0){msg.Text="Informe a atividade ou espere completar um minuto.";return;}
            try {journal!.ActiveSession(pdf,day,minutes,added,hits,count,line);questionsSaved=count;}
            catch(Exception ex){msg.Text=ex.Message;return;}
            dialog.DialogResult=true;
        });
        save.Style=(Style)FindResource("Primary");save.IsDefault=true;
        bar.Children.Add(save);
        bar.Children.Add(StudyAction("Voltar",()=>dialog.DialogResult=false));
        recording=true;
        try
        {
            if(dialog.ShowDialog()!=true){PomodoroStatus.Text="Sessão pausada e ainda não salva.";return;}
        }
        finally{recording=false;}
        pomodoroElapsedSeconds=0;UseDefaultFocus();
        PomodoroStatus.Text="Sessão registrada.";
        if(studyPlan is {} plan && day>=plan.Start && day.DayOfWeek!=DayOfWeek.Sunday && blockSelection>=0 &&
           (trackDate??day)==day && (minutes>=(low?25:50) || questionsSaved>=(low?10:20) || (low && !goalAlreadyMet && journal.ReadRhythm().Qualifies(day))))
        {
            var blocks=journal!.Cycle(plan,library,day,day);
            if(pdf!=null && blockSelection<blocks.Count && blocks[blockSelection].Material?.Pdf.Id==pdf.Id &&
               !journal.CheckedBlocks(plan.CollectionId,day).ContainsKey(blockSelection))
            {
                journal.MarkBlock(plan.CollectionId,day,blockSelection,blocks[blockSelection]);
                pomodoroPdf=null;FocusActions.Visibility=Visibility.Collapsed;
            }
        }
        UpdatePomodoroDisplay();Refresh();
    }
}
