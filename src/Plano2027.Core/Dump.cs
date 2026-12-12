using System.Text;
using Microsoft.Data.Sqlite;

namespace Plano2027.Core;

public enum DumpKind { Livro, Filme, Serie }
public enum DumpState { Quero, EmAndamento, Concluido, Arquivado }

public sealed record DumpItem(string Id, string Title, DumpKind Kind, DumpState State, string Reference, int? Minutes)
{
    public string TypeLabel => Kind==DumpKind.Serie ? "Série" : Kind.ToString();
    public string StateLabel => State switch { DumpState.EmAndamento=>"Em andamento", DumpState.Concluido=>"Concluído", _=>State.ToString() };
    public string MinutesLabel => Minutes is int m ? $"{m} min" : "Sem duração informada";
}

public sealed partial class Journal
{
    private const string DumpSchema = """
        CREATE TABLE IF NOT EXISTS dump_items(
          id TEXT PRIMARY KEY NOT NULL, title TEXT NOT NULL, title_key TEXT NOT NULL, kind INTEGER NOT NULL CHECK(kind BETWEEN 0 AND 2),
          state INTEGER NOT NULL DEFAULT 0 CHECK(state BETWEEN 0 AND 3), reference TEXT NOT NULL DEFAULT '',
          minutes INTEGER CHECK(minutes IS NULL OR minutes BETWEEN 1 AND 1440),
          UNIQUE(title_key, kind)
        );
        """;

    public List<DumpItem> Dump()
    {
        using var c=Open();
        using var q=Command(c,"SELECT id,title,kind,state,reference,minutes FROM dump_items ORDER BY state,title_key");
        using var rows=q.ExecuteReader();
        var result=new List<DumpItem>();
        while(rows.Read()) result.Add(new(rows.GetString(0),rows.GetString(1),(DumpKind)rows.GetInt32(2),
            (DumpState)rows.GetInt32(3),rows.GetString(4),rows.IsDBNull(5)?null:rows.GetInt32(5)));
        return result;
    }

    public string SaveDump(string? id,string title,DumpKind kind,string reference,int? minutes)
    {
        title=title.Trim(); reference=reference.Trim();
        if(title.Length is <1 or >180) throw new ArgumentException("Informe um título (até 180 caracteres).");
        if(reference.Length>500) throw new ArgumentException("Use até 500 caracteres na referência ou link.");
        if(!Enum.IsDefined(kind)) throw new ArgumentException("Escolha livro, filme ou série.");
        if(minutes is <1 or >1440) throw new ArgumentException("Informe uma duração entre 1 e 1.440 minutos.");
        string key=title.Normalize(NormalizationForm.FormC).ToUpperInvariant();
        using var c=Open();
        string target=id ?? Guid.NewGuid().ToString("N");
        using var q=Command(c,id is null ?
            "INSERT INTO dump_items(id,title,title_key,kind,reference,minutes) VALUES($id,$t,$k,$type,$ref,$m)" :
            "UPDATE dump_items SET title=$t,title_key=$k,kind=$type,reference=$ref,minutes=$m WHERE id=$id",
            ("$id",target),("$t",title),("$k",key),("$type",(int)kind),("$ref",reference),("$m",minutes));
        try { if(q.ExecuteNonQuery()!=1) throw new InvalidOperationException("Item não encontrado."); }
        catch(SqliteException e) when(e.SqliteExtendedErrorCode==2067)
        { throw new InvalidOperationException("Esse título já está no Dump nessa categoria. Procure também nos arquivados.",e); }
        return target;
    }

    public void SetDumpState(string id,DumpState state)
    {
        if(!Enum.IsDefined(state)) throw new ArgumentException("Situação inválida.");
        using var c=Open(); using var q=Command(c,"UPDATE dump_items SET state=$state WHERE id=$id",("$id",id),("$state",(int)state));
        if(q.ExecuteNonQuery()!=1) throw new InvalidOperationException("Item não encontrado.");
    }
}
