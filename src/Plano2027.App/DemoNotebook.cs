#if LIFEOS_PREVIEW
using Plano2027.Core;

namespace Plano2027.App;

// Compilado somente na distribuição de demonstração, nunca no app normal.
internal static class DemoNotebook
{
    public static void Populate(Journal db, DateOnly day)
    {
        db.AddPlant("Estudos","Curso de escrita","Português",PlantSpecies.Lavanda,10);
        var plant=db.Garden().Single();
        db.SetPlantProgress(plant.Id,3);
        db.AddPlant("Pessoal","Leituras","Ler 12 livros",PlantSpecies.Girassol,12);
        db.AddPlant("Pessoal","Rotina","Passeios no parque",PlantSpecies.Camelia,8);
        db.SavePillarRatings(new Dictionary<string,int?> { ["Saúde"]=7,["Estudos"]=9,["Trabalho"]=8,["Finanças"]=6,
            ["Relações"]=8,["Casa"]=6,["Lazer"]=9,["Pessoal"]=7 });
        db.AddTask("Revisar proposta do projeto","Trabalho",day,"09:00",day);
        db.AddTask("Aula de Português","Estudos",day,"10:30",day,null,plant.Id);
        db.AddTask("Rever orçamento","Finanças",day,"14:30",day);
        db.AddTask("Caminhada no parque","Saúde",day,"17:45",day);
        db.AddTask("Separar documentos","Pessoal",day.AddDays(-1),null,day.AddDays(-1));
        db.Act(db.AddTask("Planejar a manhã","Pessoal",day,null,day),"concluir",day);
        db.SaveDump(null,"A ilha do tesouro",DumpKind.Livro,"",20);
        db.SaveDump(null,"A viagem",DumpKind.Filme,"",90);
        db.SaveNote(day,"Anotar as ideias da aula antes de sair para caminhar.");
    }
}
#endif
