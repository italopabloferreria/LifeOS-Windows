using Microsoft.Win32;
using Plano2027.Core;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Plano2027.App;

public partial class MainWindow : Window
{
#if LIFEOS_PREVIEW
    private readonly string configDir = Environment.GetEnvironmentVariable("PLANO2027_TEST_PROFILE")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LifeOS", "Demonstracao-04");
#else
    private readonly string configDir = "";
#endif
    private string ConfigFile => Path.Combine(configDir,"config.json");
    private sealed record Settings(string DataDirectory);
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);
    private DateOnly shownToday = Today;
    private Journal? journal;
    private readonly DispatcherTimer noticeTimer = new() { Interval = TimeSpan.FromSeconds(2.6) };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(20) };

    public MainWindow()
    {
        InitializeComponent();
        // Três composições em cache mantêm o sol redondo sem redesenhar a cada pixel.
        var landscapes = new Dictionary<double, System.Windows.Media.Brush>();
        Landscape.SizeChanged += (_,e) => {
            if (e.NewSize.Height <= 0) return;
            var scale = e.NewSize.Width * 184 / (1000 * e.NewSize.Height);
            double key = scale < .85 ? .70 : scale > 1.16 ? 1.30 : 1;
            if (!landscapes.TryGetValue(key,out var brush)) landscapes[key] = brush = Hillside.Create(key);
            Landscape.Background = brush;
        };
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        SizeChanged += (_,_) => {
            RailWidth.Width = new GridLength(ActualWidth < 1060 ? 180 : 205);
            DaySheet.Margin = ActualWidth < 1060 ? new Thickness(21,20,21,26) : new Thickness(36,28,36,32);
            ColumnGap.Width = new GridLength(ActualWidth < 1060 ? 21 : 35);
        };
        try
        {
#if !LIFEOS_PREVIEW
            configDir = UserProfile.OpenDirectory();
#endif
            Directory.CreateDirectory(configDir);
            InitAppearance();
            InitAssistant();
#if LIFEOS_PREVIEW
            Title = "LifeOS  ·  Demonstração — dados fictícios";
            RestoreButton.Visibility = SwitchFolder.Visibility = Visibility.Collapsed;
            FolderHint.Text = "Perfil de demonstração separado. Troca de pasta e restauração estão desativadas nesta prévia.";
            var path = Path.Combine(configDir,"dados","plano2027.sqlite");
            bool firstRun = !File.Exists(path);
            journal = new Journal(path);
            if (firstRun) DemoNotebook.Populate(journal,shownToday);
#else
            var folder = File.Exists(ConfigFile) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(ConfigFile))?.DataDirectory : null;
            journal = new Journal(Path.Combine(UserProfile.WritablePath(folder ?? Path.Combine(configDir,"dados")),"plano2027.sqlite"));
#endif
            noticeTimer.Tick += (_,_) => { noticeTimer.Stop(); NoticePanel.Visibility = Visibility.Collapsed; };
            noteTimer.Tick += (_,_) => { noteTimer.Stop(); Run(SaveNote); };
            HistoryDate.SelectedDate = DateTime.Today;
            NoteDate.SelectedDate = DateTime.Today;
            SetNavigation(DashboardNav);
            Refresh();
#if !LIFEOS_PREVIEW
            if(!File.Exists(TourMarker)) ShowTour();
#endif
            timer.Tick += (_,_) => Run(() => UpdateClock(Today));
            timer.Start();
            Activated += (_,_) => Run(() => UpdateClock(Today));
        }
        catch(Exception ex)
        {
            MessageBox.Show("Não foi possível abrir o caderno.\n\n"+ex.Message,"LifeOS",MessageBoxButton.OK,MessageBoxImage.Error);
            Loaded += (_,_) => Close();
        }
    }

    private static void Error(Exception ex) => MessageBox.Show(ex.Message,"LifeOS",MessageBoxButton.OK,MessageBoxImage.Warning);
    private void Run(Action a) { try { a(); } catch(Exception ex) { Error(ex); } }
    private static System.Windows.Media.Brush Brush(string color) =>
        (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(color)!;

    private static string LongDate(DateOnly date)
    {
        var text = date.ToString("dddd, d 'de' MMMM", PtBr);
        return char.ToUpper(text[0],PtBr) + text[1..];
    }

    internal void UpdateClock(DateOnly date)
    {
        if (date == shownToday)
        {
            if (DashboardScroll.IsVisible) RefreshNext();
            return;
        }
        SaveNote();
        var previous = shownToday;
        shownToday = date;
        ClearPrivateContext();
        if(rhythmDay==previous) rhythmDay=null;
        if(trackDate==previous) trackDate=null;
        if(selectedDate==previous)selectedDate=null;
        if(!pomodoroRunning && pomodoroElapsedSeconds==0){timerDay=null;pomodoroPdf=null; FocusActions.Visibility=Visibility.Collapsed;}
        if (loadedNoteDay == previous) NoteDate.SelectedDate = date.ToDateTime(TimeOnly.MinValue);
        if (HistoryDate.SelectedDate == previous.ToDateTime(TimeOnly.MinValue)) HistoryDate.SelectedDate = date.ToDateTime(TimeOnly.MinValue);
        Refresh();
    }

    private void Notify(string text)
    {
        Notice.Text = text;
        NoticePanel.Visibility = Visibility.Visible;
        noticeTimer.Stop();
        noticeTimer.Start();
    }

    private void ResetWorkspace()
    {
        ClearPrivateContext();AskText.Clear();AiKey.Clear();showYear=false;
        rhythmDay=null; moodMap=false; studyTab=0;
        FilterAreas.ContextMenu = null;
        pillar = gardenPillar = null;
        selectedDate=null; calendarView=2; DateTask.Clear();draftDate=null;drafts.Clear();
        QuickTitle.Clear();
        QuickError.Visibility = Visibility.Collapsed;
        FocusTimerLink.Visibility = Visibility.Collapsed;
    }

    private void Refresh()
    {
        if (journal is null) return;
        if (DashboardScroll.Visibility == Visibility.Visible) RefreshToday();
        if (WeekScroll.Visibility == Visibility.Visible) RenderWeek();
        if (AssistantScroll.Visibility==Visibility.Visible) RenderProjects();
        if (HistoryScroll.Visibility == Visibility.Visible) RefreshHistory();
        if (DataScroll.Visibility == Visibility.Visible) DataPath.Text = journal.DatabasePath;
        if(RhythmScroll.IsVisible) RefreshRhythm();
        RefreshGarden();
        RefreshStudies();
        RefreshDump();
        RefreshReview();
    }

    private void SetNavigation(Button active)
    {
        NoticePanel.Visibility = Visibility.Collapsed;
        if(AssistantScroll.Visibility==Visibility.Visible && active!=AssistantNav)ClearPrivateContext();
        (Button Button, ScrollViewer Page)[] routes = [
            (AssistantNav,AssistantScroll),(DashboardNav, DashboardScroll), (WeekNav, WeekScroll), (DiaryNav, DiaryScroll),
            (HistoryNav, HistoryScroll), (GardenNav, GardenScroll), (StudiesNav, StudiesScroll), (RhythmNav,RhythmScroll),
            (DumpNav, DumpScroll), (ReviewNav, ReviewScroll), (DataNav, DataScroll),(SettingsNav,SettingsScroll)];
        foreach (var (button, page) in routes)
        {
            bool selected = button == active;
            page.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            button.Background = selected ? Brush(SoftHex) : System.Windows.Media.Brushes.Transparent;
            button.Foreground = selected ? Brush(AccentHex) : Brush("#44584C");
            button.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (TourLayer.Visibility==Visibility.Visible)
        {
            if(e.Key is Key.Escape or Key.Left or Key.Right)
            {
                e.Handled=true;
                if(!e.IsRepeat) {
                    if(e.Key==Key.Escape) CloseTour();
                    else if(e.Key==Key.Left) TourBack_Click(sender,e);
                    else TourNext_Click(sender,e);
                }
            }
            else if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) e.Handled=true;
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        switch (e.Key)
        {
            case Key.N: NewTask_Click(sender,e); break;
            case Key.D: Diary_Click(sender,e); break;
            case Key.D1: Dashboard_Click(sender,e); break;
            case Key.D2: Week_Click(sender,e); break;
            case Key.S when DiaryScroll.IsVisible || DashboardScroll.IsVisible || DatePage.IsVisible: SaveNote_Click(sender,e); break;
            default: return;
        }
        e.Handled=true;
    }

    private void Data_Click(object sender,RoutedEventArgs e) => Run(() => {
        SetNavigation(DataNav); DataPath.Text = journal!.DatabasePath;
    });

    private void Import_Click(object sender,RoutedEventArgs e) => Run(() => { var d=new OpenFileDialog {Filter="CSV (*.csv)|*.csv"}; if(d.ShowDialog()!=true) return; int n=journal!.ImportCsv(d.FileName,Today); Refresh(); MessageBox.Show($"{n} tarefa(s) importada(s). Linhas já importadas foram ignoradas."); });
    private void Backup_Click(object sender,RoutedEventArgs e) => Run(() => { SaveNote(); var d=new SaveFileDialog {Filter="Backup SQLite (*.sqlite)|*.sqlite",FileName="plano2027-backup.sqlite",OverwritePrompt=false}; if(d.ShowDialog()!=true) return; journal!.Backup(UserProfile.WritablePath(d.FileName)); MessageBox.Show("Backup criado e validado."); });
    private void Restore_Click(object sender,RoutedEventArgs e) => Run(() => { var d=new OpenFileDialog {Filter="Backup SQLite (*.sqlite;*.db)|*.sqlite;*.db|Todos os arquivos|*.*"}; if(d.ShowDialog()!=true) return; if(MessageBox.Show("Restaurar substituirá a base ativa. Uma cópia da base atual será mantida ao lado dela. Continuar?","Confirmar restauração",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes) return; SaveNote(); var previous=journal!.Restore(d.FileName); ResetWorkspace(); ResetDumpForm(); activeReviewWeekStart=null; ResetStudiesSelection(); if(loadedNoteDay is DateOnly day) LoadNote(day); Refresh(); MessageBox.Show("Restauração concluída. Base anterior preservada em:\n"+previous,"LifeOS"); });
    private void Folder_Click(object sender,RoutedEventArgs e) => Run(() => { var d=new OpenFolderDialog {Title="Escolha a pasta dos dados do LifeOS"}; if(d.ShowDialog()!=true) return; SaveNote(); var next=new Journal(Path.Combine(UserProfile.WritablePath(d.FolderName),"plano2027.sqlite")); Directory.CreateDirectory(configDir); var temp=ConfigFile+".tmp"; File.WriteAllText(temp,JsonSerializer.Serialize(new Settings(d.FolderName))); File.Move(temp,ConfigFile,true); journal=next; ResetWorkspace(); ResetDumpForm(); activeReviewWeekStart=null;  ResetStudiesSelection(); if(loadedNoteDay is DateOnly day) LoadNote(day); Refresh(); MessageBox.Show("Pasta de dados selecionada. Os dados da pasta anterior não foram movidos nem apagados.","LifeOS"); });
    private void Example_Click(object sender,RoutedEventArgs e) => Run(() => { if(MessageBox.Show("Adicionar duas tarefas fictícias ao banco atual?", "Exemplo fictício",MessageBoxButton.YesNo)!=MessageBoxResult.Yes) return; journal!.AddTask("Organizar a semana","Pessoal",Today,"09:00",Today); journal.AddTask("Ler algumas páginas","Pessoal",Today,"18:00",Today); Refresh(); });
    private void Window_Closing(object? sender,System.ComponentModel.CancelEventArgs e) { try { SaveNote(); aiCancellation?.Cancel(); timer.Stop(); noticeTimer.Stop(); noteTimer.Stop(); StopPomodoroTimer(); } catch(Exception ex) { Error(ex); e.Cancel=true; timer.Start(); } }
}
