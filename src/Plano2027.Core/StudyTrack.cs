using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Plano2027.Core;

public record TrackOrigin(string Course, string Subject, string Path);
public record TrackEntry(string Title, string Subject, int Order, int Rank, int Phase, int Pages, string Hash, bool Compare, List<TrackOrigin> Origins);
public record TrackManifest(string Name, DateOnly Start, string Hour, string Caveat, List<TrackEntry> Items);
public record StudyPlan(string CollectionId, DateOnly Start, TimeOnly Hour, string Caveat);
public record Reading(StudyPdf Pdf, string Subject, int Phase, int Rank, bool Compare,
    string[] Courses, DateOnly? Next, int Reviews, int Attempts, int Hits, string? Mistake, int Minutes)
{
    public bool Seen => Pdf.Completed || Pdf.PagesRead>0 || Minutes>0 || Attempts>0 || Reviews>0;
    public string Stage => Phase switch { 1=>"Base comum", 2=>"Interseções", 3=>"Específicas", 4=>"Bônus", _=>"Curso" };
    public bool Matches(int filter, DateOnly day) => filter switch
    {
        1 => !Seen, 2 => Seen && !Pdf.Completed, 3 => Pdf.Completed, 4 => Seen,
        5 => Seen && Reviews==0, 6 => Next<=day, 7 => Reviews>0, 8 => Attempts>Hits,
        9 => Compare, 10 => Phase is 1 or 2, 11 => Phase==3, 12 => Phase==4, _ => true
    };
}
public record StudyBlock(TimeOnly Time, string Action, Reading? Material);

public sealed partial class Journal
{
    // Extensão aditiva: bases v5 anteriores permanecem legíveis e os campos antigos não mudam.
    private const string TrackSchema = """
        CREATE TABLE IF NOT EXISTS study_plans(
          collection_id TEXT PRIMARY KEY REFERENCES study_collections(id) ON DELETE CASCADE,
          start_day TEXT NOT NULL, hour TEXT NOT NULL, caveat TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS study_track(
          pdf_id TEXT PRIMARY KEY REFERENCES study_pdfs(id) ON DELETE CASCADE,
          hash TEXT NOT NULL UNIQUE, phase INTEGER NOT NULL CHECK(phase BETWEEN 1 AND 4),
          rank INTEGER NOT NULL, compare INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS study_origins(
          pdf_id TEXT NOT NULL REFERENCES study_track(pdf_id) ON DELETE CASCADE,
          course TEXT NOT NULL, subject TEXT NOT NULL, path TEXT UNIQUE NOT NULL COLLATE NOCASE);
        CREATE INDEX IF NOT EXISTS study_origins_pdf ON study_origins(pdf_id);
        CREATE TABLE IF NOT EXISTS study_practice(
          id INTEGER PRIMARY KEY, pdf_id TEXT NOT NULL REFERENCES study_pdfs(id) ON DELETE CASCADE,
          day TEXT NOT NULL, attempts INTEGER NOT NULL CHECK(attempts BETWEEN 1 AND 1000),
          hits INTEGER NOT NULL CHECK(hits BETWEEN 0 AND attempts), mistake TEXT NOT NULL);
        INSERT OR IGNORE INTO meta VALUES('study_track','1');
        """;

    private static StudyFolderScan ScanTrack(string root, string manifestPath)
    {
        var m=JsonSerializer.Deserialize<TrackManifest>(File.ReadAllText(manifestPath))
            ?? throw new InvalidDataException("Trilha inválida.");
        if (m.Items is not {Count:>0} || m.Items.Select(x=>x.Hash).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=m.Items.Count ||
            m.Items.Select(x=>x.Rank).Distinct().Count()!=m.Items.Count || m.Start==default ||
            !TimeOnly.TryParseExact(m.Hour,"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var hour) || hour.Hour>20)
            throw new InvalidDataException("Confira a ordem, o início e o horário da trilha.");
        if(root.StartsWith(@"\\",StringComparison.Ordinal)) throw new InvalidDataException("Escolha uma pasta local.");
        var parent=Directory.GetParent(root)!.FullName;
        var subjects=new List<ScannedSubject>();
        var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var group in m.Items.OrderBy(x=>x.Order).ThenBy(x=>x.Rank).GroupBy(x=>x.Subject))
        {
            var files=new List<ScannedPdf>();
            foreach(var entry in group)
            {
                if (entry.Origins is not {Count:>0} || entry.Pages is <1 or >50000 || entry.Phase is <1 or >4 ||
                    string.IsNullOrWhiteSpace(entry.Title) || string.IsNullOrWhiteSpace(entry.Subject) || entry.Subject.Length>90)
                    throw new InvalidDataException("Material incompleto na trilha.");
                string? target=null;
                foreach(var origin in entry.Origins)
                {
                    if (string.IsNullOrWhiteSpace(origin.Course) || Path.IsPathRooted(origin.Path) ||
                        origin.Path.Contains(':') || origin.Path.Split('/','\\').Contains("..") ||
                        !origin.Path.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("A trilha só aceita caminhos relativos para PDFs locais.");
                    var file=Path.GetFullPath(origin.Path,parent);
                    if (!paths.Add(file) || !File.Exists(file)) throw new InvalidDataException($"PDF ausente ou repetido: {entry.Title}");
                    using var input=File.OpenRead(file);
                    if (!Convert.ToHexString(SHA256.HashData(input)).Equals(entry.Hash,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"Arquivo diferente da versão catalogada: {entry.Title}. Confira antes de atualizar.");
                    target??=file;
                }
                files.Add(new(entry.Title,target!,entry.Pages,entry));
            }
            subjects.Add(new(group.Key,files));
        }
        return new(m.Name,root,subjects,m);
    }

    private static void SaveTrack(SqliteConnection c,SqliteTransaction tx,string id,StudyFolderScan scan)
    {
        var m=scan.Manifest!;
        void Exec(string sql,params (string,object?)[] args)
        {
            using var q=Command(c,sql,args); q.Transaction=tx; q.ExecuteNonQuery();
        }
        Exec("""
            INSERT INTO study_plans VALUES($id,$d,$h,$c)
            ON CONFLICT(collection_id) DO UPDATE SET caveat=excluded.caveat
            """,("$id",id),("$d",Day(m.Start)),("$h",m.Hour),("$c",m.Caveat));
        foreach (var file in scan.Subjects.SelectMany(s=>s.Pdfs))
        {
            var e=file.Entry!;
            using var find=Command(c,"SELECT p.id FROM study_pdfs p JOIN study_subjects s ON p.subject_id=s.id WHERE p.file_path=$f AND s.collection_id=$c AND s.name=$n",
                ("$f",file.FilePath),("$c",id),("$n",e.Subject));
            find.Transaction=tx;
            var pid=find.ExecuteScalar() as string ?? throw new InvalidOperationException("Material já associado a outra coleção ou matéria. Nenhum progresso foi substituído.");
            Exec("""
                INSERT INTO study_track VALUES($p,$h,$ph,$r,$c)
                ON CONFLICT(pdf_id) DO UPDATE SET phase=excluded.phase,rank=excluded.rank,compare=excluded.compare
                WHERE hash=excluded.hash
                """,("$p",pid),("$h",e.Hash.ToUpperInvariant()),("$ph",e.Phase),("$r",e.Rank),("$c",e.Compare));
            using var changed=Command(c,"SELECT changes()"); changed.Transaction=tx;
            if(Convert.ToInt32(changed.ExecuteScalar())!=1) throw new InvalidDataException("Conteúdo alterado. Confira a edição do PDF.");
            Exec("DELETE FROM study_origins WHERE pdf_id=$p",("$p",pid));
            foreach(var origin in e.Origins)
                Exec("INSERT INTO study_origins VALUES($p,$c,$s,$f)",("$p",pid),("$c",origin.Course),
                    ("$s",origin.Subject),("$f",Path.GetFullPath(origin.Path,Directory.GetParent(scan.RootPath)!.FullName)));
        }
    }

    public StudyPlan? Plan(string? collection=null)
    {
        using var c=Open(); using var q=Command(c,"SELECT * FROM study_plans WHERE $id IS NULL OR collection_id=$id ORDER BY start_day LIMIT 1",("$id",collection));
        using var r=q.ExecuteReader();
        return r.Read()? new(r.GetString(0),DateOnly.ParseExact(r.GetString(1),"yyyy-MM-dd",CultureInfo.InvariantCulture),
            TimeOnly.ParseExact(r.GetString(2),"HH:mm",CultureInfo.InvariantCulture),r.GetString(3)):null;
    }

    public void SetPlanHour(string id,TimeOnly hour)
    {
        // Apenas uma preferência, sem janela obrigatória.
        using var c=Open(); using var q=Command(c,"UPDATE study_plans SET hour=$h WHERE collection_id=$id",
            ("$h",hour.ToString("HH:mm",CultureInfo.InvariantCulture)),("$id",id));
        if(q.ExecuteNonQuery()!=1) throw new InvalidOperationException("Trilha não encontrada.");
    }

    public List<Reading> Readings(string collection)
    {
        using var c=Open(); using var q=Command(c,"""
            WITH practice AS (SELECT pdf_id,sum(attempts) a,sum(hits) h FROM study_practice GROUP BY pdf_id),
                 focus AS (SELECT pdf_id,sum(minutes) m FROM study_sessions GROUP BY pdf_id)
            SELECT p.id,p.subject_id,p.title,p.file_path,p.sort_order,p.total_pages,p.pages_read,p.completed,p.completed_date,
                   s.name,coalesce(t.phase,0),coalesce(t.rank,p.sort_order),coalesce(t.compare,0),
                   (SELECT group_concat(DISTINCT course) FROM study_origins WHERE pdf_id=p.id),
                   CASE WHEN r.status='active' THEN r.next_date END,coalesce(r.repetitions,0),
                   coalesce(a.a,0),coalesce(a.h,0),
                   (SELECT mistake FROM study_practice WHERE pdf_id=p.id AND mistake<>'' ORDER BY id DESC LIMIT 1),coalesce(f.m,0)
            FROM study_pdfs p JOIN study_subjects s ON s.id=p.subject_id
            LEFT JOIN study_track t ON t.pdf_id=p.id LEFT JOIN spaced_reviews r ON r.pdf_id=p.id
            LEFT JOIN practice a ON a.pdf_id=p.id LEFT JOIN focus f ON f.pdf_id=p.id
            WHERE s.collection_id=$c ORDER BY t.rank,s.sort_order,p.sort_order,p.title
            """,("$c",collection));
        var result=new List<Reading>(); using var r=q.ExecuteReader();
        DateOnly? Date(int i)=>r.IsDBNull(i)?null:DateOnly.ParseExact(r.GetString(i),"yyyy-MM-dd",CultureInfo.InvariantCulture);
        while(r.Read())
        {
            var pdf=new StudyPdf(r.GetString(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetInt32(4),
                r.IsDBNull(5)?null:r.GetInt32(5),r.GetInt32(6),r.GetBoolean(7),Date(8));
            result.Add(new(pdf,r.GetString(9),r.GetInt32(10),r.GetInt32(11),r.GetBoolean(12),
                r.IsDBNull(13)?[]:r.GetString(13).Split(','),Date(14),r.GetInt32(15),r.GetInt32(16),r.GetInt32(17),
                r.IsDBNull(18)?null:r.GetString(18),r.GetInt32(19)));
        }
        return result;
    }

    public void Practice(string pdf, DateOnly today,int attempts,int hits,string mistake)
    {
        if(attempts is <1 or >1000 || hits<0 || hits>attempts || mistake.Length>1000)
            throw new ArgumentException("Use 1 a 1.000 questões, acertos entre 0 e o total e até 1.000 caracteres.");
        using var c=Open(); using var tx=c.BeginTransaction();
        using var insert=Command(c,"INSERT INTO study_practice(pdf_id,day,attempts,hits,mistake) VALUES($p,$d,$a,$h,$m)",
            ("$p",pdf),("$d",Day(today)),("$a",attempts),("$h",hits),("$m",mistake.Trim()));
        insert.Transaction=tx; insert.ExecuteNonQuery();
        ScheduleActive(c,tx,pdf,today);
        if(!string.IsNullOrWhiteSpace(mistake)){
            using var note=Command(c,"INSERT INTO active_notes(day,pdf_id,note) VALUES($d,$p,$n)",("$d",Day(today)),("$p",pdf),("$n",mistake.Trim()));
            note.Transaction=tx;note.ExecuteNonQuery();
        }
        tx.Commit();
    }
    private static void AdvanceReview(SqliteConnection c, SqliteTransaction tx, string pdf, DateOnly today)
    {
            using var sooner=Command(c,"""
                UPDATE spaced_reviews SET next_date=$n,interval_days=1,status='active'
                WHERE pdf_id=$p AND (next_date>$n OR status='done')
                """,("$n",Day(NextNonSunday(today.AddDays(1)))),("$p",pdf));
            sooner.Transaction=tx; sooner.ExecuteNonQuery();
    }

    // Sugestões derivadas, não compromissos gravados. Nada acumula por faltar um dia.
    public static List<StudyBlock> Blocks(StudyPlan plan,IReadOnlyList<Reading> library,DateOnly day)
    {
        if(day<plan.Start || day.DayOfWeek==DayOfWeek.Sunday) return [];
        return AtStep(plan,library,day,0);
    }
    private static List<StudyBlock> AtStep(StudyPlan plan,IReadOnlyList<Reading> library,DateOnly day,int step)
    {
        var available=library.Where(x=>!x.Pdf.Completed && x.Phase is >=1 and <=3).OrderBy(x=>x.Rank).ToList();
        int phase=available.FirstOrDefault()?.Phase??0;
        var pool=available.Where(x=>x.Phase==phase).GroupBy(x=>x.Pdf.SubjectId)
            .Select(g=>g.OrderByDescending(x=>x.Pdf.PagesRead>0).First()).ToList();
        var blocks=new List<StudyBlock>();
        var due=library.Where(x=>x.Next<=day).OrderBy(x=>x.Next).ThenByDescending(x=>x.Attempts-x.Hits).FirstOrDefault();
        for(int n=0;n<2;n++)
        {
            Reading? item=pool.Count>0?pool[(int)((2L*step+n)%pool.Count)]:null;
            blocks.Add(new(plan.Hour.AddHours(n),item==null?"Revisão livre":n==1 && pool.Count==1?"Aplicar e praticar":item.Pdf.PagesRead>0?"Retomar":"Estudar",item));
        }
        var errors=library.Where(x=>x.Attempts>x.Hits && (x.Next==null || x.Next<=day)).OrderByDescending(x=>x.Attempts-x.Hits).FirstOrDefault();
        blocks.Add(new(plan.Hour.AddHours(2),due!=null?"Revisar de memória":day.DayOfWeek==DayOfWeek.Saturday?"Simulado misto":"Questões e correção",
            due??errors??blocks[0].Material));
        return blocks;
    }
}
