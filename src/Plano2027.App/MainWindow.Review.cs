using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Plano2027.Core;

namespace Plano2027.App;

public partial class MainWindow
{
    private DateOnly? activeReviewWeekStart;

    private void Review_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        SetNavigation(ReviewNav);
        RefreshReview();
        ReviewScroll.ScrollToTop();
    });

    private WeeklyReview? LoadActiveReview()
    {
        if (journal is null) return null;
        if (activeReviewWeekStart is DateOnly ws)
        {
            var found = journal.GetWeeklyReview(ws);
            if (found is not null) return found;
        }
        return journal.GetWeeklyReview(Journal.NextReviewWeekStart(shownToday))
            ?? journal.GetWeeklyReview(Journal.CurrentWeekStart(shownToday))
            ?? journal.LatestWeeklyReview();
    }

    private void RefreshReview()
    {
        if (journal is null || ReviewScroll.Visibility != Visibility.Visible) return;

        ReviewDayHint.Text = shownToday.DayOfWeek == DayOfWeek.Sunday
            ? "Planeje de segunda a sábado. Domingo fica livre."
            : "Escolha os horários e confira os blocos antes de adicionar à agenda. Domingo fica livre.";

        var review = LoadActiveReview();
        if (review is null)
        {
            var next = Journal.NextReviewWeekStart(shownToday);
            ReviewWeekLabel.Text = $"Próxima semana sugerida: {next:dd/MM/yyyy} a {next.AddDays(6):dd/MM/yyyy}";
            ReviewEmpty.Visibility = Visibility.Visible;
            ReviewContentGrid.Visibility = Visibility.Collapsed;
            return;
        }

        activeReviewWeekStart = review.WeekStart;
        ReviewWeekLabel.Text = $"Semana de {review.WeekStart:dd/MM/yyyy} a {review.WeekEnd:dd/MM/yyyy} · gerado em {review.GeneratedDate:dd/MM/yyyy} ({review.Source})";
        ReviewEmpty.Visibility = Visibility.Collapsed;
        ReviewContentGrid.Visibility = Visibility.Visible;

        ReviewSummary.Text = review.Summary;
        ReviewOutcomes.Children.Clear();
        foreach (var outcome in review.Outcomes)
            ReviewOutcomes.Children.Add(Label("• " + outcome, 13, "#263E2F", false, new(0, 2, 0, 2)));

        ReviewBlocksPanel.Children.Clear();
        if (review.Blocks.Count == 0)
        {
            ReviewBlocksPanel.Children.Add(Label("Nenhum bloco sugerido — cadastre uma planta no Jardim ou avalie um pilar no radar se quiser sugestões automáticas.", 13, "#596258", false, new(0, 4, 0, 4)));
        }
        else
        {
            foreach (var block in review.Blocks)
            {
                var card = new Border
                {
                    Background = Brush(block.AppliedTaskId is not null ? "#E8EDDF" : "#FAF8F4"),
                    BorderBrush = Brush("#DED8CD"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(11, 9, 11, 9),
                    Margin = new Thickness(0, 0, 0, 8)
                };
                var row = new DockPanel();
                var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(actions, Dock.Right);
                if (block.AppliedTaskId is not null)
                {
                    actions.Children.Add(Label("Já aplicado na agenda", 12, "#445D3A", true, new(8, 0, 0, 0)));
                }
                else
                {
                    var edit = new Button { Content = "Editar", Style = (Style)FindResource("Quiet"), Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(9, 5, 9, 5) };
                    AutomationProperties.SetName(edit, $"Editar bloco {block.Title}");
                    edit.Click += (_, _) => Run(() => EditReviewBlock(block));
                    actions.Children.Add(edit);
                }
                row.Children.Add(actions);

                var left = new StackPanel();
                string dayName = block.PlannedDate.ToString("ddd dd/MM", PtBr);
                string header = $"{dayName} · {(block.Time ?? "Sem horário")} ({block.DurationMinutes} min) · {block.Title}";
                if (block.AppliedTaskId is null)
                {
                    var check = new CheckBox
                    {
                        IsChecked = block.Accepted,
                        Content = new TextBlock { Text = header, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap }
                    };
                    AutomationProperties.SetName(check, $"Aceitar {header}");
                    check.Checked += (_, _) => Run(() => { journal!.SetReviewBlockAccepted(block.Id, true); ReviewNotice.Text = ""; });
                    check.Unchecked += (_, _) => Run(() => { journal!.SetReviewBlockAccepted(block.Id, false); ReviewNotice.Text = ""; });
                    left.Children.Add(check);
                }
                else
                {
                    left.Children.Add(Label(header, 14, "#263E2F", true, new(0)));
                }
                string meta = $"{block.Area}" + (string.IsNullOrWhiteSpace(block.PlantLabel) ? "" : $" · Planta: {block.PlantLabel}") +
                    (string.IsNullOrWhiteSpace(block.Rationale) ? "" : $" · {block.Rationale}");
                left.Children.Add(Label(meta, 12, "#596258", false, new(0, 3, 0, 0)));
                row.Children.Add(left);
                card.Child = row;
                ReviewBlocksPanel.Children.Add(card);
            }
        }

        bool hasPendingBlocks = review.Blocks.Any(b => b.AppliedTaskId is null);
        SelectAllReviewBlocks.IsEnabled = hasPendingBlocks;
        ApplyReviewButton.IsEnabled = hasPendingBlocks;

        ReviewLeisurePanel.Children.Clear();
        static string ShelfCopy(string s) => s.Replace("no Dump","na Estante").Replace("do Dump","da Estante").Replace("aba Dump","aba Estante");
        foreach (var item in review.Leisure)
        {
            string kindLabel = item.Kind switch { DumpKind.Livro => "Livro", DumpKind.Filme => "Filme", _ => "Série" };
            var box = new Border
            {
                Background = Brush("#FAF8F4"),
                BorderBrush = Brush("#E1DBD0"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var stack = new StackPanel();
            string headline = item.FromDump ? $"{kindLabel}: {item.Title}" : $"{kindLabel}: nada ativo na Estante";
            stack.Children.Add(Label(headline, 14, "#263E2F", true, new(0)));
            stack.Children.Add(Label(ShelfCopy(item.DurationLabel), 12, "#526A52", false, new(0, 2, 0, 0)));
            stack.Children.Add(Label(ShelfCopy(item.Reason), 12, "#596258", false, new(0, 2, 0, 0)));
            box.Child = stack;
            ReviewLeisurePanel.Children.Add(box);
        }

        ReviewPendingPanel.Children.Clear();
        if (review.Pending.Count == 0)
        {
            ReviewPendingPanel.Children.Add(Label("Nenhuma pendência aberta antes desta semana.", 13, "#596258", false, new(0)));
        }
        else
        {
            foreach (var p in review.Pending)
            {
                ReviewPendingPanel.Children.Add(Label($"• {p.Title} ({p.Area}, de {p.PlannedDate:dd/MM}) → {p.Suggestion}", 13, "#263E2F", false, new(0, 2, 0, 4)));
            }
        }

        ReviewNotes.Text = review.Notes;
    }

    private void GenerateReview_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        if (!int.TryParse(ReviewStartHour.Text.Trim(), NumberStyles.None, PtBr, out int startHour))
            throw new ArgumentException("Informe a hora inicial como número inteiro.");
        if (!int.TryParse(ReviewEndHour.Text.Trim(), NumberStyles.None, PtBr, out int endHour))
            throw new ArgumentException("Informe a hora final como número inteiro.");
        if (!int.TryParse(ReviewBlockMinutes.Text.Trim(), NumberStyles.None, PtBr, out int blockMinutes))
            throw new ArgumentException("Informe a duração do bloco em minutos.");
        if (!int.TryParse(ReviewLeisureMinutes.Text.Trim(), NumberStyles.None, PtBr, out int leisureMinutes))
            throw new ArgumentException("Informe a janela de lazer em minutos.");

        var review = journal!.GenerateLocalWeeklyReview(
            shownToday,
            new LocalReviewOptions(startHour, endHour, blockMinutes, leisureMinutes));
        activeReviewWeekStart = review.WeekStart;
        RefreshReview();
        ReviewNotice.Text = $"Rascunho local gerado para {review.WeekStart:dd/MM} a {review.WeekEnd:dd/MM}. Nada foi agendado.";
    });

    private void EditReviewBlock(WeeklyReviewBlock block)
    {
        var fields = new StackPanel { Margin = new Thickness(22) };
        fields.Children.Add(Label("Editar bloco sugerido", 20, "#263E2F", true, new(0, 0, 0, 8), "Georgia"));

        TextBox Input(string caption, string initial)
        {
            fields.Children.Add(Label(caption, 13, "#263E2F", false, new(0, 6, 0, 3)));
            var box = new TextBox { Text = initial };
            AutomationProperties.SetName(box, caption);
            fields.Children.Add(box);
            return box;
        }

        var titleBox = Input("Título", block.Title);
        var areaBox = Input("Área", block.Area);
        fields.Children.Add(Label("Data", 13, "#263E2F", false, new(0, 6, 0, 3)));
        var datePicker = new DatePicker { SelectedDate = block.PlannedDate.ToDateTime(TimeOnly.MinValue) };
        AutomationProperties.SetName(datePicker, "Data do bloco");
        fields.Children.Add(datePicker);
        var timeBox = Input("Horário (HH:mm ou vazio)", block.Time ?? "");
        var durBox = Input("Duração (minutos)", block.DurationMinutes.ToString(PtBr));

        var save = new Button { Content = "Salvar bloco", Style = (Style)FindResource("Primary"), IsDefault = true, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
        fields.Children.Add(save);
        var dialog = GardenDialog("Editar bloco", fields);
        save.Click += (_, _) => Run(() =>
        {
            if (datePicker.SelectedDate is not DateTime dt) throw new ArgumentException("Escolha a data do bloco.");
            if (!int.TryParse(durBox.Text.Trim(), NumberStyles.None, PtBr, out int dur)) throw new ArgumentException("Informe a duração em minutos.");
            journal!.UpdateReviewBlock(block.Id, DateOnly.FromDateTime(dt), timeBox.Text, dur, titleBox.Text, areaBox.Text);
            dialog.DialogResult = true;
        });
        if (dialog.ShowDialog() == true)
        {
            RefreshReview();
            ReviewNotice.Text = "Bloco atualizado no rascunho. Nada foi agendado.";
        }
    }

    private void SelectAllReviewBlocks_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        var review = LoadActiveReview() ?? throw new InvalidOperationException("Gere um rascunho local primeiro.");
        foreach (var b in review.Blocks.Where(b => !b.Accepted && b.AppliedTaskId is null))
            journal!.SetReviewBlockAccepted(b.Id, true);
        RefreshReview();
        ReviewNotice.Text = "Blocos marcados para revisão. Clique em Aplicar blocos aceitos para confirmar na agenda.";
    });

    private void ApplyReview_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        var review = LoadActiveReview() ?? throw new InvalidOperationException("Gere um rascunho local primeiro.");
        var preview = journal!.PreviewApplyWeeklyReview(review.WeekStart);
        if (preview.ToCreate.Count == 0 && preview.AlreadyApplied.Count == 0 && preview.Conflicts.Count == 0)
        {
            ReviewNotice.Text = "Marque pelo menos um bloco para aplicar na agenda.";
            return;
        }

        var fields = new StackPanel { Margin = new Thickness(22) };
        fields.Children.Add(Label("Aplicar blocos na agenda", 20, "#263E2F", true, new(0, 0, 0, 6), "Georgia"));
        fields.Children.Add(Label($"{preview.ToCreate.Count} bloco(s) novo(s) serão criados na agenda.", 13, "#263E2F", true, new(0, 0, 0, 6)));
        foreach (var b in preview.ToCreate.Take(6))
            fields.Children.Add(Label($"• {b.PlannedDate:dd/MM} {(b.Time ?? "Sem horário")} · {b.Title}", 12, "#526A52", false, new(0, 1, 0, 1)));
        if (preview.ToCreate.Count > 6)
            fields.Children.Add(Label($"... e mais {preview.ToCreate.Count - 6} bloco(s).", 12, "#526A52", false, new(0, 2, 0, 2)));

        if (preview.AlreadyApplied.Count > 0)
            fields.Children.Add(Label($"{preview.AlreadyApplied.Count} bloco(s) já estavam aplicados e não serão duplicados.", 12, "#596258", false, new(0, 6, 0, 0)));

        if (preview.Conflicts.Count > 0)
        {
            fields.Children.Add(Label($"{preview.Conflicts.Count} conflito(s) detectado(s) — serão ignorados para evitar sobreposição:", 12, "#8A4331", true, new(0, 6, 0, 2)));
            foreach (var c in preview.Conflicts.Take(4))
                fields.Children.Add(Label($"• {c.Block.PlannedDate:dd/MM} {c.Block.Time} ({c.Block.Title}) conflita com {c.ExistingTime} {c.ExistingTaskTitle}", 12, "#8A4331", false, new(0, 1, 0, 1)));
        }

        var confirm = new Button { Content = "Confirmar e criar tarefas", Style = (Style)FindResource("Primary"), IsDefault = true, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
        fields.Children.Add(confirm);
        var dialog = GardenDialog("Confirmar aplicação na agenda", fields);
        confirm.Click += (_, _) => dialog.DialogResult = true;
        if (dialog.ShowDialog() != true) return;

        var result = journal.ApplyWeeklyReview(review.WeekStart, Today);
        Refresh();
        ReviewNotice.Text = $"{result.Created} tarefa(s) criada(s) na agenda; {result.AlreadyApplied} já aplicada(s); {result.Conflicts.Count} conflito(s) preservado(s).";
    });

    private void SaveReviewNotes_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        var review = LoadActiveReview() ?? throw new InvalidOperationException("Gere um rascunho local primeiro.");
        journal!.SaveReviewNotes(review.WeekStart, ReviewNotes.Text);
        ReviewNotice.Text = "Notas da revisão salvas localmente.";
    });
}
