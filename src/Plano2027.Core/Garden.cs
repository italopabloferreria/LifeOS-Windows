using Microsoft.Data.Sqlite;

namespace Plano2027.Core;

public enum PlantSpecies { Lavanda, Girassol, Camelia, Ipe, Samambaia, Cacto, Jasmim }

public sealed record GardenPlant(string Id, string Pillar, string Bed, string Subject, PlantSpecies Species, int Completed, int Goal)
{
    public int Percent => (int)((long)Completed * 100 / Goal);
    public int Stage => Completed == Goal ? 4 : Completed == 0 ? 0 : Percent >= 67 ? 3 : Percent >= 34 ? 2 : 1;
}

public sealed partial class Journal
{
    private const string GardenSchema = """
        CREATE TABLE IF NOT EXISTS garden_plants(
          id TEXT PRIMARY KEY NOT NULL, pillar TEXT NOT NULL COLLATE NOCASE, bed TEXT NOT NULL COLLATE NOCASE,
          subject TEXT NOT NULL COLLATE NOCASE, species INTEGER NOT NULL CHECK(species BETWEEN 0 AND 6),
          goal INTEGER NOT NULL CHECK(goal BETWEEN 1 AND 100000), completed INTEGER NOT NULL DEFAULT 0 CHECK(completed BETWEEN 0 AND goal),
          UNIQUE(pillar, bed, subject)
        );
        """;

    private const string CareSchema="""
        CREATE TABLE IF NOT EXISTS garden_care(
          plant_id TEXT NOT NULL REFERENCES garden_plants(id) ON DELETE CASCADE,
          day TEXT NOT NULL,
          PRIMARY KEY(plant_id,day));
        INSERT OR IGNORE INTO meta VALUES('garden_care','1');
        """;

    public bool Water(string id,DateOnly day)
    {
        using var c=Open();
        using var q=Command(c,"INSERT OR IGNORE INTO garden_care VALUES($id,$day)",("$id",id),("$day",Day(day)));
        return q.ExecuteNonQuery()==1;
    }

    public Dictionary<string,(int Count,bool Today,string? Collection,string? Subject)> PlantCare(DateOnly today)
    {
        using var c=Open();
        using var q=Command(c,"""
            SELECT p.id,count(distinct w.day),coalesce(max(w.day=$day),0),s.collection_id,s.name
            FROM garden_plants p LEFT JOIN garden_care w ON p.id=w.plant_id
            LEFT JOIN study_subjects s ON p.id=s.plant_id GROUP BY p.id
            """,("$day",Day(today)));
        using var r=q.ExecuteReader();
        var result=new Dictionary<string,(int,bool,string?,string?)>();
        while(r.Read())result[r.GetString(0)]=(r.GetInt32(1),r.GetBoolean(2),r.IsDBNull(3)?null:r.GetString(3),r.IsDBNull(4)?null:r.GetString(4));
        return result;
    }

    public void UpdatePlant(string id,PlantSpecies species,int? completed)
    {
        if(!Enum.IsDefined(species))throw new ArgumentException("Escolha uma espécie.");
        using var c=Open();
        using var q=Command(c,"""
            UPDATE garden_plants SET species=$s,completed=coalesce($n,completed)
            WHERE id=$id AND ($n IS NULL OR ($n BETWEEN 0 AND goal AND NOT EXISTS(SELECT 1 FROM study_subjects WHERE plant_id=$id)))
            """,("$s",(int)species),("$n",completed),("$id",id));
        if(q.ExecuteNonQuery()!=1) throw new ArgumentException("Verifique a meta. Plantas de estudos acompanham os PDFs.");
    }

    private static string GardenName(string value, string label)
    {
        value = value.Trim();
        if (value.Length is < 1 or > 90) throw new ArgumentException($"Informe {label} (até 90 caracteres).");
        return value;
    }

    public List<GardenPlant> Garden()
    {
        using var c = Open();
        using var q = Command(c, "SELECT id,pillar,bed,subject,species,completed,goal FROM garden_plants ORDER BY pillar,bed,subject");
        using var rows = q.ExecuteReader();
        var result = new List<GardenPlant>();
        while (rows.Read()) result.Add(new(rows.GetString(0),rows.GetString(1),rows.GetString(2),rows.GetString(3),
            (PlantSpecies)rows.GetInt32(4),rows.GetInt32(5),rows.GetInt32(6)));
        return result;
    }

    public void AddPlant(string pillar, string bed, string subject, PlantSpecies species, int goal)
    {
        pillar = GardenName(pillar,"um pilar"); bed = GardenName(bed,"um canteiro"); subject = GardenName(subject,"um nome");
        if (!Enum.IsDefined(species)) throw new ArgumentException("Escolha uma espécie.");
        if (goal is < 1 or > 100000) throw new ArgumentException("A meta deve estar entre 1 e 100.000.");
        using var c = Open();
        using var q = Command(c,"""
            INSERT INTO garden_plants(id,pillar,bed,subject,species,goal)
            VALUES($id,$p,$b,$s,$sp,$g) ON CONFLICT(pillar,bed,subject) DO NOTHING
            """,("$id",Guid.NewGuid().ToString("N")),("$p",pillar),("$b",bed),("$s",subject),("$sp",(int)species),("$g",goal));
        if (q.ExecuteNonQuery() == 0) throw new InvalidOperationException("Já existe uma planta com esse nome neste canteiro.");
    }

    public void SetPlantProgress(string id, int total)
    {
        using var c = Open();
        using var q = Command(c,"UPDATE garden_plants SET completed=$v WHERE id=$id AND $v BETWEEN 0 AND goal",("$id",id),("$v",total));
        if (q.ExecuteNonQuery() != 1) throw new ArgumentException("Informe um total entre zero e a meta da planta.");
    }
}
