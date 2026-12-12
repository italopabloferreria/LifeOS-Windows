using Microsoft.Data.Sqlite;
using System.Globalization;

namespace Plano2027.Core;

public sealed partial class Journal
{
    private const string CycleSchema="""
        CREATE TABLE IF NOT EXISTS cycle_queue(
          collection_id TEXT NOT NULL REFERENCES study_plans(collection_id), seq INTEGER NOT NULL,
          pdf_id TEXT REFERENCES study_pdfs(id), action TEXT NOT NULL, done_day TEXT, slot INTEGER,
          PRIMARY KEY(collection_id,seq), UNIQUE(collection_id,done_day,slot));
        CREATE TABLE IF NOT EXISTS study_energy(day TEXT PRIMARY KEY,low INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS active_notes(id INTEGER PRIMARY KEY,day TEXT NOT NULL,pdf_id TEXT REFERENCES study_pdfs(id),note TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS review_steps(pdf_id TEXT REFERENCES study_pdfs(id),due TEXT NOT NULL, PRIMARY KEY(pdf_id,due));
        INSERT OR IGNORE INTO meta VALUES('cycle','1');
        """;
    public bool LowEnergy(DateOnly day)
    {
        using var c=Open();using var q=Command(c,"SELECT low FROM study_energy WHERE day=$d",("$d",Day(day)));
        return Convert.ToInt32(q.ExecuteScalar())==1;
    }
    public void Energy(DateOnly day,bool low)
    {
        using var c=Open();using var q=Command(c,"INSERT OR REPLACE INTO study_energy VALUES($d,$l)",("$d",Day(day)),("$l",low));
        q.ExecuteNonQuery();
    }

    // Somente o dia efetivo materializa a fila. Prévia nunca consome nem cria uma aula.
    public List<StudyBlock> Cycle(StudyPlan plan,List<Reading> library,DateOnly day,DateOnly today)
    {
        if(day<plan.Start || day.DayOfWeek==DayOfWeek.Sunday)return [];
        var done=CheckedBlocks(plan.CollectionId,day);
        var map=library.ToDictionary(x=>x.Pdf.Id);
        var pending=new List<StudyBlock>();
        using var c=Open(); using var tx=c.BeginTransaction();
        SqliteCommand Query(string sql,params (string,object?)[] values)
        { var q=Command(c,sql,values);q.Transaction=tx;return q; }
        if(day==today){
            using var init=Query("INSERT OR IGNORE INTO study_energy VALUES($d,0)",("$d",Day(day)));
            init.ExecuteNonQuery();
        }
        using(var q=Query("SELECT pdf_id,action FROM cycle_queue WHERE collection_id=$c AND done_day IS NULL ORDER BY seq",("$c",plan.CollectionId)))
        using(var r=q.ExecuteReader())
            while(r.Read())
            {
                var item=r.IsDBNull(0)?null:map.GetValueOrDefault(r.GetString(0));
                string action=r.GetString(1);
                // Se a leitura terminou pela Biblioteca, a posição fica disponível para prática.
                if(item?.Pdf.Completed==true && action is "Estudar" or "Retomar") action="Praticar questões";
                pending.Add(new(default,action,item));
            }
        using var size=Query("SELECT coalesce(max(seq)+1,0) FROM cycle_queue WHERE collection_id=$c",("$c",plan.CollectionId));
        int next=Convert.ToInt32(size.ExecuteScalar());
        int offset=0;
        if(day>today)
        {
            var anchor=today>plan.Start?today:plan.Start;
            int distance=day.DayNumber-anchor.DayNumber;
            offset=3*(distance-(distance+6-(7-(int)anchor.DayOfWeek)%7)/7);
            if(offset>0)offset-=CheckedBlocks(plan.CollectionId,anchor).Count;
        }
        var result=new List<StudyBlock>();
        for(int i=0;i<3;i++)
        {
            if(done.TryGetValue(i,out var old))
            {
                result.Add(new(default,old.Action,old.PdfId==null?null:map.GetValueOrDefault(old.PdfId)));continue;
            }
            if(day<today){result.Add(new(default,"Sem registro",null));continue;}
            if(offset<pending.Count)result.Add(pending[offset]);
            else
            {
                int seq=next+offset-pending.Count;
                var block=AtStep(plan,library,day,seq/3)[seq%3] with {Time=default};
                result.Add(block);
                if(day==today)
                {
                    using var insert=Query("INSERT INTO cycle_queue(collection_id,seq,pdf_id,action) VALUES($c,$n,$p,$a)",
                        ("$c",plan.CollectionId),("$n",seq),("$p",block.Material?.Pdf.Id),("$a",block.Action));
                    insert.ExecuteNonQuery();
                }
            }
            offset++;
        }
        tx.Commit();return result;
    }

    private static void ScheduleActive(SqliteConnection c,SqliteTransaction tx,string pdf,DateOnly date)
    {
        EnsureSpacedReview(c,tx,pdf,date);
        foreach(int offset in new[]{1,7,30})
        {
            using var step=Command(c,"INSERT OR IGNORE INTO review_steps VALUES($p,$d)",("$p",pdf),("$d",Day(NextNonSunday(date.AddDays(offset)))));
            step.Transaction=tx;step.ExecuteNonQuery();
        }
        using var update=Command(c,"""
            UPDATE spaced_reviews SET next_date=CASE WHEN status='active' AND next_date<$d THEN next_date ELSE $d END,
                interval_days=1,status='active' WHERE pdf_id=$p
            """,("$p",pdf),("$d",Day(NextNonSunday(date.AddDays(1)))));
        update.Transaction=tx;update.ExecuteNonQuery();
    }

    public List<(DateOnly Date,string Id)> UpcomingSteps()
    {
        using var c=Open();using var q=Command(c,"SELECT due,pdf_id FROM review_steps ORDER BY due");
        using var r=q.ExecuteReader();var rows=new List<(DateOnly,string)>();
        while(r.Read())rows.Add((DateOnly.ParseExact(r.GetString(0),"yyyy-MM-dd",CultureInfo.InvariantCulture),r.GetString(1)));
        return rows;
    }
    public Dictionary<string,string> ActiveNotes()
    {
        using var c=Open();using var q=Command(c,"SELECT pdf_id,note FROM active_notes WHERE pdf_id IS NOT NULL ORDER BY id");
        using var r=q.ExecuteReader();var notes=new Dictionary<string,string>();
        while(r.Read())notes[r.GetString(0)]=r.GetString(1);
        return notes;
    }

    public void ActiveSession(StudyPdf? pdf,DateOnly day,int minutes,int pages,int hits,int attempts,string note)
    {
        if(minutes is <0 or >1440 || pages is <0 or >50000 || attempts is <0 or >1000 || hits<0 || hits>attempts || note.Length>300)
            throw new ArgumentException("Confira páginas, duração e acertos / feitas.");
        if(pdf==null && (pages>0 || attempts>0 || note.Length>0))
            throw new ArgumentException("Selecione um material na biblioteca para vincular páginas, questões ou erro.");
        using var c=Open();using var tx=c.BeginTransaction();
        void Exec(string sql,params (string,object?)[] args)
        {using var q=Command(c,sql,args);q.Transaction=tx;q.ExecuteNonQuery();}
        if(minutes>0 || pages>0)
            Exec("INSERT INTO study_sessions(pdf_id,subject_id,session_date,minutes,pages_delta) VALUES($p,$s,$d,$m,$a)",
                ("$p",pdf?.Id),("$s",pdf?.SubjectId),("$d",Day(day)),("$m",minutes),("$a",pages));
        if(pdf!=null)
        {
            if(pages>0)
            {
                using var q=Command(c,"UPDATE study_pdfs SET pages_read=pages_read+$a WHERE id=$p AND pages_read+$a<=coalesce(total_pages,50000)",
                    ("$p",pdf.Id),("$a",pages)); q.Transaction=tx;
                if(q.ExecuteNonQuery()!=1) throw new ArgumentException("O acréscimo ultrapassa o total do PDF. Informe só as páginas desta sessão.");
            }
            if(attempts>0)
                Exec("INSERT INTO study_practice(pdf_id,day,attempts,hits,mistake) VALUES($p,$d,$a,$h,$n)",
                    ("$p",pdf.Id),("$d",Day(day)),("$a",attempts),("$h",hits),("$n",note));
            if(note.Length>0)Exec("INSERT INTO active_notes(day,pdf_id,note) VALUES($d,$p,$n)",("$d",Day(day)),("$p",pdf.Id),("$n",note));
            if(attempts>0 || note.Length>0)ScheduleActive(c,tx,pdf.Id,day);
            else if(minutes>0 || pages>0) EnsureSpacedReview(c,tx,pdf.Id,day);
        }
        tx.Commit();
    }
}
