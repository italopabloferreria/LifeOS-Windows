using Microsoft.Data.Sqlite;
using System.Globalization;

namespace Plano2027.Core;

public record StudyMoment(DateOnly Day,string? SubjectId,string? PdfId,int Minutes,int Pages,int Attempts,int Hits,int Reviews,bool Finished);
public record FocusOption(string? Id,string Name);
public record Chain(int Current,int Best);
public record SubjectBar(string Id,string Name,int Pages,int Total,int Minutes,int Hits,int Attempts,int Reviews,int Pending)
{
    public int ReadPercent => Total==0 ? 0 : Math.Min(100,(int)(Pages*100L/Total));
    public int Accuracy => Attempts==0 ? 0 : (int)Math.Round(Hits*100.0/Attempts);
}

public sealed record Rhythm(List<StudyMoment> Activity,Dictionary<DateOnly,int> Moods)
{
    public Dictionary<DateOnly,int> Details {get;}=new();
    public string MoodText(DateOnly day)=>Details.TryGetValue(day,out var code)?Journal.Emotions[code-1].Name:Journal.Levels[Moods.GetValueOrDefault(day)];
    public Dictionary<DateOnly,bool> EnergyDays {get;init;}=new();
    public HashSet<DateOnly> CompletedDays {get;init;}=new();
    public bool Qualifies(DateOnly day)
    {
        var entries=Activity.Where(x=>x.Day==day).ToArray();
        if(!EnergyDays.TryGetValue(day,out var low)) return entries.Length>0;
        return (!low && CompletedDays.Contains(day)) || entries.Sum(x=>x.Minutes)>=(low?25:50) || entries.Sum(x=>x.Attempts)>=(low?10:20);
    }
    public Chain Streak(DateOnly today)
    {
        // Uma sessão, leitura, questão, conclusão ou revisão basta. Hoje fica em aberto até a virada.
        var days=Activity.Select(x=>x.Day).Where(d=>d<=today && d.DayOfWeek!=DayOfWeek.Sunday).Distinct().Where(Qualifies).Order().ToList();
        int current=0,best=0;
        DateOnly? last=null;
        foreach(var day in days)
        {
            current=last.HasValue && Journal.NextNonSunday(last.Value.AddDays(1))==day ? current+1 : 1;
            best=Math.Max(best,current);
            last=day;
        }
        if(last!=null && last<today && Journal.NextNonSunday(last.Value.AddDays(1))<today) current=0;
        return new(current,best);
    }

    public List<SubjectBar> BySubject(IEnumerable<Reading> library, DateOnly from,DateOnly to,string? course=null)
    {
        var sessions=Activity.Where(a=>a.Day>=from && a.Day<=to && a.SubjectId!=null).ToLookup(a=>a.SubjectId);
        return library.Where(x=>course==null || x.Courses.Contains(course)).GroupBy(x=>x.Pdf.SubjectId).Select(group=>{
            var keys=group.Select(x=>x.Pdf.Id).ToHashSet();
            var data=sessions[group.Key].Where(a=>a.PdfId==null ? course==null : keys.Contains(a.PdfId)).ToList();
            return new SubjectBar(group.Key,group.First().Subject,
                group.Where(x=>x.Pdf.TotalPages.HasValue).Sum(x=>x.Pdf.PagesRead),group.Sum(x=>x.Pdf.TotalPages??0),
                data.Sum(a=>a.Minutes),data.Sum(a=>a.Hits),data.Sum(a=>a.Attempts),data.Sum(a=>a.Reviews),
                group.Count(x=>x.Next<=to));
        }).ToList();
    }
}

public sealed partial class Journal
{
    private const string RhythmSchema="""
        CREATE TABLE IF NOT EXISTS daily_mood(
            day TEXT PRIMARY KEY NOT NULL, value INTEGER NOT NULL CHECK(value BETWEEN 1 AND 5));
        CREATE TABLE IF NOT EXISTS manual_focus(
            day TEXT NOT NULL, subject_key TEXT NOT NULL, session_id INTEGER UNIQUE NOT NULL REFERENCES study_sessions(id) ON DELETE CASCADE,
            PRIMARY KEY(day,subject_key));
        CREATE TABLE IF NOT EXISTS study_block_checks(
            collection_id TEXT NOT NULL REFERENCES study_plans(collection_id) ON DELETE CASCADE,
            day TEXT NOT NULL, slot INTEGER NOT NULL CHECK(slot BETWEEN 0 AND 2),
            pdf_id TEXT REFERENCES study_pdfs(id) ON DELETE SET NULL, action TEXT NOT NULL,
            PRIMARY KEY(collection_id,day,slot));
        CREATE TABLE IF NOT EXISTS review_history(
            pdf_id TEXT NOT NULL REFERENCES study_pdfs(id) ON DELETE CASCADE, day TEXT NOT NULL,
            PRIMARY KEY(pdf_id,day));
        INSERT OR IGNORE INTO review_history(pdf_id,day)
            SELECT pdf_id,last_reviewed_date FROM spaced_reviews WHERE last_reviewed_date IS NOT NULL
            AND NOT EXISTS(SELECT 1 FROM meta WHERE key='rhythm');
        INSERT OR IGNORE INTO meta VALUES('rhythm','1');
        """;

    public Dictionary<int,(string? PdfId,string Action)> CheckedBlocks(string collection,DateOnly day)
    {
        using var c=Open();
        using var q=Command(c,"SELECT slot,pdf_id,action FROM study_block_checks WHERE collection_id=$c AND day=$d",("$c",collection),("$d",Day(day)));
        using var r=q.ExecuteReader();
        Dictionary<int,(string?,string)> rows=[];
        while(r.Read()) rows.Add(r.GetInt32(0),(r.IsDBNull(1)?null:r.GetString(1),r.GetString(2)));
        return rows;
    }

    public void MarkBlock(string collection,DateOnly today,int slot,StudyBlock? completed)
    {
        var plan=Plan(collection);
        if(plan==null || today<plan.Start || today.DayOfWeek==DayOfWeek.Sunday || slot is <0 or >2)
            throw new ArgumentException("Escolha um bloco válido de um dia de estudo.");
        using var c=Open();
        using var tx=c.BeginTransaction();
        using var link=Command(c,completed==null?
            "UPDATE cycle_queue SET slot=NULL,done_day=NULL WHERE collection_id=$c AND done_day=$d AND slot=$s":
            """
            UPDATE cycle_queue SET done_day=$d,slot=$s WHERE collection_id=$c AND seq=(
              SELECT seq FROM cycle_queue WHERE collection_id=$c AND done_day IS NULL ORDER BY seq LIMIT 1
              OFFSET ($s-(SELECT count(*) FROM study_block_checks WHERE collection_id=$c AND day=$d AND slot<$s)))
              AND NOT EXISTS(SELECT 1 FROM study_block_checks WHERE collection_id=$c AND day=$d AND slot=$s)
            """,("$c",collection),("$d",Day(today)),("$s",slot));
        link.Transaction=tx;link.ExecuteNonQuery();
        using var q=Command(c,completed==null?"DELETE FROM study_block_checks WHERE collection_id=$c AND day=$d AND slot=$s":
            "INSERT OR IGNORE INTO study_block_checks VALUES($c,$d,$s,$p,$a)",
            ("$c",collection),("$d",Day(today)),("$s",slot),("$p",completed?.Material?.Pdf.Id),("$a",completed?.Action));
        q.Transaction=tx;q.ExecuteNonQuery();tx.Commit();
    }

    public void SetMood(DateOnly date,int? value,DateOnly today)=>WriteMood(date,value,today,null);
    private void WriteMood(DateOnly date,int? value,DateOnly today,int? detail)
    {
        if(date>today || value is <1 or >5) throw new ArgumentException("Escolha um dia até hoje e uma das cinco opções.");
        using var c=Open();
        using var tx=c.BeginTransaction();
        using var q=Command(c,value==null?"DELETE FROM daily_mood WHERE day=$d":
            "INSERT INTO daily_mood VALUES($d,$v) ON CONFLICT(day) DO UPDATE SET value=excluded.value",
            ("$d",Day(date)),("$v",value));
        q.Transaction=tx;q.ExecuteNonQuery();
        using var edit=Command(c,detail==null?"DELETE FROM mood_details WHERE day=$d":"INSERT OR REPLACE INTO mood_details VALUES($d,$v)",("$d",Day(date)),("$v",detail));
        edit.Transaction=tx;edit.ExecuteNonQuery();tx.Commit();
    }

    public List<FocusOption> FocusOptions()
    {
        using var c=Open();
        using var q=Command(c,"SELECT s.id,s.name,col.name FROM study_subjects s JOIN study_collections col ON col.id=s.collection_id ORDER BY s.name,col.name");
        using var r=q.ExecuteReader();
        List<FocusOption> result=[new(null,"Estudo livre")];
        while(r.Read()) result.Add(new(r.GetString(0),$"{r.GetString(1)}  ·  {r.GetString(2)}"));
        return result;
    }

    public int ManualFocus(DateOnly date,string? subject)
    {
        using var c=Open();
        using var q=Command(c,"SELECT s.minutes FROM manual_focus m JOIN study_sessions s ON m.session_id=s.id WHERE m.day=$d AND m.subject_key=$k",
            ("$d",Day(date)),("$k",subject??""));
        return Convert.ToInt32(q.ExecuteScalar());
    }

    // Substitui apenas o tempo fora do timer desta matéria, sem tocar nas sessões automáticas.
    public void SetManualFocus(DateOnly date,string? subject,int minutes,DateOnly today)
    {
        if(date>today || minutes is <0 or >1440) throw new ArgumentException("Use um dia até hoje e minutos entre 0 e 1.440.");
        using var c=Open(); using var tx=c.BeginTransaction();
        void Execute(string sql,params (string,object?)[] values)
        {
            using var q=Command(c,sql,values); q.Transaction=tx; q.ExecuteNonQuery();
        }
        Execute("DELETE FROM study_sessions WHERE id=(SELECT session_id FROM manual_focus WHERE day=$d AND subject_key=$k)",
            ("$d",Day(date)),("$k",subject??""));
        if(minutes>0)
        {
            using var sum=Command(c,"SELECT COALESCE(SUM(minutes),0) FROM study_sessions WHERE session_date=$d",("$d",Day(date)));
            sum.Transaction=tx;
            if(Convert.ToInt32(sum.ExecuteScalar())+minutes>1440) throw new ArgumentException("O total do dia ultrapassaria 24 horas.");
            Execute("INSERT INTO study_sessions(subject_id,session_date,minutes) VALUES($s,$d,$m)",("$s",subject),("$d",Day(date)),("$m",minutes));
            Execute("INSERT INTO manual_focus(day,subject_key,session_id) VALUES($d,$k,last_insert_rowid())",("$d",Day(date)),("$k",subject??""));
        }
        tx.Commit();
    }

    public Rhythm ReadRhythm()
    {
        using var c=Open();
        using var q=Command(c,"""
            SELECT session_date, subject_id,pdf_id,minutes,pages_delta,0,0,0,0
                FROM study_sessions WHERE minutes>0 OR pages_delta>0
            UNION ALL SELECT a.day,p.subject_id,p.id,0,0,a.attempts,a.hits,0,0
                FROM study_practice a JOIN study_pdfs p ON a.pdf_id=p.id
            UNION ALL SELECT h.day,p.subject_id,p.id,0,0,0,0,1,0
                FROM review_history h JOIN study_pdfs p ON h.pdf_id=p.id
            UNION ALL SELECT b.day,p.subject_id,b.pdf_id,0,0,0,0,0,0 FROM study_block_checks b LEFT JOIN study_pdfs p ON b.pdf_id=p.id
            UNION ALL SELECT completed_date,subject_id,id,0,0,0,0,0,1
                FROM study_pdfs WHERE completed=1 AND completed_date IS NOT NULL;
            SELECT day,value FROM daily_mood;
            SELECT day,low FROM study_energy;
            SELECT distinct day FROM study_block_checks;
            SELECT day,code FROM mood_details;
            """);
        using var r=q.ExecuteReader();
        DateOnly Date()=>DateOnly.ParseExact(r.GetString(0),"yyyy-MM-dd",CultureInfo.InvariantCulture);
        List<StudyMoment> activity=[];
        while(r.Read()) activity.Add(new(Date(),r.IsDBNull(1)?null:r.GetString(1),r.IsDBNull(2)?null:r.GetString(2),r.GetInt32(3),
            r.GetInt32(4),r.GetInt32(5),r.GetInt32(6),r.GetInt32(7),r.GetBoolean(8)));
        r.NextResult();
        var moods=new Dictionary<DateOnly,int>();
        while(r.Read()) moods[Date()]=r.GetInt32(1);
        var result=new Rhythm(activity,moods);
        r.NextResult();while(r.Read())result.EnergyDays[Date()]=r.GetBoolean(1);
        r.NextResult();while(r.Read())result.CompletedDays.Add(Date());
        r.NextResult();while(r.Read())result.Details[Date()]=r.GetInt32(1);
        return result;
    }
}
