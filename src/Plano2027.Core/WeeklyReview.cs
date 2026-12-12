using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Plano2027.Core;

public sealed record LocalReviewOptions(
    int StudyStartHour = 8,
    int StudyEndHour = 21,
    int BlockMinutes = 60,
    int LeisureWindowMinutes = 120,
    int MaxBlocksPerDay = 2,
    DateOnly? TargetWeekStart = null);

public sealed record WeeklyReviewBlock(
    string Id,
    DateOnly WeekStart,
    string ItemKey,
    DateOnly PlannedDate,
    string? Time,
    int DurationMinutes,
    string Title,
    string Area,
    string? PlantId,
    string? PlantLabel,
    string Rationale,
    bool Accepted,
    long? AppliedTaskId);

public sealed record WeeklyLeisureSuggestion(
    DumpKind Kind,
    string? DumpItemId,
    string Title,
    bool FromDump,
    string DurationLabel,
    string Reason,
    bool? FitsWindow);

public sealed record WeeklyPendingSuggestion(
    long TaskId,
    string Title,
    string Area,
    DateOnly OriginalDate,
    DateOnly PlannedDate,
    string Suggestion);

public sealed record WeeklyReview(
    DateOnly WeekStart,
    DateOnly WeekEnd,
    DateOnly GeneratedDate,
    string Source,
    string Summary,
    List<string> Outcomes,
    List<WeeklyLeisureSuggestion> Leisure,
    List<WeeklyPendingSuggestion> Pending,
    List<WeeklyReviewBlock> Blocks,
    string Notes);

public sealed record WeeklyReviewConflict(
    WeeklyReviewBlock Block,
    string ExistingTaskTitle,
    string ExistingTime);

public sealed record WeeklyReviewApplyPreview(
    List<WeeklyReviewBlock> ToCreate,
    List<WeeklyReviewBlock> AlreadyApplied,
    List<WeeklyReviewConflict> Conflicts);

public sealed record WeeklyReviewApplyResult(
    int Created,
    int AlreadyApplied,
    List<WeeklyReviewConflict> Conflicts);

public sealed partial class Journal
{
    private const string WeeklyReviewSchema = """
        CREATE TABLE IF NOT EXISTS weekly_reviews(
          week_start TEXT PRIMARY KEY NOT NULL,
          generated_date TEXT NOT NULL,
          source TEXT NOT NULL DEFAULT 'local',
          summary TEXT NOT NULL DEFAULT '',
          outcomes_json TEXT NOT NULL DEFAULT '[]',
          leisure_json TEXT NOT NULL DEFAULT '[]',
          pending_json TEXT NOT NULL DEFAULT '[]',
          notes TEXT NOT NULL DEFAULT ''
        );
        CREATE TABLE IF NOT EXISTS weekly_review_items(
          id TEXT PRIMARY KEY NOT NULL,
          week_start TEXT NOT NULL REFERENCES weekly_reviews(week_start) ON DELETE CASCADE,
          item_key TEXT NOT NULL,
          planned_date TEXT NOT NULL,
          time TEXT,
          duration_minutes INTEGER NOT NULL CHECK(duration_minutes BETWEEN 15 AND 480),
          title TEXT NOT NULL,
          area TEXT NOT NULL,
          plant_id TEXT REFERENCES garden_plants(id) ON DELETE SET NULL,
          rationale TEXT NOT NULL DEFAULT '',
          accepted INTEGER NOT NULL DEFAULT 0 CHECK(accepted IN (0,1)),
          applied_task_id INTEGER REFERENCES tasks(id) ON DELETE SET NULL,
          UNIQUE(week_start, item_key)
        );
        """;

    public static DateOnly CurrentWeekStart(DateOnly day) =>
        day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    public static DateOnly NextReviewWeekStart(DateOnly referenceDate) =>
        referenceDate.DayOfWeek == DayOfWeek.Sunday
            ? referenceDate.AddDays(1)
            : referenceDate.AddDays(8 - (int)referenceDate.DayOfWeek);

    private static string ReviewImportKey(DateOnly weekStart, string itemKey) =>
        $"review:{Day(weekStart)}:{itemKey}";

    private static bool TryMinutes(string? hhmm, out int totalMinutes)
    {
        totalMinutes = 0;
        if (string.IsNullOrWhiteSpace(hhmm)) return false;
        if (!TimeOnly.TryParseExact(hhmm.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
            return false;
        totalMinutes = t.Hour * 60 + t.Minute;
        return true;
    }

    private static string FormatMinutes(int totalMinutes) =>
        $"{totalMinutes / 60:00}:{totalMinutes % 60:00}";

    private static string SlugKey(string text)
    {
        var chars = text.Trim().ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray();
        var joined = new string(chars).Trim('-');
        return joined.Length == 0 ? "foco" : (joined.Length > 32 ? joined[..32] : joined);
    }

    public WeeklyReview GenerateLocalWeeklyReview(DateOnly referenceDate, LocalReviewOptions? options = null)
    {
        options ??= new LocalReviewOptions();
        if (options.StudyStartHour is < 0 or > 22) throw new ArgumentException("A hora inicial deve ficar entre 0 e 22.");
        if (options.StudyEndHour <= options.StudyStartHour || options.StudyEndHour > 23) throw new ArgumentException("A hora final deve ser maior que a inicial e até 23.");
        if (options.BlockMinutes is < 15 or > 240) throw new ArgumentException("A duração do bloco deve ficar entre 15 e 240 minutos.");
        if (options.LeisureWindowMinutes is < 30 or > 360) throw new ArgumentException("A janela de lazer deve ficar entre 30 e 360 minutos.");
        if (options.MaxBlocksPerDay is < 1 or > 6) throw new ArgumentException("Use entre 1 e 6 blocos por dia.");

        var weekStart = options.TargetWeekStart ?? NextReviewWeekStart(referenceDate);
        if (weekStart.DayOfWeek != DayOfWeek.Monday)
            throw new ArgumentException("A semana da revisão deve começar na segunda-feira.");
        var weekEnd = weekStart.AddDays(6);

        var plants = Garden().Where(p => p.Completed < p.Goal).ToList();
        var ratings = PillarRatings();
        var dump = Dump();

        using var c = Open();
        using var tx = c.BeginTransaction();

        var existingOpenByDay = new Dictionary<DateOnly, List<(int Start, int End)>>();
        using (var q = Command(c, "SELECT planned_date,time FROM tasks WHERE status='open' AND planned_date BETWEEN $s AND $e", ("$s", Day(weekStart)), ("$e", Day(weekEnd))))
        {
            q.Transaction = tx;
            using var r = q.ExecuteReader();
            while (r.Read())
            {
                var d = DateOnly.ParseExact(r.GetString(0), "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var tm = r.IsDBNull(1) ? null : r.GetString(1);
                if (TryMinutes(tm, out int m))
                {
                    if (!existingOpenByDay.TryGetValue(d, out var list)) existingOpenByDay[d] = list = [];
                    list.Add((m, m + 60));
                }
            }
        }

        var pending = new List<WeeklyPendingSuggestion>();
        using (var q = Command(c, "SELECT t.id,t.title,a.name,t.original_date,t.planned_date FROM tasks t JOIN areas a ON a.id=t.area_id WHERE t.status='open' AND t.planned_date<$ws ORDER BY t.planned_date,t.id LIMIT 12", ("$ws", Day(weekStart))))
        {
            q.Transaction = tx;
            using var r = q.ExecuteReader();
            while (r.Read())
            {
                var orig = DateOnly.ParseExact(r.GetString(3), "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var plan = DateOnly.ParseExact(r.GetString(4), "yyyy-MM-dd", CultureInfo.InvariantCulture);
                int age = referenceDate.DayNumber - plan.DayNumber;
                string suggestion = age >= 14 ? "Considerar arquivar" : age >= 4 ? "Reavaliar ou adiar" : "Encaixar na semana";
                pending.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), orig, plan, suggestion));
            }
        }

        int recentDoneCount;
        using (var q = Command(c, "SELECT COUNT(DISTINCT task_id) FROM events WHERE kind='Concluída' AND event_date BETWEEN $d1 AND $d2", ("$d1", Day(referenceDate.AddDays(-6))), ("$d2", Day(referenceDate))))
        {
            q.Transaction = tx;
            recentDoneCount = Convert.ToInt32(q.ExecuteScalar());
        }

        string existingNotes = "";
        using (var q = Command(c, "SELECT notes FROM weekly_reviews WHERE week_start=$ws", ("$ws", Day(weekStart))))
        {
            q.Transaction = tx;
            existingNotes = q.ExecuteScalar() as string ?? "";
        }

        var appliedItems = new List<(DateOnly Day, int? Start, int? End, string Key, string? PlantId)>();
        using (var q = Command(c, "SELECT planned_date,time,duration_minutes,item_key,plant_id FROM weekly_review_items WHERE week_start=$ws AND applied_task_id IS NOT NULL", ("$ws", Day(weekStart))))
        {
            q.Transaction = tx;
            using var r = q.ExecuteReader();
            while (r.Read())
            {
                var d = DateOnly.ParseExact(r.GetString(0), "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var tm = r.IsDBNull(1) ? null : r.GetString(1);
                int dur = r.GetInt32(2);
                var key = r.GetString(3);
                var pid = r.IsDBNull(4) ? null : r.GetString(4);
                if (TryMinutes(tm, out int s)) appliedItems.Add((d, s, s + dur, key, pid));
                else appliedItems.Add((d, null, null, key, pid));
            }
        }

        var usedKeys = appliedItems.Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var appliedPerDay = appliedItems.GroupBy(x => x.Day).ToDictionary(g => g.Key, g => g.Count());
        var appliedPerPlant = appliedItems.Where(x => x.PlantId is not null).GroupBy(x => x.PlantId!).ToDictionary(g => g.Key, g => g.Count());
        foreach (var item in appliedItems)
        {
            if (item.Start is int s && item.End is int e)
            {
                if (!existingOpenByDay.TryGetValue(item.Day, out var list)) existingOpenByDay[item.Day] = list = [];
                list.Add((s, e));
            }
        }

        string? FindSlot(DateOnly day, int duration)
        {
            existingOpenByDay.TryGetValue(day, out var occupied);
            int minStart = options.StudyStartHour * 60;
            int maxEnd = options.StudyEndHour * 60;
            for (int start = minStart; start + duration <= maxEnd; start += 30)
            {
                int end = start + duration;
                bool conflict = occupied is not null && occupied.Any(o => start < o.End && end > o.Start);
                if (!conflict)
                {
                    if (occupied is null) existingOpenByDay[day] = occupied = [];
                    occupied.Add((start, end));
                    return FormatMinutes(start);
                }
            }
            return null;
        }

        var sortedPlants = plants
            .OrderBy(p => ratings.TryGetValue(p.Pillar, out int r) ? r : 11)
            .ThenBy(p => p.Percent)
            .ThenBy(p => p.Subject, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var studyDays = Enumerable.Range(0, 6).Select(i => weekStart.AddDays(i)).ToList(); // Seg–Sáb; domingo livre
        var newBlocks = new List<(string Id, string Key, DateOnly Day, string? Time, int Duration, string Title, string Area, string? PlantId, string Rationale)>();

        if (sortedPlants.Count > 0)
        {
            var remaining = sortedPlants.ToDictionary(p => p.Id, p => Math.Max(0, p.Goal - p.Completed - (appliedPerPlant.TryGetValue(p.Id, out int ap) ? ap : 0)));
            var nextSeq = sortedPlants.ToDictionary(p => p.Id, p => 1);
            var dayCounts = studyDays.ToDictionary(d => d, d => appliedPerDay.TryGetValue(d, out int cnt) ? cnt : 0);
            int plantCursor = 0;

            foreach (var day in studyDays)
            {
                while (dayCounts[day] < options.MaxBlocksPerDay && remaining.Values.Any(v => v > 0))
                {
                    GardenPlant? chosen = null;
                    for (int tries = 0; tries < sortedPlants.Count; tries++)
                    {
                        var candidate = sortedPlants[(plantCursor + tries) % sortedPlants.Count];
                        if (remaining[candidate.Id] > 0)
                        {
                            chosen = candidate;
                            plantCursor = (plantCursor + tries + 1) % sortedPlants.Count;
                            break;
                        }
                    }
                    if (chosen is null) break;

                    var slot = FindSlot(day, options.BlockMinutes);
                    if (slot is null) break;

                    int seq = nextSeq[chosen.Id];
                    string key = $"plant:{chosen.Id}:{seq}";
                    while (usedKeys.Contains(key)) { seq++; key = $"plant:{chosen.Id}:{seq}"; }
                    nextSeq[chosen.Id] = seq + 1;
                    usedKeys.Add(key);

                    remaining[chosen.Id]--;
                    dayCounts[day]++;
                    string rationale = ratings.TryGetValue(chosen.Pillar, out int pr)
                        ? $"{chosen.Bed} · {chosen.Completed}/{chosen.Goal} etapas · pilar {chosen.Pillar} ({pr}/10)"
                        : $"{chosen.Bed} · {chosen.Completed}/{chosen.Goal} etapas";
                    newBlocks.Add((Guid.NewGuid().ToString("N"), key, day, slot, options.BlockMinutes, $"Estudar {chosen.Subject}", chosen.Pillar, chosen.Id, rationale));
                }
            }
        }
        else
        {
            var lowPillars = ratings.Where(kv => kv.Value <= 6).OrderBy(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.CurrentCultureIgnoreCase).Take(3).ToList();
            int dayIdx = 0;
            foreach (var (pillarName, score) in lowPillars)
            {
                for (; dayIdx < studyDays.Count; dayIdx++)
                {
                    var day = studyDays[dayIdx];
                    int currentCount = appliedPerDay.TryGetValue(day, out int cnt) ? cnt : 0;
                    if (currentCount >= options.MaxBlocksPerDay) continue;
                    var slot = FindSlot(day, options.BlockMinutes);
                    if (slot is null) continue;

                    string baseKey = $"pillar:{SlugKey(pillarName)}";
                    int seq = 1;
                    string key = $"{baseKey}:{seq}";
                    while (usedKeys.Contains(key)) { seq++; key = $"{baseKey}:{seq}"; }
                    usedKeys.Add(key);

                    appliedPerDay[day] = currentCount + 1;
                    newBlocks.Add((Guid.NewGuid().ToString("N"), key, day, slot, options.BlockMinutes, $"Foco em {pillarName}", pillarName, null, $"Pilar com nota {score}/10 no radar."));
                    dayIdx++;
                    break;
                }
            }
        }

        var outcomes = new List<string>();
        foreach (var p in sortedPlants.Take(2))
            outcomes.Add($"Avançar {p.Subject} ({p.Bed}: {p.Completed}/{p.Goal}).");
        if (pending.Count > 0 && outcomes.Count < 3)
            outcomes.Add($"Decidir {pending.Count} {(pending.Count == 1 ? "pendência aberta" : "pendências abertas")} sem duplicar na agenda.");
        if (outcomes.Count < 3)
        {
            var low = ratings.Where(kv => kv.Value <= 6).OrderBy(kv => kv.Value).FirstOrDefault();
            if (!string.IsNullOrEmpty(low.Key))
                outcomes.Add($"Dar atenção leve ao pilar {low.Key} (nota {low.Value}/10).");
        }
        if (outcomes.Count == 0)
            outcomes.Add("Semana sem metas cadastradas no Jardim; mantenha um ritmo leve e registre só o essencial.");

        var leisure = BuildLeisureSuggestions(dump, options.LeisureWindowMinutes);

        string doneText = recentDoneCount == 0
            ? "Nenhuma tarefa concluída registrada nos últimos 7 dias — ausência de registro não significa fracasso."
            : $"{recentDoneCount} {(recentDoneCount == 1 ? "tarefa concluída" : "tarefas concluídas")} nos últimos 7 dias.";
        string summary = $"{doneText} Rascunho para {weekStart:dd/MM} a {weekEnd:dd/MM} preservando o domingo livre de estudos. Nada entra na agenda sem o seu aceite.";

        using (var del = Command(c, "DELETE FROM weekly_review_items WHERE week_start=$ws AND applied_task_id IS NULL", ("$ws", Day(weekStart))))
        {
            del.Transaction = tx;
            del.ExecuteNonQuery();
        }

        using (var up = Command(c, """
            INSERT INTO weekly_reviews(week_start,generated_date,source,summary,outcomes_json,leisure_json,pending_json,notes)
            VALUES($ws,$gd,'local',$sum,$out,$lei,$pen,$notes)
            ON CONFLICT(week_start) DO UPDATE SET
              generated_date=excluded.generated_date,
              source=excluded.source,
              summary=excluded.summary,
              outcomes_json=excluded.outcomes_json,
              leisure_json=excluded.leisure_json,
              pending_json=excluded.pending_json
            """,
            ("$ws", Day(weekStart)),
            ("$gd", Day(referenceDate)),
            ("$sum", summary),
            ("$out", JsonSerializer.Serialize(outcomes)),
            ("$lei", JsonSerializer.Serialize(leisure)),
            ("$pen", JsonSerializer.Serialize(pending)),
            ("$notes", existingNotes)))
        {
            up.Transaction = tx;
            up.ExecuteNonQuery();
        }

        foreach (var b in newBlocks)
        {
            using var ins = Command(c, """
                INSERT INTO weekly_review_items(id,week_start,item_key,planned_date,time,duration_minutes,title,area,plant_id,rationale,accepted,applied_task_id)
                VALUES($id,$ws,$key,$d,$tm,$dur,$t,$a,$pid,$rat,0,NULL)
                """,
                ("$id", b.Id), ("$ws", Day(weekStart)), ("$key", b.Key), ("$d", Day(b.Day)),
                ("$tm", b.Time), ("$dur", b.Duration), ("$t", b.Title), ("$a", b.Area),
                ("$pid", b.PlantId), ("$rat", b.Rationale));
            ins.Transaction = tx;
            ins.ExecuteNonQuery();
        }

        tx.Commit();
        return GetWeeklyReview(weekStart)!;
    }

    private static List<WeeklyLeisureSuggestion> BuildLeisureSuggestions(IReadOnlyList<DumpItem> dump, int windowMinutes)
    {
        var result = new List<WeeklyLeisureSuggestion>();
        foreach (var kind in new[] { DumpKind.Livro, DumpKind.Filme, DumpKind.Serie })
        {
            var candidates = dump
                .Where(i => i.Kind == kind && i.State is DumpState.EmAndamento or DumpState.Quero)
                .OrderBy(i => i.State == DumpState.EmAndamento ? 0 : 1)
                .ThenBy(i => kind == DumpKind.Filme
                    ? (i.Minutes is int fm && fm <= windowMinutes ? 0 : (i.Minutes is not null ? 1 : 2))
                    : (i.Minutes is not null ? 0 : 1))
                .ThenBy(i => i.Minutes ?? int.MaxValue)
                .ThenBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            if (candidates.Count == 0)
            {
                string kindLabel = kind switch { DumpKind.Livro => "livro", DumpKind.Filme => "filme", _ => "série" };
                result.Add(new(kind, null, "", false, "Nada no Dump", $"Nenhum {kindLabel} ativo no Dump. Guarde títulos na aba Dump antes de buscar novidades.", null));
                continue;
            }

            var pick = candidates[0];
            string stateNote = pick.State == DumpState.EmAndamento ? "Em andamento no Dump" : "Na lista Quero do Dump";
            if (kind == DumpKind.Filme)
            {
                if (pick.Minutes is int m)
                {
                    bool fits = m <= windowMinutes;
                    string reason = fits
                        ? $"{stateNote}. Cabe na janela livre de {windowMinutes} min."
                        : $"{stateNote}. Tem {m} min e passa da janela de {windowMinutes} min; assista só com folga maior.";
                    result.Add(new(kind, pick.Id, pick.Title, true, $"{m} min", reason, fits));
                }
                else
                {
                    result.Add(new(kind, pick.Id, pick.Title, true, "Duração desconhecida", $"{stateNote}, sem duração informada — confira quanto tempo dura antes de iniciar.", null));
                }
            }
            else if (kind == DumpKind.Livro)
            {
                int est = pick.Minutes ?? 25;
                string durLabel = pick.Minutes is int m ? $"{m} min por sessão" : "Sessão curta · ~25 min (estimativa local)";
                result.Add(new(kind, pick.Id, pick.Title, true, durLabel, $"{stateNote}. Sugestão de leitura leve.", est <= windowMinutes));
            }
            else
            {
                string durLabel = pick.Minutes is int m ? $"{m} min por episódio" : "1 episódio (duração não informada no Dump)";
                bool? fits = pick.Minutes is int em ? em <= windowMinutes : null;
                result.Add(new(kind, pick.Id, pick.Title, true, durLabel, $"{stateNote}. Sugestão de 1 episódio.", fits));
            }
        }
        return result;
    }

    public WeeklyReview? GetWeeklyReview(DateOnly weekStart)
    {
        using var c = Open();
        using var q = Command(c, "SELECT week_start,generated_date,source,summary,outcomes_json,leisure_json,pending_json,notes FROM weekly_reviews WHERE week_start=$ws", ("$ws", Day(weekStart)));
        using var r = q.ExecuteReader();
        if (!r.Read()) return null;
        var ws = DateOnly.ParseExact(r.GetString(0), "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var gd = DateOnly.ParseExact(r.GetString(1), "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var source = r.GetString(2);
        var summary = r.GetString(3);
        var outcomes = JsonSerializer.Deserialize<List<string>>(r.GetString(4)) ?? [];
        var leisure = JsonSerializer.Deserialize<List<WeeklyLeisureSuggestion>>(r.GetString(5)) ?? [];
        var pending = JsonSerializer.Deserialize<List<WeeklyPendingSuggestion>>(r.GetString(6)) ?? [];
        var notes = r.GetString(7);
        r.Close();

        var blocks = ReadReviewBlocks(c, null, ws);
        return new WeeklyReview(ws, ws.AddDays(6), gd, source, summary, outcomes, leisure, pending, blocks, notes);
    }

    public WeeklyReview? LatestWeeklyReview()
    {
        using var c = Open();
        using var q = Command(c, "SELECT week_start FROM weekly_reviews ORDER BY week_start DESC LIMIT 1");
        var raw = q.ExecuteScalar() as string;
        return raw is null ? null : GetWeeklyReview(DateOnly.ParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    private static List<WeeklyReviewBlock> ReadReviewBlocks(SqliteConnection c, SqliteTransaction? tx, DateOnly weekStart)
    {
        using var q = Command(c, """
            SELECT w.id,w.week_start,w.item_key,w.planned_date,w.time,w.duration_minutes,w.title,w.area,w.plant_id,gp.subject,w.rationale,w.accepted,w.applied_task_id
            FROM weekly_review_items w
            LEFT JOIN garden_plants gp ON gp.id=w.plant_id
            WHERE w.week_start=$ws
            ORDER BY w.planned_date,COALESCE(w.time,'99:99'),w.rowid
            """, ("$ws", Day(weekStart)));
        q.Transaction = tx;
        using var r = q.ExecuteReader();
        var blocks = new List<WeeklyReviewBlock>();
        while (r.Read())
        {
            blocks.Add(new(
                r.GetString(0),
                DateOnly.ParseExact(r.GetString(1), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                r.GetString(2),
                DateOnly.ParseExact(r.GetString(3), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                r.IsDBNull(4) ? null : r.GetString(4),
                r.GetInt32(5),
                r.GetString(6),
                r.GetString(7),
                r.IsDBNull(8) ? null : r.GetString(8),
                r.IsDBNull(9) ? null : r.GetString(9),
                r.GetString(10),
                r.GetInt32(11) == 1,
                r.IsDBNull(12) ? null : r.GetInt64(12)));
        }
        return blocks;
    }

    public void SetReviewBlockAccepted(string blockId, bool accepted)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        using var get = Command(c, "SELECT applied_task_id FROM weekly_review_items WHERE id=$id", ("$id", blockId));
        get.Transaction = tx;
        var res = get.ExecuteScalar();
        if (res is null) throw new InvalidOperationException("Bloco da revisão não encontrado.");
        if (res != DBNull.Value) throw new InvalidOperationException("Este bloco já foi aplicado na agenda.");
        using var upd = Command(c, "UPDATE weekly_review_items SET accepted=$acc WHERE id=$id", ("$acc", accepted ? 1 : 0), ("$id", blockId));
        upd.Transaction = tx;
        upd.ExecuteNonQuery();
        tx.Commit();
    }

    public void UpdateReviewBlock(string blockId, DateOnly plannedDate, string? time, int durationMinutes, string title, string area)
    {
        title = title.Trim(); area = area.Trim();
        if (title.Length == 0 || area.Length == 0) throw new ArgumentException("Informe título e área do bloco.");
        if (durationMinutes is < 15 or > 480) throw new ArgumentException("A duração do bloco deve ficar entre 15 e 480 minutos.");
        if (!string.IsNullOrWhiteSpace(time) && !TimeOnly.TryParseExact(time.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            throw new ArgumentException("Horário deve ser HH:mm.");
        time = string.IsNullOrWhiteSpace(time) ? null : time.Trim();

        using var c = Open();
        using var tx = c.BeginTransaction();
        using var get = Command(c, "SELECT week_start,applied_task_id FROM weekly_review_items WHERE id=$id", ("$id", blockId));
        get.Transaction = tx;
        using var r = get.ExecuteReader();
        if (!r.Read()) throw new InvalidOperationException("Bloco da revisão não encontrado.");
        var ws = DateOnly.ParseExact(r.GetString(0), "yyyy-MM-dd", CultureInfo.InvariantCulture);
        bool alreadyApplied = !r.IsDBNull(1);
        r.Close();
        if (alreadyApplied) throw new InvalidOperationException("Este bloco já foi aplicado na agenda e não pode ser editado aqui.");
        if (plannedDate < ws || plannedDate > ws.AddDays(6))
            throw new ArgumentException("Escolha uma data dentro da semana da revisão.");

        using var upd = Command(c, """
            UPDATE weekly_review_items
            SET planned_date=$d,time=$tm,duration_minutes=$dur,title=$t,area=$a
            WHERE id=$id
            """, ("$d", Day(plannedDate)), ("$tm", time), ("$dur", durationMinutes), ("$t", title), ("$a", area), ("$id", blockId));
        upd.Transaction = tx;
        upd.ExecuteNonQuery();
        tx.Commit();
    }

    public void SaveReviewNotes(DateOnly weekStart, string notes)
    {
        using var c = Open();
        using var q = Command(c, "UPDATE weekly_reviews SET notes=$n WHERE week_start=$ws", ("$n", notes ?? ""), ("$ws", Day(weekStart)));
        if (q.ExecuteNonQuery() != 1) throw new InvalidOperationException("Revisão da semana não encontrada.");
    }

    private static WeeklyReviewApplyPreview ComputeApplyPreview(SqliteConnection c, SqliteTransaction? tx, DateOnly weekStart)
    {
        var blocks = ReadReviewBlocks(c, tx, weekStart).Where(b => b.Accepted).ToList();
        var toCreate = new List<WeeklyReviewBlock>();
        var alreadyApplied = new List<WeeklyReviewBlock>();
        var conflicts = new List<WeeklyReviewConflict>();

        var openByDay = new Dictionary<DateOnly, List<(int Start, int End, string Title, string TimeText)>>();
        using (var q = Command(c, "SELECT planned_date,time,title FROM tasks WHERE status='open' AND planned_date BETWEEN $s AND $e", ("$s", Day(weekStart)), ("$e", Day(weekStart.AddDays(6)))))
        {
            q.Transaction = tx;
            using var r = q.ExecuteReader();
            while (r.Read())
            {
                var d = DateOnly.ParseExact(r.GetString(0), "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var tm = r.IsDBNull(1) ? null : r.GetString(1);
                var title = r.GetString(2);
                if (TryMinutes(tm, out int m))
                {
                    if (!openByDay.TryGetValue(d, out var list)) openByDay[d] = list = [];
                    list.Add((m, m + 60, title, tm!));
                }
            }
        }

        foreach (var b in blocks)
        {
            string importKey = ReviewImportKey(weekStart, b.ItemKey);
            bool keyExists;
            using (var check = Command(c, "SELECT 1 FROM tasks WHERE import_key=$ik", ("$ik", importKey)))
            {
                check.Transaction = tx;
                keyExists = check.ExecuteScalar() is not null;
            }
            if (b.AppliedTaskId is not null || keyExists)
            {
                alreadyApplied.Add(b);
                continue;
            }

            if (TryMinutes(b.Time, out int candStart))
            {
                int candEnd = candStart + b.DurationMinutes;
                if (openByDay.TryGetValue(b.PlannedDate, out var existing))
                {
                    var hit = existing.FirstOrDefault(o => candStart < o.End && candEnd > o.Start);
                    if (hit != default)
                    {
                        conflicts.Add(new(b, hit.Title, hit.TimeText));
                        continue;
                    }
                }
                if (!openByDay.TryGetValue(b.PlannedDate, out var list)) openByDay[b.PlannedDate] = list = [];
                list.Add((candStart, candEnd, b.Title, b.Time!));
            }
            toCreate.Add(b);
        }

        return new WeeklyReviewApplyPreview(toCreate, alreadyApplied, conflicts);
    }

    public WeeklyReviewApplyPreview PreviewApplyWeeklyReview(DateOnly weekStart)
    {
        using var c = Open();
        return ComputeApplyPreview(c, null, weekStart);
    }

    public WeeklyReviewApplyResult ApplyWeeklyReview(DateOnly weekStart, DateOnly today)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        var preview = ComputeApplyPreview(c, tx, weekStart);
        int created = 0;

        foreach (var b in preview.ToCreate)
        {
            string importKey = ReviewImportKey(weekStart, b.ItemKey);
            long taskId = InsertTask(c, b.Title, b.Area, b.PlannedDate, b.Time, null, importKey, today, b.PlantId, tx);
            using var upd = Command(c, "UPDATE weekly_review_items SET applied_task_id=$tid WHERE id=$id", ("$tid", taskId), ("$id", b.Id));
            upd.Transaction = tx;
            upd.ExecuteNonQuery();
            created++;
        }

        tx.Commit();
        return new WeeklyReviewApplyResult(created, preview.AlreadyApplied.Count, preview.Conflicts);
    }
}
