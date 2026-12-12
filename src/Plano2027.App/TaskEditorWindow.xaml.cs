using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Plano2027.Core;

namespace Plano2027.App;

public partial class TaskEditorWindow : Window
{
    private sealed record PlantOption(string? Id, string Label);
    private readonly Journal journal;
    private readonly JournalTask? original;
    public DateOnly SavedDate { get; private set; }

    public TaskEditorWindow(Window owner, Journal db, DateOnly day, JournalTask? task, string title, string? area, bool focusDate)
    {
        InitializeComponent();
        Owner = owner;
        journal = db;
        original = task;
        MaxHeight = Math.Max(300, SystemParameters.WorkArea.Height - 48);
        Title = Heading.Text = task == null ? "Nova tarefa" : focusDate ? "Reagendar tarefa" : "Editar tarefa";
        Cancel.Style = (Style)owner.FindResource("Flat");
        Save.Style = (Style)owner.FindResource("Primary");
        SetToday.Style = SetTomorrow.Style = (Style)owner.FindResource("Quiet");
        if (task != null) Save.Content = "Salvar alterações";
        TaskTitle.Text = task?.Title ?? title;
        TaskTime.Text = task?.Time ?? "";
        TaskDate.SelectedDate = day.ToDateTime(TimeOnly.MinValue);
        var areas = db.Areas();
        if (!areas.Contains("Pessoal",StringComparer.OrdinalIgnoreCase)) areas.Insert(0,"Pessoal");
        Area.ItemsSource = areas;
        Area.Text = task?.Area ?? area ?? "Pessoal";
        var plants = db.Garden().Select(p => new PlantOption(p.Id,$"{p.Subject} · {p.Bed}")).ToList();
        if (plants.Count == 0) PlantField.Visibility = Visibility.Collapsed;
        plants.Insert(0,new(null,"Sem vínculo"));
        TaskPlant.ItemsSource = plants;
        TaskPlant.SelectedItem = plants.FirstOrDefault(p=>p.Id == task?.PlantId) ?? plants[0];
        Loaded += (_,_) => {
            if (focusDate) TaskDate.Focus();
            else { TaskTitle.Focus(); TaskTitle.CaretIndex = TaskTitle.Text.Length; }
        };
    }

    private void PickDay_Click(object sender,RoutedEventArgs e) =>
        TaskDate.SelectedDate = DateTime.Today.AddDays(sender == SetTomorrow ? 1 : 0);

    private void Save_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            // Confirma o texto digitado no DatePicker mesmo ao enviar com Enter.
            Save.Focus();
            if (!DateTime.TryParse(TaskDate.Text,CultureInfo.GetCultureInfo("pt-BR"),DateTimeStyles.None,out var date))
                throw new ArgumentException("Escolha uma data válida.");
            SavedDate = DateOnly.FromDateTime(date);
            string hour = TaskTime.Text.Trim();
            if (hour.Length > 0)
            {
                if (!TimeOnly.TryParseExact(hour, ["HH:mm","H:mm"],CultureInfo.InvariantCulture,DateTimeStyles.None,out var parsed))
                    throw new ArgumentException("Confira o horário. Exemplo: 09:30.");
                hour = parsed.ToString("HH:mm",CultureInfo.InvariantCulture);
            }
            var plant = (TaskPlant.SelectedItem as PlantOption)?.Id;
            var today = DateOnly.FromDateTime(DateTime.Today);
            if (original == null) journal.AddTask(TaskTitle.Text,Area.Text,SavedDate,hour,today,null,plant);
            else journal.EditOpenTask(original.Id,TaskTitle.Text,Area.Text,SavedDate,hour,plant,today);
            DialogResult = true;
        }
        catch(Exception ex) { Validation.Text = ex.Message; Validation.Visibility = Visibility.Visible; }
    }
}
