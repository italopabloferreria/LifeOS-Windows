using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Plano2027.Core;

public sealed record ScannedPdf(string Title, string FilePath, int? TotalPages, TrackEntry? Entry=null);
public sealed record ScannedSubject(string Name, List<ScannedPdf> Pdfs);
public sealed record StudyFolderScan(string SuggestedName, string RootPath, List<ScannedSubject> Subjects, TrackManifest? Manifest=null)
{
    public int TotalPdfs => Subjects.Sum(s => s.Pdfs.Count);
}

public sealed record StudyCollection(string Id, string Name, string Pillar, string RootPath, DateOnly CreatedDate);

public sealed record StudySubject(
    string Id,
    string CollectionId,
    string Name,
    string? PlantId,
    int TotalPdfs,
    int CompletedPdfs,
    int PagesRead,
    int TotalPages)
{
    public int Percent => TotalPdfs == 0 ? 0 : (int)((long)CompletedPdfs * 100 / TotalPdfs);
    public string ProgressText => TotalPages > 0
        ? $"{CompletedPdfs}/{TotalPdfs} PDFs ({Percent}%) · {PagesRead}/{TotalPages} págs"
        : $"{CompletedPdfs}/{TotalPdfs} PDFs ({Percent}%) · {PagesRead} págs";
}

public sealed record StudyPdf(
    string Id,
    string SubjectId,
    string Title,
    string FilePath,
    int SortOrder,
    int? TotalPages,
    int PagesRead,
    bool Completed,
    DateOnly? CompletedDate)
{
    public string PagesLabel => TotalPages is int tp
        ? $"{PagesRead} / {tp} págs"
        : PagesRead > 0 ? $"{PagesRead} págs lidas" : "Páginas não informadas";
}

public sealed record SpacedReviewItem(
    string Id,
    string PdfId,
    string PdfTitle,
    string SubjectName,
    string CollectionName,
    DateOnly NextDate,
    int IntervalDays,
    int Repetitions,
    DateOnly? LastReviewedDate);

public sealed record StudyImportResult(string CollectionId, int SubjectsAdded, int PdfsAdded, int PlantsCreated);

public enum ReviewEase { Dificil, Bom, Facil, ConcluirCiclo }

public sealed partial class Journal
{
    private const string StudiesSchema = """
        CREATE TABLE IF NOT EXISTS study_collections(
          id TEXT PRIMARY KEY NOT NULL,
          name TEXT NOT NULL,
          pillar TEXT NOT NULL DEFAULT 'Estudos',
          root_path TEXT NOT NULL UNIQUE COLLATE NOCASE,
          created_date TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS study_subjects(
          id TEXT PRIMARY KEY NOT NULL,
          collection_id TEXT NOT NULL REFERENCES study_collections(id) ON DELETE CASCADE,
          name TEXT NOT NULL COLLATE NOCASE,
          plant_id TEXT REFERENCES garden_plants(id) ON DELETE SET NULL,
          sort_order INTEGER NOT NULL DEFAULT 0,
          UNIQUE(collection_id, name)
        );
        CREATE TABLE IF NOT EXISTS study_pdfs(
          id TEXT PRIMARY KEY NOT NULL,
          subject_id TEXT NOT NULL REFERENCES study_subjects(id) ON DELETE CASCADE,
          title TEXT NOT NULL,
          file_path TEXT NOT NULL UNIQUE COLLATE NOCASE,
          sort_order INTEGER NOT NULL DEFAULT 0,
          total_pages INTEGER CHECK(total_pages IS NULL OR total_pages BETWEEN 1 AND 50000),
          pages_read INTEGER NOT NULL DEFAULT 0 CHECK(pages_read >= 0),
          completed INTEGER NOT NULL DEFAULT 0 CHECK(completed IN (0,1)),
          completed_date TEXT
        );
        CREATE TABLE IF NOT EXISTS study_sessions(
          id INTEGER PRIMARY KEY AUTOINCREMENT,
          pdf_id TEXT REFERENCES study_pdfs(id) ON DELETE SET NULL,
          subject_id TEXT REFERENCES study_subjects(id) ON DELETE SET NULL,
          session_date TEXT NOT NULL,
          minutes INTEGER NOT NULL CHECK(minutes BETWEEN 0 AND 1440),
          pages_delta INTEGER NOT NULL DEFAULT 0 CHECK(pages_delta >= 0)
        );
        CREATE TABLE IF NOT EXISTS spaced_reviews(
          id TEXT PRIMARY KEY NOT NULL,
          pdf_id TEXT NOT NULL UNIQUE REFERENCES study_pdfs(id) ON DELETE CASCADE,
          next_date TEXT NOT NULL,
          interval_days INTEGER NOT NULL DEFAULT 1 CHECK(interval_days BETWEEN 1 AND 365),
          repetitions INTEGER NOT NULL DEFAULT 0,
          last_reviewed_date TEXT,
          status TEXT NOT NULL DEFAULT 'active' CHECK(status IN ('active','done'))
        );
        """;

    private static readonly Regex NaturalChunk = new(@"(\d+|\D+)", RegexOptions.Compiled);
    private static readonly Regex PdfPagesCountRx = new(@"/Type\s*/Pages\b[^>]{0,400}?/Count\s+(\d+)|/Count\s+(\d+)[^>]{0,400}?/Type\s*/Pages\b", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex PdfLinearizedNRx = new(@"/Linearized\b[^>]{0,200}?/N\s+(\d+)", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex PdfLeafPageRx = new(@"/Type\s*/Page(?![a-zA-Z])", RegexOptions.Compiled);

    private sealed class NaturalComparer : IComparer<string?>
    {
        public static readonly NaturalComparer Instance = new();
        public int Compare(string? a, string? b)
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a is null) return -1;
            if (b is null) return 1;
            var ca = NaturalChunk.Matches(a);
            var cb = NaturalChunk.Matches(b);
            int len = Math.Min(ca.Count, cb.Count);
            for (int i = 0; i < len; i++)
            {
                string sa = ca[i].Value, sb = cb[i].Value;
                if (long.TryParse(sa, NumberStyles.None, CultureInfo.InvariantCulture, out long na) &&
                    long.TryParse(sb, NumberStyles.None, CultureInfo.InvariantCulture, out long nb))
                {
                    int cmp = na.CompareTo(nb);
                    if (cmp != 0) return cmp;
                }
                else
                {
                    int cmp = string.Compare(sa, sb, StringComparison.CurrentCultureIgnoreCase);
                    if (cmp != 0) return cmp;
                }
            }
            return ca.Count.CompareTo(cb.Count);
        }
    }

    public static int? TryReadPdfPageCount(string pdfPath)
    {
        try
        {
            var info = new FileInfo(pdfPath);
            if (!info.Exists || info.Length == 0 || info.Length > 150L * 1024 * 1024) return null;
            // Read ASCII/Latin1 view; shortcut: very large PDFs >12MB scan head+tail for /Pages /Count, upgrade to dedicated PDF parser if compressed XRef streams become common
            string text;
            if (info.Length <= 12 * 1024 * 1024)
            {
                text = Encoding.Latin1.GetString(File.ReadAllBytes(pdfPath));
            }
            else
            {
                const int slice = 2 * 1024 * 1024;
                var buf = new byte[slice * 2];
                using var fs = File.OpenRead(pdfPath);
                int r1 = fs.Read(buf, 0, slice);
                fs.Seek(-slice, SeekOrigin.End);
                int r2 = fs.Read(buf, r1, slice);
                text = Encoding.Latin1.GetString(buf, 0, r1 + r2);
            }

            var lin = PdfLinearizedNRx.Match(text);
            if (lin.Success && int.TryParse(lin.Groups[1].Value, out int ln) && ln is >= 1 and <= 50000)
                return ln;

            int maxCount = 0;
            foreach (Match m in PdfPagesCountRx.Matches(text))
            {
                string raw = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                if (int.TryParse(raw, out int n) && n > maxCount && n <= 50000) maxCount = n;
            }
            if (maxCount > 0) return maxCount;

            if (info.Length <= 12 * 1024 * 1024)
            {
                int leaves = PdfLeafPageRx.Matches(text).Count;
                if (leaves is >= 1 and <= 50000) return leaves;
            }
        }
        catch { }
        return null;
    }

    public static DateOnly NextNonSunday(DateOnly date) =>
        date.DayOfWeek == DayOfWeek.Sunday ? date.AddDays(1) : date;

    public static StudyFolderScan ScanStudyFolder(string rootFolderPath)
    {
        if (string.IsNullOrWhiteSpace(rootFolderPath)) throw new ArgumentException("Escolha uma pasta.");
        string fullRoot = Path.GetFullPath(rootFolderPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!Directory.Exists(fullRoot)) throw new DirectoryNotFoundException("Pasta não encontrada.");

        var manifest=Path.Combine(fullRoot,"LifeOS.trilha.json");
        if(File.Exists(manifest)) return ScanTrack(fullRoot,manifest);
        string collectionName = Path.GetFileName(fullRoot);
        if (string.IsNullOrWhiteSpace(collectionName)) collectionName = "Concurso";

        var subjects = new List<ScannedSubject>();
        var subdirs = Directory.GetDirectories(fullRoot).OrderBy(Path.GetFileName, NaturalComparer.Instance).ToList();
        foreach (var dir in subdirs)
        {
            var pdfs = Directory.EnumerateFiles(dir, "*.pdf", SearchOption.AllDirectories)
                .OrderBy(p => Path.GetRelativePath(dir, p), NaturalComparer.Instance)
                .Select(p => new ScannedPdf(Path.GetFileNameWithoutExtension(p), Path.GetFullPath(p), TryReadPdfPageCount(p)))
                .ToList();
            if (pdfs.Count > 0)
                subjects.Add(new(Path.GetFileName(dir), pdfs));
        }

        var rootPdfs = Directory.EnumerateFiles(fullRoot, "*.pdf", SearchOption.TopDirectoryOnly)
            .OrderBy(Path.GetFileName, NaturalComparer.Instance)
            .Select(p => new ScannedPdf(Path.GetFileNameWithoutExtension(p), Path.GetFullPath(p), TryReadPdfPageCount(p)))
            .ToList();
        if (rootPdfs.Count > 0)
            subjects.Add(new(subjects.Count == 0 ? collectionName : "Geral", rootPdfs));

        if (subjects.Count == 0)
            throw new InvalidOperationException("Nenhum arquivo PDF foi encontrado nesta pasta ou em suas subpastas.");

        return new StudyFolderScan(collectionName, fullRoot, subjects);
    }

    public StudyImportResult ImportStudyFolder(string rootFolderPath, string? collectionName, string pillar, bool createPlants, DateOnly today)
    {
        return ImportScan(ScanStudyFolder(rootFolderPath),collectionName,pillar,createPlants,today);
    }

    public StudyImportResult ImportScan(StudyFolderScan scan,string? collectionName,string pillar,bool createPlants,DateOnly today)
    {
        string name = GardenName(string.IsNullOrWhiteSpace(collectionName) ? scan.SuggestedName : collectionName, "um nome para a coleção");
        pillar = GardenName(string.IsNullOrWhiteSpace(pillar) ? "Estudos" : pillar, "um pilar");

        using var c = Open();
        using var tx = c.BeginTransaction();

        if(scan.Manifest==null)
        {
            using var overlap=Command(c,"SELECT path FROM study_origins");
            overlap.Transaction=tx;
            using var paths=overlap.ExecuteReader();
            var known=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while(paths.Read()) known.Add(paths.GetString(0));
            if(scan.Subjects.SelectMany(s=>s.Pdfs).Any(p=>known.Contains(p.FilePath)))
                throw new InvalidOperationException("Esta pasta já participa da trilha. Use o filtro de curso para evitar duplicatas.");
        }
        string collectionId;
        using (var existingCol = Command(c, "SELECT id FROM study_collections WHERE root_path=$rp", ("$rp", scan.RootPath)))
        {
            existingCol.Transaction = tx;
            var found = existingCol.ExecuteScalar() as string;
            if (found is not null)
            {
                collectionId = found;
                using var updCol = Command(c, "UPDATE study_collections SET name=$n,pillar=$p WHERE id=$id", ("$n", name), ("$p", pillar), ("$id", collectionId));
                updCol.Transaction = tx;
                updCol.ExecuteNonQuery();
            }
            else
            {
                collectionId = Guid.NewGuid().ToString("N");
                using var insCol = Command(c, "INSERT INTO study_collections(id,name,pillar,root_path,created_date) VALUES($id,$n,$p,$rp,$d)",
                    ("$id", collectionId), ("$n", name), ("$p", pillar), ("$rp", scan.RootPath), ("$d", Day(today)));
                insCol.Transaction = tx;
                insCol.ExecuteNonQuery();
            }
        }

        var speciesValues = Enum.GetValues<PlantSpecies>();
        int speciesIndex = 0;
        int subjectsAdded = 0, pdfsAdded = 0, plantsCreated = 0;

        for (int sIdx = 0; sIdx < scan.Subjects.Count; sIdx++)
        {
            var sub = scan.Subjects[sIdx];
            string subName = sub.Name.Length > 90 ? sub.Name[..90] : sub.Name;
            string subjectId;
            string? plantId = null;

            using (var existingSub = Command(c, "SELECT id,plant_id FROM study_subjects WHERE collection_id=$cid AND name=$n", ("$cid", collectionId), ("$n", subName)))
            {
                existingSub.Transaction = tx;
                using var r = existingSub.ExecuteReader();
                if (r.Read())
                {
                    subjectId = r.GetString(0);
                    plantId = r.IsDBNull(1) ? null : r.GetString(1);
                }
                else
                {
                    r.Close();
                    subjectId = Guid.NewGuid().ToString("N");
                    using var insSub = Command(c, "INSERT INTO study_subjects(id,collection_id,name,plant_id,sort_order) VALUES($id,$cid,$n,NULL,$ord)",
                        ("$id", subjectId), ("$cid", collectionId), ("$n", subName), ("$ord", sIdx));
                    insSub.Transaction = tx;
                    insSub.ExecuteNonQuery();
                    subjectsAdded++;
                }
            }

            if (createPlants && plantId is null)
            {
                using var findPlant = Command(c, "SELECT id FROM garden_plants WHERE pillar=$p AND bed=$b AND subject=$s",
                    ("$p", pillar), ("$b", name), ("$s", subName));
                findPlant.Transaction = tx;
                plantId = findPlant.ExecuteScalar() as string;
                if (plantId is null)
                {
                    plantId = Guid.NewGuid().ToString("N");
                    var sp = speciesValues[speciesIndex % speciesValues.Length];
                    speciesIndex++;
                    using var insPlant = Command(c, "INSERT INTO garden_plants(id,pillar,bed,subject,species,goal,completed) VALUES($id,$p,$b,$s,$sp,$g,0)",
                        ("$id", plantId), ("$p", pillar), ("$b", name), ("$s", subName), ("$sp", (int)sp), ("$g", Math.Max(1, sub.Pdfs.Count)));
                    insPlant.Transaction = tx;
                    insPlant.ExecuteNonQuery();
                    plantsCreated++;
                }
                using var linkSub = Command(c, "UPDATE study_subjects SET plant_id=$pid WHERE id=$sid", ("$pid", plantId), ("$sid", subjectId));
                linkSub.Transaction = tx;
                linkSub.ExecuteNonQuery();
            }

            for (int pIdx = 0; pIdx < sub.Pdfs.Count; pIdx++)
            {
                var pdf = sub.Pdfs[pIdx];
                using var existsPdf = Command(c, "SELECT id,total_pages FROM study_pdfs WHERE file_path=$fp", ("$fp", pdf.FilePath));
                existsPdf.Transaction = tx;
                using var pr = existsPdf.ExecuteReader();
                if (pr.Read())
                {
                    string existingPdfId = pr.GetString(0);
                    bool missingPages = pr.IsDBNull(1);
                    pr.Close();
                    if (missingPages && pdf.TotalPages is int tp)
                    {
                        using var updPages = Command(c, "UPDATE study_pdfs SET total_pages=$tp WHERE id=$id", ("$tp", tp), ("$id", existingPdfId));
                        updPages.Transaction = tx;
                        updPages.ExecuteNonQuery();
                    }
                    continue;
                }
                pr.Close();
                using var insPdf = Command(c, """
                    INSERT INTO study_pdfs(id,subject_id,title,file_path,sort_order,total_pages,pages_read,completed,completed_date)
                    VALUES($id,$sid,$t,$fp,$ord,$tp,0,0,NULL)
                    """, ("$id", Guid.NewGuid().ToString("N")), ("$sid", subjectId), ("$t", pdf.Title), ("$fp", pdf.FilePath), ("$ord", pIdx), ("$tp", pdf.TotalPages));
                insPdf.Transaction = tx;
                insPdf.ExecuteNonQuery();
                pdfsAdded++;
            }

            SyncSubjectPlant(c, tx, subjectId);
        }

        if(scan.Manifest is not null) SaveTrack(c,tx,collectionId,scan);
        tx.Commit();
        return new StudyImportResult(collectionId, subjectsAdded, pdfsAdded, plantsCreated);
    }

    private static void SyncSubjectPlant(SqliteConnection c, SqliteTransaction tx, string subjectId)
    {
        using var get = Command(c, "SELECT plant_id FROM study_subjects WHERE id=$sid", ("$sid", subjectId));
        get.Transaction = tx;
        var plantId = get.ExecuteScalar() as string;
        if (plantId is null) return;

        using var counts = Command(c, "SELECT COUNT(*), COALESCE(SUM(completed),0) FROM study_pdfs WHERE subject_id=$sid", ("$sid", subjectId));
        counts.Transaction = tx;
        using var r = counts.ExecuteReader();
        if (!r.Read()) return;
        int total = Math.Max(1, r.GetInt32(0));
        int done = Math.Min(total, r.GetInt32(1));
        r.Close();

        using var upd = Command(c, "UPDATE garden_plants SET goal=$g,completed=$d WHERE id=$pid", ("$g", total), ("$d", done), ("$pid", plantId));
        upd.Transaction = tx;
        upd.ExecuteNonQuery();
    }

    private static void EnsureSpacedReview(SqliteConnection c, SqliteTransaction tx, string pdfId, DateOnly today)
    {
        var next = NextNonSunday(today.AddDays(1));
        using var ins = Command(c, """
            INSERT INTO spaced_reviews(id,pdf_id,next_date,interval_days,repetitions,last_reviewed_date,status)
            VALUES($id,$pid,$nd,1,0,NULL,'active')
            ON CONFLICT(pdf_id) DO NOTHING
            """, ("$id", Guid.NewGuid().ToString("N")), ("$pid", pdfId), ("$nd", Day(next)));
        ins.Transaction = tx;
        ins.ExecuteNonQuery();
    }

    public List<StudyCollection> StudyCollections()
    {
        using var c = Open();
        using var q = Command(c, "SELECT id,name,pillar,root_path,created_date FROM study_collections ORDER BY name COLLATE NOCASE");
        using var r = q.ExecuteReader();
        var list = new List<StudyCollection>();
        while (r.Read())
            list.Add(new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), DateOnly.ParseExact(r.GetString(4), "yyyy-MM-dd", CultureInfo.InvariantCulture)));
        return list;
    }

    public List<StudySubject> StudySubjects(string collectionId)
    {
        using var c = Open();
        using var q = Command(c, """
            SELECT s.id,s.collection_id,s.name,s.plant_id,
                   COUNT(p.id), COALESCE(SUM(p.completed),0), COALESCE(SUM(p.pages_read),0), COALESCE(SUM(COALESCE(p.total_pages,0)),0)
            FROM study_subjects s
            LEFT JOIN study_pdfs p ON p.subject_id=s.id
            WHERE s.collection_id=$cid
            GROUP BY s.id,s.collection_id,s.name,s.plant_id,s.sort_order
            ORDER BY s.sort_order,s.name COLLATE NOCASE
            """, ("$cid", collectionId));
        using var r = q.ExecuteReader();
        var list = new List<StudySubject>();
        while (r.Read())
            list.Add(new(r.GetString(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3),
                r.GetInt32(4), r.GetInt32(5), r.GetInt32(6), r.GetInt32(7)));
        return list;
    }

    public List<StudyPdf> StudyPdfs(string subjectId)
    {
        using var c = Open();
        using var q = Command(c, """
            SELECT id,subject_id,title,file_path,sort_order,total_pages,pages_read,completed,completed_date
            FROM study_pdfs
            WHERE subject_id=$sid
            ORDER BY sort_order,title COLLATE NOCASE
            """, ("$sid", subjectId));
        using var r = q.ExecuteReader();
        var list = new List<StudyPdf>();
        while (r.Read())
            list.Add(new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4),
                r.IsDBNull(5) ? null : r.GetInt32(5), r.GetInt32(6), r.GetInt32(7) == 1,
                r.IsDBNull(8) ? null : DateOnly.ParseExact(r.GetString(8), "yyyy-MM-dd", CultureInfo.InvariantCulture)));
        return list;
    }

    public void SetPdfCompleted(string pdfId, bool completed, DateOnly today)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        using var get = Command(c, "SELECT subject_id,total_pages,pages_read FROM study_pdfs WHERE id=$id", ("$id", pdfId));
        get.Transaction = tx;
        using var r = get.ExecuteReader();
        if (!r.Read()) throw new InvalidOperationException("PDF não encontrado.");
        string subjectId = r.GetString(0);
        int? totalPages = r.IsDBNull(1) ? null : r.GetInt32(1);
        int pagesRead = r.GetInt32(2);
        r.Close();

        int nextPages = completed && totalPages is int tp && pagesRead < tp ? tp : pagesRead;
        using var upd = Command(c, "UPDATE study_pdfs SET completed=$c,completed_date=$d,pages_read=$pr WHERE id=$id",
            ("$c", completed ? 1 : 0), ("$d", completed ? Day(today) : null), ("$pr", nextPages), ("$id", pdfId));
        upd.Transaction = tx;
        upd.ExecuteNonQuery();

        if (completed) ScheduleActive(c, tx, pdfId, today);
        SyncSubjectPlant(c, tx, subjectId);
        tx.Commit();
    }

    public void UpdatePdfPages(string pdfId, int pagesRead, int? totalPages, DateOnly today, int sessionMinutes = 0, bool scheduleReview = true)
    {
        if (pagesRead < 0 || pagesRead > 50000) throw new ArgumentException("Informe páginas lidas entre 0 e 50.000.");
        if (totalPages is < 1 or > 50000) throw new ArgumentException("Informe o total de páginas entre 1 e 50.000.");
        if (totalPages is int tp && pagesRead > tp) throw new ArgumentException("Páginas lidas não podem ultrapassar o total de páginas.");
        if (sessionMinutes is < 0 or > 1440) throw new ArgumentException("Minutos da sessão devem ficar entre 0 e 1.440.");

        using var c = Open();
        using var tx = c.BeginTransaction();
        using var get = Command(c, "SELECT subject_id,pages_read FROM study_pdfs WHERE id=$id", ("$id", pdfId));
        get.Transaction = tx;
        using var r = get.ExecuteReader();
        if (!r.Read()) throw new InvalidOperationException("PDF não encontrado.");
        string subjectId = r.GetString(0);
        int previousPages = r.GetInt32(1);
        r.Close();

        using var upd = Command(c, "UPDATE study_pdfs SET pages_read=$pr,total_pages=$tp,completed=CASE WHEN $pr<$tp THEN 0 ELSE completed END,completed_date=CASE WHEN $pr<$tp THEN NULL ELSE completed_date END WHERE id=$id",
            ("$pr", pagesRead), ("$tp", totalPages), ("$id", pdfId));
        upd.Transaction = tx;
        upd.ExecuteNonQuery();

        int delta = Math.Max(0, pagesRead - previousPages);
        if (delta > 0 || sessionMinutes > 0)
        {
            using var ses = Command(c, "INSERT INTO study_sessions(pdf_id,subject_id,session_date,minutes,pages_delta) VALUES($pid,$sid,$d,$m,$pd)",
                ("$pid", pdfId), ("$sid", subjectId), ("$d", Day(today)), ("$m", sessionMinutes), ("$pd", delta));
            ses.Transaction = tx;
            ses.ExecuteNonQuery();
        }
        SyncSubjectPlant(c,tx,subjectId);
        if (scheduleReview && pagesRead > 0)
        {
            EnsureSpacedReview(c, tx, pdfId, today);
            if (delta>0) AdvanceReview(c,tx,pdfId,today);
        }

        tx.Commit();
    }

    public void LogStudySession(string? pdfId, string? subjectId, DateOnly today, int minutes, int pagesDelta = 0)
    {
        if (minutes is < 1 or > 1440) throw new ArgumentException("Informe entre 1 e 1.440 minutos.");
        if (pagesDelta < 0) throw new ArgumentException("Páginas lidas não podem ser negativas.");
        using var c = Open();
        using var tx = c.BeginTransaction();
        using var ses = Command(c, "INSERT INTO study_sessions(pdf_id,subject_id,session_date,minutes,pages_delta) VALUES($pid,$sid,$d,$m,$pd)",
            ("$pid", pdfId), ("$sid", subjectId), ("$d", Day(today)), ("$m", minutes), ("$pd", pagesDelta));
        ses.Transaction = tx;
        ses.ExecuteNonQuery();
        if (pdfId is not null)
            EnsureSpacedReview(c, tx, pdfId, today);
        tx.Commit();
    }

    public int StudyMinutesInRange(DateOnly start, DateOnly end)
    {
        using var c = Open();
        using var q = Command(c, "SELECT COALESCE(SUM(minutes),0) FROM study_sessions WHERE session_date BETWEEN $s AND $e", ("$s", Day(start)), ("$e", Day(end)));
        return Convert.ToInt32(q.ExecuteScalar());
    }

    public List<SpacedReviewItem> DueSpacedReviews(DateOnly upToDate)
    {
        using var c = Open();
        using var q = Command(c, """
            SELECT r.id,r.pdf_id,p.title,s.name,col.name,r.next_date,r.interval_days,r.repetitions,r.last_reviewed_date
            FROM spaced_reviews r
            JOIN study_pdfs p ON p.id=r.pdf_id
            JOIN study_subjects s ON s.id=p.subject_id
            JOIN study_collections col ON col.id=s.collection_id
            WHERE r.status='active' AND r.next_date<=$d
            ORDER BY r.next_date,col.name,s.name,p.sort_order
            """, ("$d", Day(upToDate)));
        using var r = q.ExecuteReader();
        var list = new List<SpacedReviewItem>();
        while (r.Read())
            list.Add(new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
                DateOnly.ParseExact(r.GetString(5), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                r.GetInt32(6), r.GetInt32(7),
                r.IsDBNull(8) ? null : DateOnly.ParseExact(r.GetString(8), "yyyy-MM-dd", CultureInfo.InvariantCulture)));
        return list;
    }

    public void CompleteSpacedReview(string reviewId, ReviewEase ease, DateOnly today)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        using var get = Command(c, "SELECT interval_days,repetitions FROM spaced_reviews WHERE id=$id AND status='active'", ("$id", reviewId));
        get.Transaction = tx;
        using var r = get.ExecuteReader();
        if (!r.Read()) throw new InvalidOperationException("Revisão espaçada não encontrada.");
        int currentInterval = r.GetInt32(0);
        int reps = r.GetInt32(1);
        r.Close();

        using var history=Command(c,"INSERT OR IGNORE INTO review_history(pdf_id,day) SELECT pdf_id,$d FROM spaced_reviews WHERE id=$id",("$d",Day(today)),("$id",reviewId));
        history.Transaction=tx;
        history.ExecuteNonQuery();

        using var remove=Command(c,"DELETE FROM review_steps WHERE pdf_id=(SELECT pdf_id FROM spaced_reviews WHERE id=$id) AND ($all OR due<=$d)",("$id",reviewId),("$d",Day(today)),("$all",ease==ReviewEase.ConcluirCiclo));
        remove.Transaction=tx;bool removeRowsFinished=remove.ExecuteNonQuery()>0;
        using var future=Command(c,"SELECT min(due) FROM review_steps WHERE pdf_id=(SELECT pdf_id FROM spaced_reviews WHERE id=$id)",("$id",reviewId));
        future.Transaction=tx;
        if(future.ExecuteScalar() is string nextStep)
        {
            var date=DateOnly.ParseExact(nextStep,"yyyy-MM-dd",CultureInfo.InvariantCulture);
            if(ease==ReviewEase.Dificil && date>NextNonSunday(today.AddDays(1))) date=NextNonSunday(today.AddDays(1));
            using var edit=Command(c,"UPDATE spaced_reviews SET next_date=$n,interval_days=$i,repetitions=repetitions+1,last_reviewed_date=$d WHERE id=$id",
                ("$n",Day(date)),("$i",Math.Clamp(date.DayNumber-today.DayNumber,1,365)),("$d",Day(today)),("$id",reviewId));
            edit.Transaction=tx; edit.ExecuteNonQuery();tx.Commit();return;
        }
        if (ease == ReviewEase.ConcluirCiclo || removeRowsFinished)
        {
            using var done = Command(c, "UPDATE spaced_reviews SET status='done',last_reviewed_date=$d,repetitions=$rep WHERE id=$id",
                ("$d", Day(today)), ("$rep", reps + 1), ("$id", reviewId));
            done.Transaction = tx;
            done.ExecuteNonQuery();
            tx.Commit();
            return;
        }

        int nextInterval = ease switch
        {
            ReviewEase.Dificil => Math.Min(30, Math.Max(2, currentInterval <= 1 ? 2 : (int)Math.Ceiling(currentInterval * 1.2))),
            ReviewEase.Bom => currentInterval switch { <= 1 => 7, <= 7 => 15, <= 15 => 30, _ => Math.Min(90, currentInterval * 2) },
            ReviewEase.Facil => currentInterval switch { <= 1 => 15, <= 7 => 30, _ => Math.Min(120, currentInterval * 2) },
            _ => 7
        };
        var nextDate = NextNonSunday(today.AddDays(nextInterval));

        using var upd = Command(c, "UPDATE spaced_reviews SET next_date=$nd,interval_days=$iv,repetitions=$rep,last_reviewed_date=$d WHERE id=$id",
            ("$nd", Day(nextDate)), ("$iv", nextInterval), ("$rep", reps + 1), ("$d", Day(today)), ("$id", reviewId));
        upd.Transaction = tx;
        upd.ExecuteNonQuery();
        tx.Commit();
    }
}
