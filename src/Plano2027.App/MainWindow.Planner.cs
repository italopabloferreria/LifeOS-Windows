using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Plano2027.Core;

namespace Plano2027.App;

public partial class MainWindow
{
    private string? pillar;
    private JournalTask? nextTask;
    private IReadOnlyList<JournalTask> agenda = [];

    private void Dashboard_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        EnsureTodayNote();
        pillar = null;
        SetNavigation(DashboardNav);
        RefreshToday();
        DashboardScroll.ScrollToTop();
    });

    private void RefreshToday()
    {
        DateHeading.Text = LongDate(shownToday);
        var db = journal!;
        if (pillar != null && !db.Areas().Contains(pillar, StringComparer.OrdinalIgnoreCase)) pillar = null;
        bool Matches(JournalTask task) => pillar is null || task.Area.Equals(pillar, StringComparison.OrdinalIgnoreCase);
        agenda = db.Tasks(shownToday, "agenda").Where(Matches).ToList();
        var pending = db.Tasks(shownToday, "pending").Where(Matches).ToList();
        var done = db.Tasks(shownToday, "done").Where(Matches).ToList();
        Agenda.ItemsSource = agenda;
        Pending.ItemsSource = pending.Take(ShowAll.IsChecked == true ? pending.Count : 3).ToList();
        PendingCount.Text = pending.Count.ToString(PtBr);
        ShowAll.Visibility = pending.Count > 3 ? Visibility.Visible : Visibility.Collapsed;
        Done.ItemsSource = done;
        DoneCount.Text = $"Concluídas  ·  {done.Count}";
        DoneGroup.Visibility = done.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        AgendaEmpty.Visibility = agenda.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AgendaEmpty.Text = done.Count > 0 ? "Tudo concluído por aqui." : "Nenhuma tarefa para hoje.";
        PendingEmpty.Visibility = pending.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ProgressLine.Visibility = agenda.Count + done.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        DayProgressLabel.Text = $"{done.Count} de {agenda.Count + done.Count} concluídas";
        CompletedWidth.Width = new GridLength(done.Count, GridUnitType.Star);
        OpenWidth.Width = new GridLength(done.Count == 0 ? 1 : agenda.Count, GridUnitType.Star);
        FilterAreas.ContextMenu = null;
        FilterAreas.Content = (pillar ?? "Todas as áreas") + "   ▾";
        FilterAreas.ToolTip = pillar == null ? "Filtrar por área" : $"Área selecionada: {pillar}";
        QuickTitle.ToolTip = $"Adicionar em {pillar ?? "Pessoal"} com Enter. Exemplo: 14:30 Ler um capítulo";
        var growing = db.Garden().Count(p => p.Completed < p.Goal);
        var rhythm=db.ReadRhythm();
        var mood=rhythm.Moods.GetValueOrDefault(shownToday);
        TodayRhythm.Text=(mood>0?"Humor: "+rhythm.MoodText(shownToday):"Registrar humor")+"   ·   "+StreakText(rhythm.Streak(shownToday).Current);
        var deadline=db.Projects().FirstOrDefault(p=>!p.Done&&p.Deadline!=null);
        ProjectShortcut.Visibility=deadline==null?Visibility.Collapsed:Visibility.Visible;
        NextDeadline.Text=deadline==null?"":$"Prazo {deadline.Deadline:dd/MM}   ·   {deadline.Name}   →";
        var plan=db.Plan();
        StudyShortcut.Visibility=plan is null?Visibility.Collapsed:Visibility.Visible;
        if(plan!=null)
        {
            var label=shownToday<plan.Start?$"Início em {plan.Start:dd/MM}":shownToday.DayOfWeek==DayOfWeek.Sunday?"Domingo livre":"Ciclo flexível";
            StudyHint.Text=$"Estudos  ·  {label}  ·  {db.DueSpacedReviews(shownToday).Count} para revisar";
        }
        GardenSummary.Text = growing switch { 0 => "Conhecer o jardim", 1 => "Jardim   ·   1 planta crescendo", _ => $"Jardim   ·   {growing} plantas crescendo" };
        RefreshNext();
    }

    private void RefreshNext()
    {
        var now = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
        nextTask = agenda.FirstOrDefault(t => t.Time != null && string.CompareOrdinal(t.Time, now) >= 0)
            ?? agenda.FirstOrDefault(t => t.Time == null) ?? agenda.FirstOrDefault();
        bool hasTask = nextTask != null;
        FocusLabel.Text = !hasTask ? "SEU DIA" : nextTask?.Time is string time && string.CompareOrdinal(time,now)<0 ? "AINDA EM ABERTO" : "PRÓXIMA AÇÃO";
        NextAction.Text = nextTask?.Title ?? (DoneGroup.Visibility == Visibility.Visible ? "Tudo feito por hoje" : "Agenda livre");
        FocusMeta.Text = hasTask ? $"{nextTask!.Time ?? "Sem horário"}    ·    {nextTask.Area}"
            : pillar != null ? $"Nenhuma tarefa aberta em {pillar}." : shownToday.DayOfWeek == DayOfWeek.Sunday
            ? "Domingo sem compromissos." : "Você pode planejar o resto da semana.";
        CompleteNext.Content = hasTask ? "✓   Concluir" : "Abrir calendário   →";
        FocusLater.Visibility = hasTask ? Visibility.Visible : Visibility.Collapsed;
    }

    private static ContextMenu Menu(Button source) => new() {
        PlacementTarget = source, Placement = PlacementMode.Bottom, Padding = new Thickness(4),
        MinWidth = 166, FontSize = 14, Background = System.Windows.Media.Brushes.White
    };

    private void Option(ContextMenu menu, string label, Action action, bool selected = false)
    {
        var item = new MenuItem { Header = label.Replace("_","__"), IsChecked = selected, Padding = new Thickness(9,7,14,7) };
        item.Click += (_,_) => Run(action);
        menu.Items.Add(item);
    }

    private void FilterAreas_Click(object sender, RoutedEventArgs e) => Run(() => {
        var menu = Menu(FilterAreas);
        Option(menu,"Todas as áreas", () => FilterBy(null), pillar == null);
        foreach(var area in journal!.Areas()) Option(menu,area, () => FilterBy(area), area == pillar);
        FilterAreas.ContextMenu = menu;
        menu.IsOpen = true;
    });

    private void FilterBy(string? area)
    {
        pillar = area;
        RefreshToday();
        FilterAreas.Focus();
    }

    private void ShowAll_Changed(object sender,RoutedEventArgs e) { if(IsLoaded) Run(RefreshToday); }
    private void CompleteNext_Click(object sender,RoutedEventArgs e) => Run(() =>
    {
        if (nextTask == null) Week_Click(sender,e);
        else ActOn(nextTask, "concluir");
    });
    private void FocusLater_Click(object sender,RoutedEventArgs e) => Run(() =>
    {
        if (nextTask != null) OpenEditor(nextTask.PlannedDate,nextTask,focusDate:true);
    });

    private void ActOn(JournalTask task, string action, DateOnly? date = null)
    {
        journal!.Act(task.Id, action, Today, date);
        Refresh();
        Notify(action switch { "concluir" => "Tarefa concluída", "hoje" => "Movida para hoje", _ => "Tarefa arquivada" });
    }

    private void EditRow_Click(object sender,RoutedEventArgs e) => Run(() =>
    {
        if (sender is Button { DataContext: JournalTask task }) OpenEditor(task.PlannedDate,task);
    });
    private void FinishRow_Click(object sender,RoutedEventArgs e) => Run(() =>
    {
        if (sender is Button { DataContext: JournalTask task }) ActOn(task,"concluir");
    });
    private void BringToday_Click(object sender,RoutedEventArgs e) => Run(() =>
    {
        if (sender is Button { DataContext: JournalTask task }) ActOn(task,"hoje");
    });
    private void TaskMenu_Click(object sender,RoutedEventArgs e) => Run(() =>
    {
        if (sender is not Button { DataContext: JournalTask task } button) return;
        var menu = Menu(button);
        Option(menu, "Editar tarefa", () => OpenEditor(task.PlannedDate,task));
        Option(menu, "Concluir", () => ActOn(task,"concluir"));
        if (task.PlannedDate != Today) Option(menu, "Fazer hoje", () => ActOn(task,"hoje"));
        Option(menu, "Reagendar…", () => OpenEditor(task.PlannedDate,task,focusDate:true));
        if (!string.IsNullOrWhiteSpace(task.Pdf)) Option(menu, "Abrir PDF", () => {
            if (!string.Equals(Path.GetExtension(task.Pdf), ".pdf", StringComparison.OrdinalIgnoreCase) || !File.Exists(task.Pdf))
                throw new FileNotFoundException("PDF não encontrado no caminho local.");
            Process.Start(new ProcessStartInfo(task.Pdf) { UseShellExecute = true });
        });
        menu.Items.Add(new Separator());
        Option(menu, "Arquivar…", () => {
            if (MessageBox.Show(this, $"Arquivar “{task.Title}”? A tarefa sairá da agenda e ficará no histórico.",
                "Arquivar tarefa",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No) == MessageBoxResult.Yes)
                ActOn(task,"arquivar");
        });
        button.ContextMenu = menu;
        menu.IsOpen = true;
    });

    private void QuickTitle_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; QuickAdd_Click(sender,e); }
    }

    private void QuickAdd_Click(object sender,RoutedEventArgs e)
    {
        QuickError.Visibility = Visibility.Collapsed;
        string title = QuickTitle.Text.Trim();
        string? hour = null;
        var first = title.Split(' ',2)[0];
        if (first.Contains(':') && char.IsDigit(first[0]))
        {
            if (!TimeOnly.TryParseExact(first, ["H:mm","HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            {
                ShowQuickError("Confira o horário. Exemplo: 09:30 Ler."); return;
            }
            hour = time.ToString("HH:mm",CultureInfo.InvariantCulture);
            title = title[first.Length..].Trim();
        }
        if (title.Length == 0) { ShowQuickError("Escreva o nome da tarefa."); return; }
        try
        {
            journal!.AddTask(title, pillar ?? "Pessoal", Today, hour, Today);
            QuickTitle.Clear();
            Refresh();
            QuickTitle.Focus();
        }
        catch (Exception ex) { ShowQuickError(ex.Message); }
    }

    private void ShowQuickError(string message)
    {
        QuickError.Text = message;
        QuickError.Visibility = Visibility.Visible;
        QuickTitle.Focus();
    }

    private void NewTask_Click(object sender,RoutedEventArgs e) => Run(() => OpenEditor(WeekScroll.IsVisible ? CalendarDay : Today));

    private void OpenEditor(DateOnly date, JournalTask? task = null, string initialTitle = "", bool focusDate = false)
    {
        var editor = new TaskEditorWindow(this,journal!,date,task,initialTitle, DashboardScroll.IsVisible ? pillar : null,focusDate);
        if (editor.ShowDialog() != true) return;
        if (DashboardScroll.IsVisible && pillar != null && !pillar.Equals(editor.Area.Text,StringComparison.OrdinalIgnoreCase))
            pillar = null;
        if (WeekScroll.IsVisible) selectedDate = editor.SavedDate;
        Refresh();
        Notify((task == null ? "Tarefa criada" : "Tarefa atualizada") + $" para {editor.SavedDate:dd/MM/yyyy}");
    }

    private void RenderSevenDays()
    {
        var start=Journal.CurrentWeekStart(CalendarDay);
        var end=start.AddDays(6);
        var tasks = journal!.TasksInRange(start,end);
        int completed = journal.DoneCountInRange(start,end);
        WeekRangeLabel.Text = start.ToString("d MMM",PtBr) + "  —  " + end.ToString("d MMM yyyy",PtBr);
        WeekSummary.Text = $"{tasks.Count} em aberto   ·   {completed} concluídas";
        var routine=journal.Plan();
        var deadlines=journal.Projects().Where(p=>!p.Done).ToLookup(p=>p.Deadline);
        DashboardWeekList.Children.Clear();
        for (int i = 0; i < 7; i++)
        {
            var day = start.AddDays(i);
            var items = tasks.Where(t => t.PlannedDate == day).ToList();
            var row = new DockPanel { Margin = new Thickness(0,7,0,0) };
            var add = new Button { Content = "＋", Style = (Style)FindResource("Flat"), FontSize=18,
                ToolTip = $"Adicionar tarefa em {day:dd/MM}", VerticalAlignment = VerticalAlignment.Top };
            AutomationProperties.SetName(add,$"Adicionar tarefa em {day:dd/MM}");
            add.Click += (_,_) => Run(() => OpenEditor(day));
            DockPanel.SetDock(add, Dock.Right);
            row.Children.Add(add);
            var dow = day.ToString("ddd",PtBr).ToUpper(PtBr).TrimEnd('.');
            var label = Label($"{dow}   {day:dd}",14, day == shownToday ? "#FFFFFF" : "#385944",true,new(0));
            var open=Tile($"Abrir {day:dd/MM/yyyy}",label,()=>SelectCalendarDay(day),day==shownToday ? AccentHex : "#F2F4EE");
            open.Width=92;open.Padding=new Thickness(9,8,0,8);open.VerticalAlignment=VerticalAlignment.Top;open.Margin=new(0,0,12,0);
            row.Children.Add(open);
            var agenda=new StackPanel();
            if(routine is not null && day>=routine.Start && day>=shownToday && day.DayOfWeek!=DayOfWeek.Sunday)
            {
                var link=StudyAction("Fila de estudos   →",()=>{
                    selectedCollectionId=routine.CollectionId;
                    trackDate=day;
                    Studies_Click(this,new RoutedEventArgs());
                    SelectPlanDate();
                });
                link.HorizontalAlignment=HorizontalAlignment.Left;
                link.Margin=new Thickness(0,3,0,10);
                agenda.Children.Add(link);
            }
            foreach(var due in deadlines[day])agenda.Children.Add(DeadlineLink(due));
            if (items.Count>0)
                agenda.Children.Add(new ItemsControl { ItemsSource=items,ItemTemplate=(DataTemplate)FindResource("PlanRow"),Margin=new Thickness(0,-7,8,0) });
            else if(agenda.Children.Count==0) agenda.Children.Add(Label(day.DayOfWeek == DayOfWeek.Sunday ? "Domingo livre" : "Sem tarefas abertas",13,"#69796D",false,new(0,10,0,7)));
            var done=journal.Tasks(day,"done");
            if(done.Count>0) agenda.Children.Add(new ItemsControl{ItemsSource=done,ItemTemplate=(DataTemplate)FindResource("DoneRow")});
            row.Children.Add(agenda);
            DashboardWeekList.Children.Add(new Border { Child=row, Padding=new Thickness(0,5,0,11), BorderBrush=Brush("#E2E6DF"), BorderThickness=new Thickness(0,0,0,1) });
        }
    }
}
