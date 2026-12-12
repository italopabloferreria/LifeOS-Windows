using Microsoft.Data.Sqlite;
using Plano2027.Core;

// Uso local deliberado. Não inferir perfil nem instalar algo.
if(args.Length!=4 || args[0]!="--apply")
{
    Console.Error.WriteLine("ImportTrack --apply <pasta-com-manifesto> <banco-existente> <novo-backup>");
    return 2;
}
var db=Path.GetFullPath(args[2]);
var backup=Path.GetFullPath(args[3]);
if(!File.Exists(db)||File.Exists(backup)||!Directory.Exists(Path.GetDirectoryName(backup)))
    throw new IOException("Escolha uma base existente e um backup novo em uma pasta existente.");
Journal.Validate(db);
var scan=Journal.ScanStudyFolder(args[1]);
if(scan.Manifest==null) throw new InvalidDataException("Use uma pasta com LifeOS.trilha.json.");
Console.WriteLine($"Conferidos {scan.TotalPdfs} materiais, {scan.Subjects.Count} matérias.");
using(var src=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=db,Mode=SqliteOpenMode.ReadOnly,Pooling=false}.ToString()))
{
    using(new FileStream(backup,FileMode.CreateNew,FileAccess.Write,FileShare.None)){}
    using var dst=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=backup,Mode=SqliteOpenMode.ReadWrite,Pooling=false}.ToString());
    src.Open();dst.Open();src.BackupDatabase(dst);
}
Journal.Validate(backup);
Console.WriteLine("Backup SQLite íntegro, anterior à migração.");
var journal=new Journal(db);
var result=journal.ImportScan(scan,null,"Estudos",true,DateOnly.FromDateTime(DateTime.Today));
Journal.Validate(db);
var check=new Journal(db);
var p=check.Plan(result.CollectionId)??throw new InvalidDataException("Sem plano.");
var library=check.Readings(result.CollectionId);
Console.WriteLine($"Adicionados {result.PdfsAdded} PDFs, {result.SubjectsAdded} matérias, {result.PlantsCreated} plantas.");
Console.WriteLine($"{library.Count} PDFs, {library.Sum(x=>x.Pdf.TotalPages)} páginas, {library.SelectMany(x=>x.Courses).Distinct().Count()} cursos. Início {p.Start:dd/MM/yyyy}, {p.Hour:HH:mm}.");
foreach(var block in Journal.Blocks(p,library,p.Start))
    Console.WriteLine($"{block.Time:HH:mm} {block.Action}: {block.Material?.Subject}");
return 0;
