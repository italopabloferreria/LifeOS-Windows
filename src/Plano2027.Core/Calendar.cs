using System.Globalization;

namespace Plano2027.Core;

public record CalendarMark(int Completed,bool Note,int Reviews);
public sealed partial class Journal
{
    // A conclusão pertence ao dia do evento. Não confundir com o dia do plano original.
    public Dictionary<DateOnly,CalendarMark> CalendarMarks(DateOnly from,DateOnly to)
    {
        using var c=Open();
        using var q=Command(c,"""
            SELECT d,sum(done),max(note),sum(reviews) FROM (
              SELECT event_date d,count(distinct task_id) done,0 note,0 reviews FROM events
                WHERE kind='Concluída' AND event_date BETWEEN $a AND $b GROUP BY event_date
              UNION ALL SELECT day,0,1,0 FROM notes WHERE day BETWEEN $a AND $b AND trim(body)<>''
              UNION ALL SELECT due,0,0,count(*) FROM (
                SELECT next_date AS due,pdf_id FROM spaced_reviews WHERE status='active' AND next_date BETWEEN $a AND $b
                UNION SELECT due,pdf_id FROM review_steps WHERE due BETWEEN $a AND $b
              ) GROUP BY due
            ) GROUP BY d
            """,("$a",Day(from)),("$b",Day(to)));
        using var r=q.ExecuteReader();
        var result=new Dictionary<DateOnly,CalendarMark>();
        while(r.Read())result.Add(DateOnly.ParseExact(r.GetString(0),"yyyy-MM-dd",CultureInfo.InvariantCulture),new(r.GetInt32(1),r.GetBoolean(2),r.GetInt32(3)));
        return result;
    }
}
