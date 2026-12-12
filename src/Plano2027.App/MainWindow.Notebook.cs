using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Plano2027.App;

public partial class MainWindow
{
    // Há um único documento em edição. Ao sair do diário a página é salva
    // antes de a captura de Hoje voltar a apontar para a data local.
    private DateOnly? loadedNoteDay;
    private bool loadingNote, noteDirty;
    private readonly DispatcherTimer noteTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };

    private void LoadNote(DateOnly day)
    {
        if (journal is null) return;
        var body = journal.Note(day);
        loadingNote = true;
        try
        {
            noteTimer.Stop();
            loadedNoteDay = day;
            NoteText.Text = DateNote.Text = body;
            if (day == shownToday) QuickNote.Text = body;
            DiaryHeading.Text = LongDate(day) + " de " + day.Year;
            SaveStatus.Text = QuickNoteStatus.Text = body.Length == 0 ? "Salvamento automático" : "Salvo";
            noteDirty = false;
        }
        finally { loadingNote = false; }
    }

    private void Note_Changed(object sender,TextChangedEventArgs e)
    {
        if (loadingNote || journal is null || loadedNoteDay is null) return;
        loadingNote = true;
        try
        {
            var body=((TextBox)sender).Text;
            if(sender!=NoteText) NoteText.Text=body;
            if(sender!=DateNote) DateNote.Text=body;
            if(sender!=QuickNote && loadedNoteDay==shownToday) QuickNote.Text=body;
            noteDirty = true;
            QuickNoteStatus.Text = SaveStatus.Text = "Salvando…";
            noteTimer.Stop();
            noteTimer.Start();
        }
        finally { loadingNote = false; }
    }

    private void SaveNote()
    {
        if (!noteDirty || loadingNote || journal is null || loadedNoteDay is not DateOnly day) return;
        noteTimer.Stop();
        try
        {
            journal.SaveNote(day, NoteText.Text);
            noteDirty = false;
            SaveStatus.Text = QuickNoteStatus.Text = "Salvo";
        }
        catch
        {
            SaveStatus.Text = QuickNoteStatus.Text = "Não salvo";
            throw;
        }
    }

    private void NoteDate_Changed(object sender,SelectionChangedEventArgs e)
    {
        if (loadingNote || journal is null) return;
        try
        {
            SaveNote();
            if (NoteDate.SelectedDate is not DateTime d) NoteDate.SelectedDate = (loadedNoteDay ?? shownToday).ToDateTime(TimeOnly.MinValue);
            else LoadNote(DateOnly.FromDateTime(d));
        }
        catch(Exception ex)
        {
            loadingNote = true;
            try { NoteDate.SelectedDate = loadedNoteDay?.ToDateTime(TimeOnly.MinValue); }
            finally { loadingNote = false; }
            Error(ex);
        }
    }

    private void EnsureTodayNote()
    {
        SaveNote();
        if (loadedNoteDay != shownToday) NoteDate.SelectedDate = shownToday.ToDateTime(TimeOnly.MinValue);
        if (loadedNoteDay != shownToday) throw new InvalidOperationException("Não foi possível carregar o diário de hoje.");
    }

    private void Diary_Click(object sender,RoutedEventArgs e) => Run(() =>
    {
        EnsureTodayNote();
        SetNavigation(DiaryNav);
        DiaryScroll.ScrollToTop();
        NoteText.Focus();
        NoteText.CaretIndex = NoteText.Text.Length;
    });

    private void ChangeNoteDay_Click(object sender,RoutedEventArgs e) => Run(() =>
    {
        int offset = ((Button)sender).Tag as string == "1" ? 1 : -1;
        NoteDate.SelectedDate = (loadedNoteDay ?? shownToday).AddDays(offset).ToDateTime(TimeOnly.MinValue);
    });

    private void Note_LostFocus(object sender,RoutedEventArgs e) => Run(SaveNote);
    private void SaveNote_Click(object sender,RoutedEventArgs e) => Run(() => {
        SaveNote();
        SaveStatus.Text = QuickNoteStatus.Text = "Salvo";
    });

    private void NoteTask_Click(object sender,RoutedEventArgs e) => Run(() =>
    {
        var field = DatePage.IsVisible ? DateNote : DiaryScroll.IsVisible ? NoteText : QuickNote;
        var title = (field.SelectionLength > 0 ? field.SelectedText : field.Text).Trim();
        if (title.Length == 0) { field.Focus(); return; }
        SaveNote();
        OpenEditor(loadedNoteDay ?? shownToday, initialTitle:title);
    });

    private void History_Click(object sender,RoutedEventArgs e) => Run(() => {
        SetNavigation(HistoryNav); RefreshHistory(); HistoryScroll.ScrollToTop();
    });

    private void HistoryDate_Changed(object sender,SelectionChangedEventArgs e) { if(IsLoaded) Run(RefreshHistory); }

    private void RefreshHistory()
    {
        if (journal is null) return;
        if (HistoryDate.SelectedDate is not DateTime d) { HistoryDate.SelectedDate = DateTime.Today; return; }
        static string Date(string? iso) => DateOnly.TryParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var parsed) ? parsed.ToString("dd/MM/yyyy", PtBr) : "—";
        var events = journal.History(DateOnly.FromDateTime(d));
        HistoryList.ItemsSource = events.Select(ev => new {
            ev.Kind, ev.Title,
            Details = ev.Kind switch {
                "Planejada" => $"Para {Date(ev.To)}   ·   registrada em {Date(ev.At)}",
                "Movida" => $"{Date(ev.From)}   →   {Date(ev.To)}",
                _ => $"Em {Date(ev.At)}   ·   prevista para {Date(ev.From)}"
            }
        }).ToList();
        HistoryEmpty.Visibility = events.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
