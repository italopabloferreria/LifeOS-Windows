using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.VisualBasic.FileIO;

namespace Plano2027.Core;

public record JournalTask(long Id, string Title, string Area, DateOnly OriginalDate, DateOnly PlannedDate, string? Time, string Status, string? Pdf, string? PlantId = null, string? PlantLabel = null)
{
    public string Display => $"{(Time is null ? "     " : Time)}  {Title}  ·  {Area}" + (OriginalDate != PlannedDate ? $"  (origem {OriginalDate:dd/MM/yyyy})" : "");
    public string PlantNote => string.IsNullOrWhiteSpace(PlantLabel) ? "" : $" · Planta: {PlantLabel}";
}
public record JournalEvent(string At, string Kind, string Title, string? From, string? To)
{
    public string Display => $"{At}  ·  {Kind}  ·  {Title}" + (From is null ? "" : $"  {From} → {To}");
}

public sealed partial class Journal
{
    private readonly string path;
    public string DatabasePath => path;
    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private SqliteConnection Open(SqliteOpenMode mode = SqliteOpenMode.ReadWriteCreate)
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString());
        c.Open(); using var q = c.CreateCommand(); q.CommandText = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;"; q.ExecuteNonQuery(); return c;
    }
    private static SqliteCommand Command(SqliteConnection c, string sql, params (string, object?)[] args)
    {
        var cmd = c.CreateCommand(); cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }
    private const string PlantCreditSchema = """
        CREATE TABLE IF NOT EXISTS plant_task_credits(
          task_id INTEGER PRIMARY KEY NOT NULL REFERENCES tasks(id),
          plant_id TEXT NOT NULL REFERENCES garden_plants(id),
          credited_date TEXT NOT NULL
        );
        """;
    public Journal(string databasePath)
    {
        path = Path.GetFullPath(databasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        bool existing = File.Exists(path);
        if (existing) Validate(path);
        using var c = Open(); using var tx = c.BeginTransaction(); using var cmd = Command(c, """
            CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY, value TEXT NOT NULL);
            INSERT OR IGNORE INTO meta VALUES('app','Plano2027-v1');
            CREATE TABLE IF NOT EXISTS areas(id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE COLLATE NOCASE);
            CREATE TABLE IF NOT EXISTS tasks(id INTEGER PRIMARY KEY, title TEXT NOT NULL, area_id INTEGER NOT NULL REFERENCES areas(id), original_date TEXT NOT NULL, planned_date TEXT NOT NULL, time TEXT, status TEXT NOT NULL CHECK(status IN ('open','done','archived')), pdf TEXT, import_key TEXT UNIQUE);
            CREATE TABLE IF NOT EXISTS events(id INTEGER PRIMARY KEY, task_id INTEGER NOT NULL REFERENCES tasks(id), event_date TEXT NOT NULL, kind TEXT NOT NULL, from_date TEXT, to_date TEXT);
            CREATE TABLE IF NOT EXISTS notes(day TEXT PRIMARY KEY, body TEXT NOT NULL);
            """ + GardenSchema + DumpSchema + RatingSchema + PlantCreditSchema + WeeklyReviewSchema + StudiesSchema + TrackSchema + RhythmSchema + CareSchema + CycleSchema + SupportSchema);
        cmd.Transaction = tx; cmd.ExecuteNonQuery();
        bool hasPlantColumn = false;
        using (var info = Command(c, "PRAGMA table_info(tasks)"))
        {
            info.Transaction = tx;
            using var cols = info.ExecuteReader();
            while (cols.Read()) if (string.Equals(cols.GetString(1), "plant_id", StringComparison.OrdinalIgnoreCase)) { hasPlantColumn = true; break; }
        }
        if (!hasPlantColumn)
        {
            using var alter = Command(c, "ALTER TABLE tasks ADD COLUMN plant_id TEXT REFERENCES garden_plants(id) ON DELETE SET NULL");
            alter.Transaction = tx; alter.ExecuteNonQuery();
        }
        using (var ver = Command(c, "PRAGMA user_version=5")) { ver.Transaction = tx; ver.ExecuteNonQuery(); }
        tx.Commit();
    }
    public void AddArea(string name)
    {
        name = name.Trim(); if (name.Length == 0) throw new ArgumentException("Informe o nome da área.");
        using var c = Open(); using var q = Command(c, "INSERT OR IGNORE INTO areas(name) VALUES($name)", ("$name", name)); q.ExecuteNonQuery();
    }
    public List<string> Areas()
    {
        using var c = Open(); using var q = Command(c, "SELECT name FROM areas ORDER BY name COLLATE NOCASE"); using var r = q.ExecuteReader(); var list = new List<string>(); while (r.Read()) list.Add(r.GetString(0)); return list;
    }
    private static string? ValidatePlantId(SqliteConnection c, string? plantId, SqliteTransaction? tx = null)
    {
        if (string.IsNullOrWhiteSpace(plantId)) return null;
        plantId = plantId.Trim();
        using var check = Command(c, "SELECT 1 FROM garden_plants WHERE id=$pid", ("$pid", plantId));
        if (tx is not null) check.Transaction = tx;
        if (check.ExecuteScalar() is null) throw new ArgumentException("Planta do Jardim não encontrada.");
        return plantId;
    }
    private static long InsertTask(SqliteConnection c, string title, string area, DateOnly date, string? time, string? pdf, string? key, DateOnly eventDate, string? plantId = null, SqliteTransaction? tx = null)
    {
        title = title.Trim(); area = area.Trim(); if (title.Length == 0 || area.Length == 0) throw new ArgumentException("Informe título e área.");
        if (!string.IsNullOrWhiteSpace(time) && !TimeOnly.TryParseExact(time.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) throw new ArgumentException("Horário deve ser HH:mm.");
        time = string.IsNullOrWhiteSpace(time) ? null : time.Trim();
        plantId = ValidatePlantId(c, plantId, tx);
        using (var a = Command(c, "INSERT OR IGNORE INTO areas(name) VALUES($a)", ("$a", area))) { if (tx is not null) a.Transaction = tx; a.ExecuteNonQuery(); }
        using var q = Command(c, "INSERT INTO tasks(title,area_id,original_date,planned_date,time,status,pdf,import_key,plant_id) VALUES($t,(SELECT id FROM areas WHERE name=$a),$d,$d,$time,'open',$pdf,$key,$pid); SELECT last_insert_rowid();", ("$t", title), ("$a", area), ("$d", Day(date)), ("$time", time), ("$pdf", pdf), ("$key", key), ("$pid", plantId));
        if (tx is not null) q.Transaction = tx;
        var id = (long)q.ExecuteScalar()!; Event(c, id, eventDate, "Planejada", null, Day(date), tx); return id;
    }
    private static void Event(SqliteConnection c, long id, DateOnly day, string kind, string? from, string? to, SqliteTransaction? tx = null)
    { using var e = Command(c, "INSERT INTO events(task_id,event_date,kind,from_date,to_date) VALUES($id,$day,$kind,$from,$to)", ("$id", id), ("$day", Day(day)), ("$kind", kind), ("$from", from), ("$to", to)); if (tx is not null) e.Transaction = tx; e.ExecuteNonQuery(); }
    public long AddTask(string title, string area, DateOnly date, string? time, DateOnly today, string? pdf = null, string? plantId = null)
    { using var c = Open(); using var tx = c.BeginTransaction(); var id = InsertTask(c,title,area,date,time,pdf,null,today,plantId,tx); tx.Commit(); return id; }
    // A mesma tarefa continua vinculada ao CSV, PDF, histórico e blocos da revisão.
    public void EditOpenTask(long id, string title, string area, DateOnly date, string? time, string? plantId, DateOnly today)
    {
        title = title.Trim();
        area = area.Trim();
        if (title.Length == 0 || area.Length == 0) throw new ArgumentException("Informe título e área.");
        time = string.IsNullOrWhiteSpace(time) ? null : time.Trim();
        if (time != null && !TimeOnly.TryParseExact(time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            throw new ArgumentException("Use um horário como 09:30 ou deixe em branco.");

        using var c = Open();
        using var tx = c.BeginTransaction();
        using var previous = Command(c, "SELECT planned_date FROM tasks WHERE id=$id AND status='open'", ("$id", id));
        previous.Transaction = tx;
        var oldDate = previous.ExecuteScalar() as string ?? throw new InvalidOperationException("A tarefa não está mais aberta.");
        plantId = ValidatePlantId(c, plantId, tx);
        using var addArea = Command(c, "INSERT OR IGNORE INTO areas(name) VALUES($a)", ("$a", area));
        addArea.Transaction = tx;
        addArea.ExecuteNonQuery();
        using var update = Command(c, """
            UPDATE tasks SET title=$title,area_id=(SELECT id FROM areas WHERE name=$area),
                planned_date=$date, time=$time, plant_id=$plant WHERE id=$id AND status='open'
            """, ("$title",title), ("$area",area), ("$date",Day(date)), ("$time",time), ("$plant",plantId), ("$id",id));
        update.Transaction = tx;
        update.ExecuteNonQuery();
        Event(c, id, today, oldDate == Day(date) ? "Editada" : "Movida", oldDate, Day(date), tx);
        tx.Commit();
    }

    public void SetTaskPlant(long id, string? plantId)
    {
        using var c = Open(); using var tx = c.BeginTransaction();
        using var get = Command(c, "SELECT status FROM tasks WHERE id=$id", ("$id", id)); get.Transaction = tx;
        var status = get.ExecuteScalar() as string ?? throw new InvalidOperationException("Tarefa não encontrada.");
        if (status != "open") throw new InvalidOperationException("Só é possível vincular tarefas abertas.");
        plantId = ValidatePlantId(c, plantId, tx);
        using var upd = Command(c, "UPDATE tasks SET plant_id=$pid WHERE id=$id", ("$pid", plantId), ("$id", id));
        upd.Transaction = tx; upd.ExecuteNonQuery(); tx.Commit();
    }
    public void Act(long id, string action, DateOnly today, DateOnly? destination = null)
    {
        using var c = Open(); using var tx = c.BeginTransaction();
        using var get = Command(c, "SELECT planned_date,status,plant_id FROM tasks WHERE id=$id", ("$id", id)); get.Transaction = tx;
        using var r = get.ExecuteReader();
        if (!r.Read()) throw new InvalidOperationException("Tarefa não encontrada.");
        var old = r.GetString(0); var status = r.GetString(1); var plantId = r.IsDBNull(2) ? null : r.GetString(2); r.Close();
        if (status != "open") throw new InvalidOperationException("Esta tarefa não está pendente.");
        string newStatus = action switch { "concluir" => "done", "arquivar" => "archived", "hoje" or "reagendar" => "open", _ => throw new ArgumentException("Ação inválida.") };
        string next = action == "hoje" ? Day(today) : action == "reagendar" ? Day(destination ?? throw new ArgumentException("Escolha a data.")) : old;
        using (var update = Command(c, "UPDATE tasks SET status=$status,planned_date=$date WHERE id=$id", ("$status",newStatus),("$date",next),("$id",id))) { update.Transaction = tx; update.ExecuteNonQuery(); }
        Event(c,id,today, action switch { "concluir" => "Concluída", "arquivar" => "Arquivada", _ => "Movida" }, old, next, tx);
        if (action == "concluir" && plantId is not null)
        {
            using var credit = Command(c, "INSERT OR IGNORE INTO plant_task_credits(task_id,plant_id,credited_date) VALUES($tid,$pid,$day)", ("$tid", id), ("$pid", plantId), ("$day", Day(today)));
            credit.Transaction = tx;
            if (credit.ExecuteNonQuery() == 1)
            {
                using var grow = Command(c, "UPDATE garden_plants SET completed=MIN(goal,completed+1) WHERE id=$pid", ("$pid", plantId));
                grow.Transaction = tx; grow.ExecuteNonQuery();
            }
        }
        tx.Commit();
    }
    public List<JournalTask> Tasks(DateOnly today, string view)
    {
        string clause = view switch { "agenda" => "t.status='open' AND t.planned_date=$day", "pending" => "t.status='open' AND t.planned_date<$day", "done" => "t.status='done' AND EXISTS(SELECT 1 FROM events e WHERE e.task_id=t.id AND e.kind='Concluída' AND e.event_date=$day)", _ => throw new ArgumentException("Visão inválida.") };
        using var c = Open(); using var q = Command(c, $"SELECT t.id,t.title,a.name,t.original_date,t.planned_date,t.time,t.status,t.pdf,t.plant_id,gp.subject FROM tasks t JOIN areas a ON a.id=t.area_id LEFT JOIN garden_plants gp ON gp.id=t.plant_id WHERE {clause} ORDER BY t.planned_date,COALESCE(t.time,'99:99'),t.id", ("$day",Day(today))); using var r = q.ExecuteReader(); var result = new List<JournalTask>();
        while(r.Read()) result.Add(new(r.GetInt64(0),r.GetString(1),r.GetString(2),DateOnly.ParseExact(r.GetString(3),"yyyy-MM-dd"),DateOnly.ParseExact(r.GetString(4),"yyyy-MM-dd"),r.IsDBNull(5)?null:r.GetString(5),r.GetString(6),r.IsDBNull(7)?null:r.GetString(7),r.IsDBNull(8)?null:r.GetString(8),r.IsDBNull(9)?null:r.GetString(9))); return result;
    }
    public List<JournalTask> TasksInRange(DateOnly start, DateOnly end)
    {
        using var c = Open();
        using var q = Command(c, "SELECT t.id,t.title,a.name,t.original_date,t.planned_date,t.time,t.status,t.pdf,t.plant_id,gp.subject FROM tasks t JOIN areas a ON a.id=t.area_id LEFT JOIN garden_plants gp ON gp.id=t.plant_id WHERE t.status='open' AND t.planned_date BETWEEN $s AND $e ORDER BY t.planned_date,COALESCE(t.time,'99:99'),t.id", ("$s", Day(start)), ("$e", Day(end)));
        using var r = q.ExecuteReader();
        var result = new List<JournalTask>();
        while (r.Read()) result.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), DateOnly.ParseExact(r.GetString(3), "yyyy-MM-dd"), DateOnly.ParseExact(r.GetString(4), "yyyy-MM-dd"), r.IsDBNull(5) ? null : r.GetString(5), r.GetString(6), r.IsDBNull(7) ? null : r.GetString(7), r.IsDBNull(8) ? null : r.GetString(8), r.IsDBNull(9) ? null : r.GetString(9)));
        return result;
    }
    public int DoneCountInRange(DateOnly start, DateOnly end)
    {
        using var c = Open();
        using var q = Command(c, "SELECT COUNT(DISTINCT task_id) FROM events WHERE kind='Concluída' AND event_date BETWEEN $s AND $e", ("$s", Day(start)), ("$e", Day(end)));
        return Convert.ToInt32(q.ExecuteScalar());
    }
    public List<JournalEvent> History(DateOnly day)
    { using var c = Open(); using var q = Command(c, "SELECT e.event_date,e.kind,t.title,e.from_date,e.to_date FROM events e JOIN tasks t ON t.id=e.task_id WHERE e.event_date=$day OR (e.kind='Planejada' AND e.to_date=$day AND e.event_date<>$day) ORDER BY e.id", ("$day",Day(day))); using var r = q.ExecuteReader(); var result = new List<JournalEvent>(); while(r.Read()) result.Add(new(r.GetString(0),r.GetString(1),r.GetString(2),r.IsDBNull(3)?null:r.GetString(3),r.IsDBNull(4)?null:r.GetString(4))); return result; }
    public string Note(DateOnly day) { using var c = Open(); using var q = Command(c,"SELECT body FROM notes WHERE day=$day",("$day",Day(day))); return q.ExecuteScalar() as string ?? ""; }
    public void SaveNote(DateOnly day, string text) { using var c = Open(); using var q = Command(c,"INSERT INTO notes(day,body) VALUES($day,$body) ON CONFLICT(day) DO UPDATE SET body=excluded.body",("$day",Day(day)),("$body",text)); q.ExecuteNonQuery(); }
    public long ConvertNote(DateOnly day, string text, string area, DateOnly today)
    { using var c = Open(); using var tx = c.BeginTransaction(); var id = InsertTask(c,text,area,day,null,null,null,today,null,tx); using var q = Command(c,"INSERT INTO notes(day,body) VALUES($day,'') ON CONFLICT(day) DO UPDATE SET body=''",("$day",Day(day))); q.Transaction = tx; q.ExecuteNonQuery(); tx.Commit(); return id; }
    public int ImportCsv(string csvPath, DateOnly today)
    {
        using var parser = new TextFieldParser(csvPath, Encoding.UTF8, true) { TextFieldType = FieldType.Delimited, HasFieldsEnclosedInQuotes = true }; parser.SetDelimiters(",",";");
        var header = parser.ReadFields() ?? throw new FormatException("CSV vazio.");
        var names = header.Select(x => x.Trim().ToLowerInvariant()).ToArray();
        int Index(string name) { var i=Array.IndexOf(names,name); if(i<0) throw new FormatException($"Coluna obrigatória: {name}."); return i; }
        int di=Index("data"), ti=Index("horario"), ni=Index("titulo"), ai=Index("area"), pi=Index("pdf");
        using var c = Open(); using var tx = c.BeginTransaction(); int count = 0;
        while (!parser.EndOfData)
        {
            var row = parser.ReadFields()!; if (row.Length != names.Length) throw new FormatException("Número de colunas inválido.");
            if (!DateOnly.TryParseExact(row[di].Trim(), new[]{"dd/MM/yyyy","yyyy-MM-dd"}, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) throw new FormatException("Data inválida no CSV.");
            string pdf = row[pi].Trim(); if (pdf.Length > 0 && !Path.IsPathFullyQualified(pdf)) pdf = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(csvPath))!,pdf));
            string canonical = string.Join("\u001f", Day(date),row[ti].Trim(),row[ni].Trim(),row[ai].Trim(),pdf);
            string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
            using var exists = Command(c,"SELECT COUNT(*) FROM tasks WHERE import_key=$key",("$key",key)); exists.Transaction = tx; if ((long)exists.ExecuteScalar()! > 0) continue;
            InsertTask(c,row[ni],row[ai],date,row[ti],pdf.Length==0?null:pdf,key,today,null,tx); count++;
        }
        tx.Commit(); return count;
    }
    public static void Validate(string file)
    {
        using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource=Path.GetFullPath(file), Mode=SqliteOpenMode.ReadOnly, Pooling=false }.ToString()); c.Open();
        using var check = Command(c,"PRAGMA integrity_check"); if ((string?)check.ExecuteScalar() != "ok") throw new InvalidDataException("Banco não passou na verificação de integridade.");
        using var version = Command(c,"PRAGMA user_version"); int schemaVersion=Convert.ToInt32(version.ExecuteScalar()); if (schemaVersion is not (1 or 2 or 3 or 4 or 5)) throw new InvalidDataException("Versão de banco incompatível.");
        using var marker = Command(c,"SELECT value FROM meta WHERE key='app'"); if ((string?)marker.ExecuteScalar() != "Plano2027-v1") throw new InvalidDataException("Arquivo não é um banco do Plano 2027.");
        using var schema = Command(c,"SELECT t.id,t.title,t.area_id,t.original_date,t.planned_date,t.time,t.status,t.pdf,t.import_key,a.id,a.name,e.id,e.task_id,e.event_date,e.kind,e.from_date,e.to_date,n.day,n.body FROM tasks t,areas a,events e,notes n LIMIT 0"); schema.ExecuteNonQuery();
        if(schemaVersion >= 2) { using var garden = Command(c,"SELECT id,pillar,bed,subject,species,goal,completed FROM garden_plants LIMIT 0"); garden.ExecuteNonQuery(); }
        if(schemaVersion >= 3) { using var dump=Command(c,"SELECT id,title,title_key,kind,state,reference,minutes FROM dump_items LIMIT 0"); dump.ExecuteNonQuery(); using var rate=Command(c,"SELECT pillar,rating FROM pillar_ratings LIMIT 0"); rate.ExecuteNonQuery(); }
        if(schemaVersion >= 4) { using var tp=Command(c,"SELECT plant_id FROM tasks LIMIT 0"); tp.ExecuteNonQuery(); using var ptc=Command(c,"SELECT task_id,plant_id,credited_date FROM plant_task_credits LIMIT 0"); ptc.ExecuteNonQuery(); using var wr=Command(c,"SELECT week_start,generated_date,source,summary,outcomes_json,leisure_json,pending_json,notes FROM weekly_reviews LIMIT 0"); wr.ExecuteNonQuery(); using var wri=Command(c,"SELECT id,week_start,item_key,planned_date,time,duration_minutes,title,area,plant_id,rationale,accepted,applied_task_id FROM weekly_review_items LIMIT 0"); wri.ExecuteNonQuery(); }
        using var support=Command(c,"SELECT value FROM meta WHERE key='support'");
        if(support.ExecuteScalar() is string sv)
        {
            if(sv!="1")throw new InvalidDataException("Versão de projetos incompatível.");
            using var fields=Command(c,"SELECT e.day,e.code,p.id,p.name,p.deadline,p.next_action,p.done FROM mood_details e,personal_projects p LIMIT 0");
            fields.ExecuteNonQuery();
        }
        using var cycle=Command(c,"SELECT value FROM meta WHERE key='cycle'");
        if(cycle.ExecuteScalar() is string cv)
        {
            if(cv!="1")throw new InvalidDataException("Versão de ciclos incompatível.");
            using var checkCycle=Command(c,"SELECT c.collection_id,c.seq,c.pdf_id,c.action,c.done_day,c.slot,e.day,e.low,a.id,a.day,a.pdf_id,a.note,r.pdf_id,r.due FROM cycle_queue c,study_energy e,active_notes a,review_steps r LIMIT 0");
            checkCycle.ExecuteNonQuery();
        }
        using var care=Command(c,"SELECT value FROM meta WHERE key='garden_care'");
        if(care.ExecuteScalar() is string careVersion)
        {
            if(careVersion!="1")throw new InvalidDataException("Versão de cuidado de plantas incompatível.");
            using var verifyCare=Command(c,"SELECT plant_id,day FROM garden_care LIMIT 0");
            verifyCare.ExecuteNonQuery();
        }
        using var rhythm=Command(c,"SELECT value FROM meta WHERE key='rhythm'");
        if(rhythm.ExecuteScalar() is string rhythmRev)
        {
            if(rhythmRev!="1") throw new InvalidDataException("Versão dos trackers não suportada.");
            using var verify=Command(c,"SELECT d.day,d.value,m.day,m.subject_key,m.session_id,h.pdf_id,h.day,b.collection_id,b.day,b.slot,b.pdf_id,b.action FROM daily_mood d,manual_focus m,review_history h,study_block_checks b LIMIT 0");
            verify.ExecuteNonQuery();
        }
        using var track=Command(c,"SELECT value FROM meta WHERE key='study_track'");
        if(track.ExecuteScalar() is string revision)
        {
            if(revision!="1") throw new InvalidDataException("Versão de trilha não suportada.");
            using var ext=Command(c,"SELECT t.pdf_id,t.hash,t.phase,t.rank,t.compare,o.pdf_id,o.course,o.subject,o.path,p.collection_id,p.start_day,p.hour,p.caveat,a.id,a.pdf_id,a.day,a.attempts,a.hits,a.mistake FROM study_track t,study_origins o,study_plans p,study_practice a LIMIT 0");
            ext.ExecuteNonQuery();
        }
        if(schemaVersion >= 5) { using var sc=Command(c,"SELECT id,name,pillar,root_path,created_date FROM study_collections LIMIT 0"); sc.ExecuteNonQuery(); using var ss=Command(c,"SELECT id,collection_id,name,plant_id,sort_order FROM study_subjects LIMIT 0"); ss.ExecuteNonQuery(); using var sp=Command(c,"SELECT id,subject_id,title,file_path,sort_order,total_pages,pages_read,completed,completed_date FROM study_pdfs LIMIT 0"); sp.ExecuteNonQuery(); using var sse=Command(c,"SELECT id,pdf_id,subject_id,session_date,minutes,pages_delta FROM study_sessions LIMIT 0"); sse.ExecuteNonQuery(); using var sr=Command(c,"SELECT id,pdf_id,next_date,interval_days,repetitions,last_reviewed_date,status FROM spaced_reviews LIMIT 0"); sr.ExecuteNonQuery(); }
    }
    public void Backup(string destination)
    {
        destination=Path.GetFullPath(destination); if (string.Equals(path,destination,StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Escolha outro arquivo para o backup.");
        if (File.Exists(destination)) throw new IOException("O arquivo de destino já existe; escolha outro nome.");
        using var source=Open(); using var target=new SqliteConnection(new SqliteConnectionStringBuilder { DataSource=destination, Pooling=false }.ToString()); target.Open(); source.BackupDatabase(target); target.Close(); Validate(destination);
    }
    public string Restore(string sourcePath)
    {
        sourcePath=Path.GetFullPath(sourcePath); if(string.Equals(sourcePath,path,StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Escolha outro arquivo."); Validate(sourcePath);
        string temp=path+".restore-"+Guid.NewGuid().ToString("N"); string previous=path+".anterior-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff");
        try { using (var src=new SqliteConnection(new SqliteConnectionStringBuilder {DataSource=sourcePath,Mode=SqliteOpenMode.ReadOnly,Pooling=false}.ToString())) using (var dst=new SqliteConnection(new SqliteConnectionStringBuilder {DataSource=temp,Pooling=false}.ToString())) {src.Open();dst.Open();src.BackupDatabase(dst);} Validate(temp); _ = new Journal(temp); Validate(temp); File.Replace(temp,path,previous); return previous; }
        finally { if(File.Exists(temp)) File.Delete(temp); }
    }
}
