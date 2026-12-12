using System.Globalization;
using System.Text;

namespace Plano2027.Core;

public sealed record PersonalProject(long Id,string Name,DateOnly? Deadline,string Next,bool Done);
public sealed record Emotion(string Name,string Color,int Level);
public sealed record ContextSelection(bool Projects,bool Agenda,bool Studies,bool Mood,bool Diary);

public sealed partial class Journal
{
    private const string SupportSchema="""
        CREATE TABLE IF NOT EXISTS mood_details(
            day TEXT PRIMARY KEY REFERENCES daily_mood(day) ON DELETE CASCADE,
            code INTEGER NOT NULL CHECK(code BETWEEN 1 AND 8));
        CREATE TABLE IF NOT EXISTS personal_projects(
            id INTEGER PRIMARY KEY,name TEXT NOT NULL,deadline TEXT,next_action TEXT NOT NULL,
            done INTEGER NOT NULL DEFAULT 0 CHECK(done IN (0,1)));
        INSERT OR IGNORE INTO meta VALUES('support','1');
        """;

    public static readonly Emotion[] Emotions=[
        new("Normal","#DEDCD1",3), new("Feliz","#F5CD49",5),new("Triste","#5888C9",2),
        new("Com energia","#DE799B",5),new("Cansaço","#AF9AD9",2),new("Motivação","#34AFA0",4),
        new("Raiva","#D45357",1),new("Ansiedade","#E68B50",2)];
    public static readonly string[] Levels=["Sem registro","Péssimo","Ruim","Regular","Bem","Ótimo"];
    public static int DaysInYear(int year)=>DateTime.IsLeapYear(year)?366:365;
    public void SetEmotion(DateOnly day,int code,DateOnly today)
    {
        if(code<1 || code>Emotions.Length)throw new ArgumentOutOfRangeException(nameof(code));
        WriteMood(day,Emotions[code-1].Level,today,code);
    }

    public List<PersonalProject> Projects()
    {
        using var c=Open();using var q=Command(c,"SELECT id,name,deadline,next_action,done FROM personal_projects ORDER BY done,deadline IS NULL,deadline,id");
        using var r=q.ExecuteReader();var projects=new List<PersonalProject>();
        while(r.Read())projects.Add(new(r.GetInt64(0),r.GetString(1),r.IsDBNull(2)?null:DateOnly.ParseExact(r.GetString(2),"yyyy-MM-dd",CultureInfo.InvariantCulture),r.GetString(3),r.GetBoolean(4)));
        return projects;
    }

    public void SaveProject(PersonalProject project)
    {
        if(string.IsNullOrWhiteSpace(project.Name)||project.Name.Length>120||project.Next.Length>250)
            throw new ArgumentException("Informe o nome e uma próxima ação de até 250 caracteres.");
        using var c=Open();
        using var q=Command(c,project.Id==0?
            "INSERT INTO personal_projects(name,deadline,next_action,done) VALUES($n,$d,$a,$s)":
            "UPDATE personal_projects SET name=$n,deadline=$d,next_action=$a,done=$s WHERE id=$id",
            ("$id",project.Id),("$n",project.Name.Trim()),("$d",project.Deadline.HasValue?Day(project.Deadline.Value):null),
            ("$a",project.Next.Trim()),("$s",project.Done));
        if(q.ExecuteNonQuery()!=1)throw new InvalidOperationException("Projeto não encontrado.");
    }

    // Texto limitado e visível. Não incluir arquivos, caminhos, credenciais ou anexos.
    public string PrepareQuestion(DateOnly today,string question,ContextSelection include)
    {
        var start=today.AddDays(-6);
        var text=new StringBuilder();
        text.AppendLine($"Hoje é {today:dd/MM/yyyy}. Pergunta: {question.Trim()}");
        if(include.Projects)
        {
            text.AppendLine("Projetos abertos (até 20, por prazo):");
            foreach(var p in Projects().Where(p=>!p.Done).Take(20))
                text.AppendLine($"- {p.Name} | prazo: {p.Deadline?.ToString("dd/MM/yyyy")??"sem prazo"} | ação: {p.Next}");
            foreach(var p in Garden().Where(p=>p.Completed<p.Goal).Take(10))
                text.AppendLine($"- Meta do jardim: {p.Bed} / {p.Subject} ({p.Completed}/{p.Goal})");
        }
        if(include.Agenda)
        {
            text.AppendLine("Tarefas abertas: até 10 pendências e 25 datas planejadas nos próximos 14 dias (não são prazos finais):");
            foreach(var t in Tasks(today,"pending").TakeLast(10).Concat(TasksInRange(today,today.AddDays(13)).Take(25)))
                text.AppendLine($"- {t.PlannedDate:dd/MM/yyyy} {t.Time} | {t.Area}: {t.Title[..Math.Min(120,t.Title.Length)]}");
        }
        if(include.Studies||include.Mood)
        {
            var history=ReadRhythm();
            if(include.Studies)
            {
                var week=history.Activity.Where(a=>a.Day>=start&&a.Day<=today).ToList();
                text.AppendLine($"Estudo em 7 dias: {week.Sum(a=>a.Minutes)} min; {week.Sum(a=>a.Hits)} acertos em {week.Sum(a=>a.Attempts)} questões.");
            }
            if(include.Mood)
            {
                text.AppendLine("Humor autorrelatado (últimos 7 dias):");
                foreach(var day in history.Moods.Keys.Where(d=>d>=start&&d<=today).Order())
                    text.AppendLine($"{day:dd/MM}: {history.MoodText(day)}");
            }
        }
        if(include.Diary)
        {
            text.AppendLine("Diário (até 600 caracteres por dia, 7 dias):");
            for(int n=0;n<7;n++){
                var day=start.AddDays(n);var note=Note(day).Trim();
                if(note.Length>0)text.AppendLine($"{day:dd/MM}: "+(note.Length>600?note[..600]+"…":note));
            }
        }
        return text.ToString().Trim();
    }
}
