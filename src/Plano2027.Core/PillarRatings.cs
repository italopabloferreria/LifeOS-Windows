namespace Plano2027.Core;

public sealed partial class Journal
{
    private const string RatingSchema = """
        CREATE TABLE IF NOT EXISTS pillar_ratings(
          pillar TEXT PRIMARY KEY NOT NULL COLLATE NOCASE,
          rating INTEGER NOT NULL CHECK(rating BETWEEN 1 AND 10)
        );
        """;

    public Dictionary<string,int> PillarRatings()
    {
        using var c=Open();
        using var q=Command(c,"SELECT pillar,rating FROM pillar_ratings");
        using var rows=q.ExecuteReader();
        var map=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        while(rows.Read()) map.Add(rows.GetString(0),rows.GetInt32(1));
        return map;
    }

    public void SavePillarRatings(IEnumerable<KeyValuePair<string,int?>> ratings)
    {
        var entries=ratings.Select(e=>new KeyValuePair<string,int?>(GardenName(e.Key,"um pilar"),e.Value)).ToArray();
        if(entries.Any(e=>e.Value is <1 or >10)) throw new ArgumentException("Cada nota deve ficar entre 1 e 10.");
        using var c=Open(); using var tx=c.BeginTransaction();
        foreach(var (key,value) in entries)
        {
            using var q=Command(c,value is null ? "DELETE FROM pillar_ratings WHERE pillar=$p" :
                "INSERT INTO pillar_ratings(pillar,rating) VALUES($p,$r) ON CONFLICT(pillar) DO UPDATE SET rating=excluded.rating",
                ("$p",key),("$r",value));
            q.Transaction=tx; q.ExecuteNonQuery();
        }
        tx.Commit();
    }
}
