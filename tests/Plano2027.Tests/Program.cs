using Plano2027.Core;
using System.Text;

var root=Path.Combine(Path.GetTempPath(),"plano2027-tests-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
try
{
    int assertions=0;
    void Check(bool ok,string message) { assertions++; if(!ok) throw new Exception("FALHOU: "+message); Console.WriteLine("OK: "+message); }
    var sat=new DateOnly(2027,1,2); var sun=sat.AddDays(1); var mon=sun.AddDays(1);
    string db=Path.Combine(root,"a","j.sqlite"); var j=new Journal(db); var id=j.AddTask("Tarefa fictícia","Estudo",sat,"09:00",sat);
    using(var con=new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={db};Pooling=False")) { con.Open(); using var cmd=con.CreateCommand(); cmd.CommandText="select sqlite_version()"; var version=Version.Parse((string)cmd.ExecuteScalar()!); Console.WriteLine("SQLite: "+version); Check(version >= new Version(3,50,2),"SQLite fora da faixa afetada por CVE-2025-6965"); }
    Check(j.Tasks(sat,"agenda").Count==1,"agenda inicial");
    Check(j.Tasks(sun,"pending").Single().Id==id,"virada de sábado para domingo sem mover ou copiar");
    Check(j.Tasks(mon,"pending").Single().OriginalDate==sat,"outra virada preserva origem");
    Check(new Journal(db).Tasks(mon,"pending").Count==1,"persistência e mesma instância lógica");
    j.Act(id,"hoje",mon); Check(j.Tasks(mon,"agenda").Single().OriginalDate==sat,"fazer hoje preserva origem");
    j.Act(id,"reagendar",mon,mon.AddDays(3)); Check(j.Tasks(mon.AddDays(3),"agenda").Count==1,"reagendamento");
    j.Act(id,"concluir",mon); Check(j.Tasks(mon,"done").Count==1,"conclusão registrada na data real");
    Check(j.History(mon).Count==3 && j.History(sat).Any(x=>x.Kind=="Planejada"),"histórico de planejamento e ações");
    var archived=j.AddTask("Arquivar fictício","Outro",sat,null,sat); j.Act(archived,"arquivar",mon); Check(!j.Tasks(mon,"pending").Any(x=>x.Id==archived),"arquivamento retira pendência");
    j.SaveNote(sat,"Nota fictícia"); var noteId=j.ConvertNote(sat,j.Note(sat),"Outro",mon); Check(j.Note(sat)=="" && j.Tasks(mon,"pending").Any(x=>x.Id==noteId),"converter nota sem redigitar");
    var other=new Journal(Path.Combine(root,"b","j.sqlite")); Check(other.Tasks(mon,"pending").Count==0 && other.Areas().Count==0,"bancos separados");
    var oldProfile=Path.Combine(root,"Roaming","LifeOS");
    var oldJournal=new Journal(Path.Combine(oldProfile,"dados","plano2027.sqlite"));
    oldJournal.SaveNote(mon,"Nota privada de teste");
    File.WriteAllText(Path.Combine(oldProfile,"config.json"),System.Text.Json.JsonSerializer.Serialize(new { DataDirectory=Path.Combine(oldProfile,"dados") }));
    File.WriteAllText(Path.Combine(oldProfile,"appearance.json"),"{}");
    var profile=UserProfile.PublicDirectory(Path.Combine(root,"Roaming"));
    var cleanDb=Path.Combine(profile,"dados","plano2027.sqlite");
    var clean=new Journal(cleanDb);
    Check(clean.Note(mon)=="" && clean.Areas().Count==0 && !File.Exists(Path.Combine(profile,"config.json")) && !File.Exists(Path.Combine(profile,"appearance.json")),"primeira abertura não incorpora perfil antigo");
    Check(clean.StudyCollections().Count==0 && clean.Garden().Count==0 && clean.Dump().Count==0 && clean.ReadRhythm().Moods.Count==0 && clean.Plan()==null,"sem material, plantas ou registros de demonstração");
    clean.SaveNote(mon,"Primeira nota");
    Check(new Journal(cleanDb).Note(mon)=="Primeira nota" && oldJournal.Note(mon)=="Nota privada de teste","reabertura preserva ambos os perfis isolados");
    bool refused=false;try{UserProfile.WritablePath(Path.Combine(AppContext.BaseDirectory,"dados"));}catch(IOException){refused=true;}
    Check(refused,"não gravar na pasta do executável");
    string csv=Path.Combine(root,"grade.csv"); var lines=new List<string>{"data;horario;titulo;area;pdf"}; var start=new DateOnly(2027,1,4); var last=new DateOnly(2027,2,13); int number=0; for(var day=start;day<=last;day=day.AddDays(1)) { if(day.DayOfWeek==DayOfWeek.Sunday) continue; number++; lines.Add($"{day:dd/MM/yyyy};08:00;Aula fictícia {number};Estudo;material-{number}.pdf"); } File.WriteAllLines(csv,lines,Encoding.UTF8);
    Check(number==36 && lines.Last().StartsWith("13/02/2027;"),"fixture cobre de 04/01 a 13/02, sem domingos");
    Check(j.ImportCsv(csv,mon)==36 && j.ImportCsv(csv,mon)==0,"36 linhas sintéticas e deduplicação");
    Check(j.Tasks(start,"agenda").Any(t=>t.Pdf==Path.Combine(root,"material-1.pdf")),"caminho local de PDF preservado");
    string backup=Path.Combine(root,"backup.sqlite"); j.Backup(backup); Journal.Validate(backup); j.AddTask("Após backup","Outro",mon,null,mon); string prior=j.Restore(backup); Check(File.Exists(prior) && !j.Tasks(mon,"agenda").Any(x=>x.Title=="Após backup"),"restauração mantém base anterior");
    Check(new Journal(prior).Tasks(mon,"agenda").Any(x=>x.Title=="Após backup"),"base anterior recuperável");
    string bad=Path.Combine(root,"invalido.sqlite"); File.WriteAllText(bad,"não é banco"); bool rejected=false; try {j.Restore(bad);} catch {rejected=true;} Check(rejected && j.Tasks(mon,"done").Count==1,"restauração inválida não altera base");
    var imported = j.Tasks(start,"agenda").Single(t=>t.Pdf==Path.Combine(root,"material-1.pdf"));
    j.EditOpenTask(imported.Id,"Título ajustado","Leitura",mon.AddDays(1),"13:45",null,mon);
    var adjusted = new Journal(db).Tasks(mon.AddDays(1),"agenda").Single(t=>t.Id==imported.Id);
    Check(adjusted.Time=="13:45" && adjusted.Area=="Leitura" && adjusted.Title=="Título ajustado","edição persistente de tarefa aberta");
    Check(adjusted.OriginalDate==start && adjusted.Pdf==imported.Pdf && j.ImportCsv(csv,mon)==0,"edição preserva origem, PDF e identidade da importação");
    Check(j.History(mon).Any(e=>e.Kind=="Movida" && e.Title=="Título ajustado"),"histórico da nova data");
    bool invalidEdit=false;
    try { j.EditOpenTask(imported.Id,"Inválida","Outra",sat,"27:00",null,mon); } catch (ArgumentException) { invalidEdit=true; }
    Check(invalidEdit && j.Tasks(mon.AddDays(1),"agenda").Contains(adjusted),"horário inválido não altera tarefa");
    bool closedEdit=false;
    try { j.EditOpenTask(id,"Inválida","Outra",sat,null,null,mon); } catch (InvalidOperationException) { closedEdit=true; }
    Check(closedEdit && j.Tasks(mon,"done").Single().Title=="Tarefa fictícia","edição recusada após conclusão");
    var helper=new Journal(Path.Combine(root,"auxiliar.sqlite"));
    var leap=new DateOnly(2028,2,29);
    Check(Journal.DaysInYear(2028)==366 && Journal.DaysInYear(2027)==365,"mapa anual e fevereiro");
    helper.SetEmotion(leap,8,leap);
    Check(new Journal(helper.DatabasePath).ReadRhythm().MoodText(leap)=="Ansiedade","detalhe anual persistente");
    helper.SetMood(leap,4,leap);
    Check(helper.ReadRhythm().MoodText(leap)=="Bem","carinha substitui emoção");
    helper.SetMood(leap,null,leap);
    Check(helper.ReadRhythm().MoodText(leap)=="Sem registro","limpar dia apaga detalhe");
    helper.SetEmotion(leap,6,leap);
    helper.SaveNote(leap,"Conteúdo restrito");
    helper.SaveProject(new(0,"Encontro",leap.AddDays(2),"Conferir sala",false));
    helper.SaveProject(new(0,"Finalizado",null,"",true));
    helper.AddTask("Preparar lista","Pessoal",leap,null,leap,"interno.pdf");
    var prompt=helper.PrepareQuestion(leap,"O que priorizar?",new(true,true,false,false,false));
    Check(prompt.Contains("Encontro") && prompt.Contains("02/03/2028") && !prompt.Contains("Finalizado") && !prompt.Contains("restrito") && !prompt.Contains("Motivação") && !prompt.Contains(".pdf"),"prévia com prazo, sem diário, humor ou arquivo");
    var full=helper.PrepareQuestion(leap,"Olá",new(false,false,false,true,true));
    Check(full.Contains("restrito")&&full.Contains("Motivação")&&!full.Contains("Encontro"),"consentimentos independentes");
    var copy=Path.Combine(root,"suporte.sqlite");
    helper.Backup(copy);
    var fromCopy=new Journal(Path.Combine(root,"outra.sqlite"));
    fromCopy.Restore(copy);
    Check(fromCopy.Projects().Count==2 && fromCopy.ReadRhythm().MoodText(leap)=="Motivação","backup de projetos e emoções");
    var fake=new TestAssistantHandler();
    using var http=new HttpClient(fake);
    var assistant=new Assistant(http);
    var credential=Guid.NewGuid().ToString("N");
    string[] legacy=["ollama","google","nvidia","groq","opencode"];
    Check(legacy.Select((id,i)=>Assistant.ResolveProvider(null,i).Id==id).All(ok=>ok),"compatibilidade do provedor da versão 0.8.0");
    Check(Assistant.ResolveProvider(null).Local && Assistant.ResolveProvider(null,5).Local &&
          Assistant.ResolveProvider("inexistente",1).Local,"preferência ausente ou desconhecida permanece local");
    Check(Assistant.Providers.Select(p=>p.Id).SequenceEqual(["google","nvidia","groq","ollama","openai","opencode"]),"ordem das seis opções de IA");
    foreach(var p in Assistant.Providers){
        Check(Assistant.ResolveProvider(p.Id,1)==p,"seleção por identificador: "+p.Name);
        var answer=await assistant.Ask(p,p.Model,credential,null,default);
        Check(answer=="OK" && fake.Address==p.Endpoint && fake.Message==Assistant.Probe && fake.Authorized!=p.Local && !fake.Raw.Contains(credential),"teste isolado: "+p.Name);
        if(p.Id=="openai"){
            using var probe=System.Text.Json.JsonDocument.Parse(fake.Raw);
            var fields=probe.RootElement;
            Check(fake.Address=="https://api.openai.com/v1/chat/completions" &&
                fields.GetProperty("max_completion_tokens").GetInt32()==32 && !fields.TryGetProperty("max_tokens",out _) &&
                !fields.GetProperty("store").GetBoolean() && fields.GetProperty("messages").GetArrayLength()==1,
                "OpenAI: limite, sem armazenamento solicitado e teste sem contexto");
        }
        await assistant.Ask(p,p.Model,credential,prompt,default);
        Check(fake.Message==prompt,"envio exato da prévia simulada");
    }
    fake.Refuse=true;
    bool denied=false;
    try{await assistant.Ask(Assistant.ResolveProvider("openai"),"modelo",credential,null,default);}
    catch(InvalidOperationException ex){denied=ex.Message.Contains("recusada")&&!ex.Message.Contains(credential);}
    Check(denied,"erro de autenticação sem revelar chave");
    Console.WriteLine($"{assertions} verificações passaram.");
}
finally { if(Directory.Exists(root)) Directory.Delete(root,true); }

// Garden QA: sandbox sintético; leitura v1, migração e restauração sem perda.
var gardenQaDir=Path.Combine(Path.GetTempPath(),"garden-qa-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(gardenQaDir);
try
{
    var day=new DateOnly(2027,1,4);
    var gardenDb=Path.Combine(gardenQaDir,"garden.sqlite");
    var j2=new Journal(gardenDb);
    j2.SaveNote(day,"nota sintética");
    j2.AddTask("Tarefa de migração","Estudos",day,null,day);
    var legacy=Path.Combine(gardenQaDir,"v1.sqlite");
    j2.Backup(legacy);
    using(var db=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+legacy+";Pooling=False"))
    {
        db.Open(); using var downgrade=db.CreateCommand();
        downgrade.CommandText="DROP TABLE IF EXISTS mood_details; DROP TABLE IF EXISTS personal_projects; DELETE FROM meta WHERE key='support'; DROP TABLE IF EXISTS garden_care; DROP TABLE IF EXISTS cycle_queue; DROP TABLE IF EXISTS active_notes; DROP TABLE IF EXISTS study_energy; DROP TABLE IF EXISTS review_steps; DELETE FROM meta WHERE key IN ('cycle','garden_care'); DROP TABLE IF EXISTS study_block_checks; DROP TABLE IF EXISTS daily_mood; DROP TABLE IF EXISTS manual_focus; DROP TABLE IF EXISTS review_history; DROP TABLE IF EXISTS study_origins; DROP TABLE IF EXISTS study_track; DROP TABLE IF EXISTS study_practice; DROP TABLE IF EXISTS study_plans; DELETE FROM meta WHERE key IN ('rhythm','study_track'); DROP TABLE IF EXISTS spaced_reviews; DROP TABLE IF EXISTS study_sessions; DROP TABLE IF EXISTS study_pdfs; DROP TABLE IF EXISTS study_subjects; DROP TABLE IF EXISTS study_collections; DROP TABLE IF EXISTS weekly_review_items; DROP TABLE IF EXISTS weekly_reviews; DROP TABLE IF EXISTS plant_task_credits; ALTER TABLE tasks DROP COLUMN plant_id; DROP TABLE garden_plants; DROP TABLE dump_items; DROP TABLE pillar_ratings; PRAGMA user_version=1;"; downgrade.ExecuteNonQuery();
    }
    var mig=new Journal(legacy);
    if(mig.Note(day)!="nota sintética" || mig.Tasks(day,"agenda").Count!=1)
        throw new Exception("A migração do jardim perdeu registros v1.");
    j2.AddPlant("Estudos","Banco do Brasil","Português",PlantSpecies.Lavanda,10);
    var example=j2.Garden().Single();
    j2.SetPlantProgress(example.Id,4);
    j2.SetPlantProgress(example.Id,4);
    if(new Journal(gardenDb).Garden().Single().Percent!=40) throw new Exception("Progresso absoluto não persistiu.");
    try { j2.SetPlantProgress(example.Id,11); throw new Exception("Excedeu a meta."); } catch(ArgumentException) {}
    var copy=Path.Combine(gardenQaDir,"jardim-backup.sqlite");
    j2.Backup(copy);
    if(new Journal(copy).Garden().Single().Completed!=4) throw new Exception("Backup perdeu o jardim.");
    var oldAgain=Path.Combine(gardenQaDir,"old-again.sqlite");
    mig.Backup(oldAgain);
    using(var db=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+oldAgain+";Pooling=False"))
    {
        db.Open(); using var downgrade=db.CreateCommand();
        downgrade.CommandText="DROP TABLE IF EXISTS mood_details; DROP TABLE IF EXISTS personal_projects; DELETE FROM meta WHERE key='support'; DROP TABLE IF EXISTS garden_care; DROP TABLE IF EXISTS cycle_queue; DROP TABLE IF EXISTS active_notes; DROP TABLE IF EXISTS study_energy; DROP TABLE IF EXISTS review_steps; DELETE FROM meta WHERE key IN ('cycle','garden_care'); DROP TABLE IF EXISTS study_block_checks; DROP TABLE IF EXISTS daily_mood; DROP TABLE IF EXISTS manual_focus; DROP TABLE IF EXISTS review_history; DROP TABLE IF EXISTS study_origins; DROP TABLE IF EXISTS study_track; DROP TABLE IF EXISTS study_practice; DROP TABLE IF EXISTS study_plans; DELETE FROM meta WHERE key IN ('rhythm','study_track'); DROP TABLE IF EXISTS spaced_reviews; DROP TABLE IF EXISTS study_sessions; DROP TABLE IF EXISTS study_pdfs; DROP TABLE IF EXISTS study_subjects; DROP TABLE IF EXISTS study_collections; DROP TABLE IF EXISTS weekly_review_items; DROP TABLE IF EXISTS weekly_reviews; DROP TABLE IF EXISTS plant_task_credits; ALTER TABLE tasks DROP COLUMN plant_id; DROP TABLE garden_plants; DROP TABLE dump_items; DROP TABLE pillar_ratings; PRAGMA user_version=1;"; downgrade.ExecuteNonQuery();
    }
    var preserved=j2.Restore(oldAgain);
    if(j2.Note(day)!="nota sintética" || j2.Garden().Count!=0 || new Journal(preserved).Garden().Count!=1)
        throw new Exception("Restaurar backup v1 não preservou a base anterior.");
    Console.WriteLine("OK: jardim (migração v1, progresso, limites, backup e restauração v1)");
    var v2=Path.Combine(gardenQaDir,"v2.sqlite");
    j2.AddPlant("Estudos","Canteiro legado","Matéria",PlantSpecies.Girassol,5);
    j2.Backup(v2);
    using(var db=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+v2+";Pooling=False"))
    {
        db.Open(); using var downgrade=db.CreateCommand();
        downgrade.CommandText="DROP TABLE IF EXISTS mood_details; DROP TABLE IF EXISTS personal_projects; DELETE FROM meta WHERE key='support'; DROP TABLE IF EXISTS garden_care; DROP TABLE IF EXISTS cycle_queue; DROP TABLE IF EXISTS active_notes; DROP TABLE IF EXISTS study_energy; DROP TABLE IF EXISTS review_steps; DELETE FROM meta WHERE key IN ('cycle','garden_care'); DROP TABLE IF EXISTS study_block_checks; DROP TABLE IF EXISTS daily_mood; DROP TABLE IF EXISTS manual_focus; DROP TABLE IF EXISTS review_history; DROP TABLE IF EXISTS study_origins; DROP TABLE IF EXISTS study_track; DROP TABLE IF EXISTS study_practice; DROP TABLE IF EXISTS study_plans; DELETE FROM meta WHERE key IN ('rhythm','study_track'); DROP TABLE IF EXISTS spaced_reviews; DROP TABLE IF EXISTS study_sessions; DROP TABLE IF EXISTS study_pdfs; DROP TABLE IF EXISTS study_subjects; DROP TABLE IF EXISTS study_collections; DROP TABLE IF EXISTS weekly_review_items; DROP TABLE IF EXISTS weekly_reviews; DROP TABLE IF EXISTS plant_task_credits; ALTER TABLE tasks DROP COLUMN plant_id; DROP TABLE dump_items; DROP TABLE pillar_ratings; PRAGMA user_version=2;"; downgrade.ExecuteNonQuery();
    }
    var v3=new Journal(v2);
    if(v3.Garden().Count!=1 || v3.Dump().Count!=0 || v3.PillarRatings().Count!=0)
        throw new Exception("Migração v2→v3 inválida.");
    string id=v3.SaveDump(null,"Série sintética",DumpKind.Serie,"A testar",48);
    try{ v3.SaveDump(null,"SÉRIE SINTÉTICA",DumpKind.Serie,"",null); throw new Exception("Duplicata foi salva."); }
    catch(InvalidOperationException){}
    v3.SetDumpState(id,DumpState.EmAndamento);
    v3.SaveDump(id,"Série editada",DumpKind.Serie,"A testar",51);
    v3.SavePillarRatings(new Dictionary<string,int?>{["Saúde"]=1,["Estudos"]=10});
    try { v3.SavePillarRatings(new Dictionary<string,int?>{["Saúde"]=11}); throw new Exception("Nota inválida aceita."); }
    catch(ArgumentException){}
    var v3copy=Path.Combine(gardenQaDir,"v3.sqlite"); v3.Backup(v3copy);
    var replay=new Journal(v3copy);
    if(replay.Dump().Single().Minutes!=51 || replay.Dump().Single().State!=DumpState.EmAndamento ||
       replay.PillarRatings()["Saúde"]!=1 || replay.PillarRatings()["Estudos"]!=10)
        throw new Exception("Backup v3 perdeu o Dump ou as notas.");
    Console.WriteLine("OK: Dump e radar (migração v2, deduplicação, edição, estado, limites e backup v3)");

    // QA v4: migração v3->v4, vínculo aula->planta sem duplicar e revisão de domingo local.
    var v3Legacy=Path.Combine(gardenQaDir,"v3-legacy.sqlite"); v3.Backup(v3Legacy);
    using(var db=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+v3Legacy+";Pooling=False"))
    {
        db.Open(); using var downgrade=db.CreateCommand();
        downgrade.CommandText="DROP TABLE IF EXISTS mood_details; DROP TABLE IF EXISTS personal_projects; DELETE FROM meta WHERE key='support'; DROP TABLE IF EXISTS garden_care; DROP TABLE IF EXISTS cycle_queue; DROP TABLE IF EXISTS active_notes; DROP TABLE IF EXISTS study_energy; DROP TABLE IF EXISTS review_steps; DELETE FROM meta WHERE key IN ('cycle','garden_care'); DROP TABLE IF EXISTS study_block_checks; DROP TABLE IF EXISTS daily_mood; DROP TABLE IF EXISTS manual_focus; DROP TABLE IF EXISTS review_history; DROP TABLE IF EXISTS study_origins; DROP TABLE IF EXISTS study_track; DROP TABLE IF EXISTS study_practice; DROP TABLE IF EXISTS study_plans; DELETE FROM meta WHERE key IN ('rhythm','study_track'); DROP TABLE IF EXISTS spaced_reviews; DROP TABLE IF EXISTS study_sessions; DROP TABLE IF EXISTS study_pdfs; DROP TABLE IF EXISTS study_subjects; DROP TABLE IF EXISTS study_collections; DROP TABLE IF EXISTS weekly_review_items; DROP TABLE IF EXISTS weekly_reviews; DROP TABLE IF EXISTS plant_task_credits; ALTER TABLE tasks DROP COLUMN plant_id; PRAGMA user_version=3;"; downgrade.ExecuteNonQuery();
    }
    var v4=new Journal(v3Legacy);
    if(v4.Dump().Count!=1 || v4.Garden().Count!=1 || v4.PillarRatings()["Estudos"]!=10)
        throw new Exception("Migração v3→v4 perdeu dados anteriores.");

    var sunday=new DateOnly(2027,1,10);
    var monday=new DateOnly(2027,1,11);
    var qaDb=Path.Combine(gardenQaDir,"v4-review.sqlite");
    var rj=new Journal(qaDb);
    rj.AddPlant("Estudos","Concurso Sintético","Português",PlantSpecies.Lavanda,5);
    rj.AddPlant("Estudos","Concurso Sintético","Matemática",PlantSpecies.Girassol,2);
    var ptPlant=rj.Garden().Single(p=>p.Subject=="Português");
    var matPlant=rj.Garden().Single(p=>p.Subject=="Matemática");
    rj.SetPlantProgress(matPlant.Id,1);

    bool invalidPlantRejected=false;
    try { rj.AddTask("Aula inválida","Estudos",sunday,"09:00",sunday,null,"inexistente"); }
    catch(ArgumentException) { invalidPlantRejected=true; }
    if(!invalidPlantRejected) throw new Exception("Aceitou vínculo com planta inexistente.");

    var lessonToMove=rj.AddTask("Aula para mover","Estudos",sunday.AddDays(-1),"09:00",sunday.AddDays(-1),null,ptPlant.Id);
    rj.Act(lessonToMove,"hoje",sunday);
    rj.Act(lessonToMove,"reagendar",sunday,monday.AddDays(2));
    if(rj.Garden().Single(p=>p.Id==ptPlant.Id).Completed!=0) throw new Exception("Mover tarefa alterou progresso da planta.");
    var lessonToArchive=rj.AddTask("Aula arquivada","Estudos",sunday,null,sunday,null,ptPlant.Id);
    rj.Act(lessonToArchive,"arquivar",sunday);
    if(rj.Garden().Single(p=>p.Id==ptPlant.Id).Completed!=0) throw new Exception("Arquivar tarefa alterou progresso da planta.");

    var unlinked=rj.AddTask("Aula vinculada depois","Estudos",sunday,"10:00",sunday);
    rj.SetTaskPlant(unlinked,ptPlant.Id);
    rj.Act(unlinked,"concluir",sunday);
    if(rj.Garden().Single(p=>p.Id==ptPlant.Id).Completed!=1) throw new Exception("Conclusão não avançou a planta vinculada.");
    bool secondCompleteBlocked=false;
    try { rj.Act(unlinked,"concluir",sunday); } catch(InvalidOperationException) { secondCompleteBlocked=true; }
    if(!secondCompleteBlocked || rj.Garden().Single(p=>p.Id==ptPlant.Id).Completed!=1)
        throw new Exception("Reconclusão duplicou progresso.");
    bool linkAfterDoneBlocked=false;
    try { rj.SetTaskPlant(unlinked,matPlant.Id); } catch(InvalidOperationException) { linkAfterDoneBlocked=true; }
    if(!linkAfterDoneBlocked) throw new Exception("Permitiu vincular tarefa já concluída.");

    rj.SetPlantProgress(matPlant.Id,2); // já em 100% (2/2)
    var cappedLesson=rj.AddTask("Revisão extra","Estudos",sunday,"11:00",sunday,null,matPlant.Id);
    rj.Act(cappedLesson,"concluir",sunday);
    if(rj.Garden().Single(p=>p.Id==matPlant.Id).Completed!=2) throw new Exception("Ultrapassou a meta da planta.");

    // Preparar agenda da segunda às 08:00 e Dump para testar revisão local.
    rj.AddTask("Reunião fixa","Trabalho",monday,"08:00",sunday);
    rj.SaveDump(null,"Filme concluído",DumpKind.Filme,"",90);
    rj.SetDumpState(rj.Dump().Single(d=>d.Title=="Filme concluído").Id,DumpState.Concluido);
    rj.SaveDump(null,"Filme sem duração",DumpKind.Filme,"",null);
    rj.SaveDump(null,"Livro em andamento",DumpKind.Livro,"",25);
    rj.SetDumpState(rj.Dump().Single(d=>d.Title=="Livro em andamento").Id,DumpState.EmAndamento);
    rj.SaveDump(null,"Livro quero",DumpKind.Livro,"",30);
    rj.SaveDump(null,"Série arquivada",DumpKind.Serie,"",45);
    rj.SetDumpState(rj.Dump().Single(d=>d.Title=="Série arquivada").Id,DumpState.Arquivado);

    int tasksBefore=rj.Tasks(monday,"agenda").Count;
    var review=rj.GenerateLocalWeeklyReview(sunday,new LocalReviewOptions(8,21,60,120,2));
    if(review.WeekStart!=monday || review.WeekEnd!=monday.AddDays(6) || review.Source!="local")
        throw new Exception("Semana ou origem da revisão local inválidas.");
    if(rj.Tasks(monday,"agenda").Count!=tasksBefore)
        throw new Exception("Gerar revisão alterou a agenda sem aceite.");
    if(review.Blocks.Any(b=>b.PlannedDate.DayOfWeek==DayOfWeek.Sunday))
        throw new Exception("Revisão sugeriu bloco de estudos no domingo.");
    if(review.Blocks.Where(b=>b.PlannedDate==monday).Any(b=>b.Time=="08:00" || b.Time=="08:30"))
        throw new Exception("Revisão colidiu com tarefa existente às 08:00.");

    var bookPick=review.Leisure.Single(l=>l.Kind==DumpKind.Livro);
    var moviePick=review.Leisure.Single(l=>l.Kind==DumpKind.Filme);
    var seriesPick=review.Leisure.Single(l=>l.Kind==DumpKind.Serie);
    if(!bookPick.FromDump || bookPick.Title!="Livro em andamento") throw new Exception("Não priorizou livro em andamento do Dump.");
    if(!moviePick.FromDump || moviePick.Title!="Filme sem duração" || moviePick.FitsWindow is not null)
        throw new Exception("Filme sem duração não preservou incerteza ou trouxe concluído.");
    if(seriesPick.FromDump || !string.IsNullOrEmpty(seriesPick.Title))
        throw new Exception("Inventou série quando não havia nenhuma ativa no Dump.");

    var firstBlock=review.Blocks.First();
    var secondBlock=review.Blocks.Skip(1).First();
    rj.SetReviewBlockAccepted(firstBlock.Id,true);
    rj.SetReviewBlockAccepted(secondBlock.Id,true);
    rj.UpdateReviewBlock(secondBlock.Id,secondBlock.PlannedDate,"15:00",60,"Estudar Português (ajustado)",secondBlock.Area);
    // Forçar conflito externo no horário do secondBlock para validar detecção sem sobreposição.
    rj.AddTask("Compromisso inesperado","Trabalho",secondBlock.PlannedDate,"15:30",sunday);
    var preview=rj.PreviewApplyWeeklyReview(monday);
    if(preview.ToCreate.Count!=1 || preview.Conflicts.Count!=1)
        throw new Exception("Prévia não separou bloco válido e conflito.");

    var applied=rj.ApplyWeeklyReview(monday,sunday);
    if(applied.Created!=1 || applied.Conflicts.Count!=1)
        throw new Exception("Aplicação gravou conflito ou falhou ao criar bloco válido.");
    var reapplied=rj.ApplyWeeklyReview(monday,sunday);
    if(reapplied.Created!=0 || reapplied.AlreadyApplied!=1)
        throw new Exception("Reaplicação duplicou tarefa.");

    var createdTask=rj.Tasks(firstBlock.PlannedDate,"agenda").Single(t=>t.Title==firstBlock.Title);
    if(createdTask.PlantId!=ptPlant.Id) throw new Exception("Tarefa aplicada não preservou vínculo com a planta.");
    if(!rj.TasksInRange(monday,monday.AddDays(6)).Any(t=>t.Id==createdTask.Id))
        throw new Exception("TasksInRange não listou a tarefa aplicada na semana.");
    rj.Act(createdTask.Id,"concluir",firstBlock.PlannedDate);
    if(rj.DoneCountInRange(monday,monday.AddDays(6))<1)
        throw new Exception("DoneCountInRange não contou a tarefa concluída na semana.");
    if(rj.Garden().Single(p=>p.Id==ptPlant.Id).Completed!=2)
        throw new Exception("Concluir tarefa gerada pela revisão não avançou a planta.");

    rj.SaveReviewNotes(monday,"Semana equilibrada.");
    var reopened=new Journal(qaDb);
    if(reopened.GetWeeklyReview(monday)?.Notes!="Semana equilibrada.")
        throw new Exception("Notas da revisão não persistiram offline.");

    // Restauração de backup v3 em cima de v4 deve funcionar e preservar base v4 anterior.
    var prevV4=rj.Restore(v3Legacy);
    if(new Journal(prevV4).GetWeeklyReview(monday) is null || rj.Dump().Count!=1)
        throw new Exception("Restauração v3 não preservou base v4 anterior.");
    Console.WriteLine("OK: vínculo aula→planta, revisão de domingo local e migração/backup v4");

    // QA v5: importação automática de pasta de concursos, contagem de páginas, plantas automáticas, Pomodoro e revisão espaçada sem domingo.
    var studyRoot=Path.Combine(gardenQaDir,"Concurso Sintético");
    var ptDir=Path.Combine(studyRoot,"Português");
    var mfDir=Path.Combine(studyRoot,"Matemática Financeira");
    Directory.CreateDirectory(ptDir); Directory.CreateDirectory(mfDir);
    File.WriteAllText(Path.Combine(ptDir,"Aula 1.pdf"),"%PDF-1.4\n1 0 obj << /Type /Pages /Count 35 >> endobj\n%%EOF",Encoding.Latin1);
    File.WriteAllText(Path.Combine(ptDir,"Aula 2.pdf"),"%PDF-1.4\n1 0 obj << /Type /Pages /Count 28 >> endobj\n%%EOF",Encoding.Latin1);
    File.WriteAllText(Path.Combine(ptDir,"Aula 10.pdf"),"%PDF-1.4\n1 0 obj << /Type /Pages /Count 40 >> endobj\n%%EOF",Encoding.Latin1);
    File.WriteAllText(Path.Combine(mfDir,"Aula 1.pdf"),"%PDF-1.4\n1 0 obj << /Type /Pages /Count 42 >> endobj\n%%EOF",Encoding.Latin1);

    var sj=new Journal(Path.Combine(gardenQaDir,"v5-studies.sqlite"));
    var satStudy=new DateOnly(2027,1,9); // sábado -> D+1 seria domingo, deve pular para segunda 11/01
    var imp=sj.ImportStudyFolder(studyRoot,null,"Estudos",true,satStudy);
    if(imp.SubjectsAdded!=2 || imp.PdfsAdded!=4 || imp.PlantsCreated!=2)
        throw new Exception("Importação automática da pasta falhou.");
    var reimp=sj.ImportStudyFolder(studyRoot,null,"Estudos",true,satStudy);
    if(reimp.SubjectsAdded!=0 || reimp.PdfsAdded!=0 || reimp.PlantsCreated!=0)
        throw new Exception("Reimportação da pasta duplicou itens.");

    var subjects=sj.StudySubjects(imp.CollectionId);
    var ptSub=subjects.Single(s=>s.Name=="Português");
    var ptPdfs=sj.StudyPdfs(ptSub.Id);
    if(ptPdfs.Select(p=>p.Title).SequenceEqual(new[]{"Aula 1","Aula 2","Aula 10"})==false)
        throw new Exception("Ordenação natural dos PDFs falhou.");
    if(ptPdfs[0].TotalPages!=35) throw new Exception("Contagem local de páginas do PDF falhou.");

    sj.SetPdfCompleted(ptPdfs[0].Id,true,satStudy);
    if(sj.Garden().Single(p=>p.Id==ptSub.PlantId).Completed!=1)
        throw new Exception("Concluir PDF não atualizou a planta automática no Jardim.");
    sj.SetPdfCompleted(ptPdfs[0].Id,false,satStudy);
    sj.SetPdfCompleted(ptPdfs[0].Id,true,satStudy);
    if(sj.Garden().Single(p=>p.Id==ptSub.PlantId).Completed!=1)
        throw new Exception("Desmarcar e remarcar PDF duplicou progresso na planta.");

    var dueMon=sj.DueSpacedReviews(new DateOnly(2027,1,11));
    if(dueMon.Count!=1 || dueMon[0].NextDate!=new DateOnly(2027,1,11))
        throw new Exception("Revisão espaçada não pulou o domingo para segunda.");

    sj.UpdatePdfPages(ptPdfs[1].Id,18,28,satStudy,25,true);
    if(sj.StudyMinutesInRange(satStudy,satStudy)!=25 || sj.StudyPdfs(ptSub.Id)[1].PagesRead!=18)
        throw new Exception("Registro de páginas/sessão não persistiu.");

    sj.CompleteSpacedReview(dueMon[0].Id,ReviewEase.Bom,new DateOnly(2027,1,11));
    if(sj.DueSpacedReviews(new DateOnly(2027,1,11)).Any(r=>r.Id==dueMon[0].Id))
        throw new Exception("Revisão espaçada concluída continuou pendente hoje.");
    var v5Backup=Path.Combine(gardenQaDir,"v5-backup.sqlite");
    sj.Backup(v5Backup);
    if(new Journal(v5Backup).StudyCollections().Count!=1)
        throw new Exception("Backup v5 perdeu coleções de estudos.");
    var trDir=Path.Combine(gardenQaDir,"Trilha fictícia");
    Directory.CreateDirectory(trDir);
    var startTrack=new DateOnly(2027,1,4);
    var trackEntries=new List<TrackEntry>();
    for(int i=0;i<5;i++)
    {
        string path=$"modelo_{i}.pdf";
        var bytes=Encoding.ASCII.GetBytes($"%PDF-1.4\n1 0 obj << /Type /Pages /Count {10+i} >> endobj\n%%EOF");
        File.WriteAllBytes(Path.Combine(gardenQaDir,path),bytes);
        List<TrackOrigin> origins=[new("Curso A","Grupo A",path)];
        if(i<2)
        {
            File.WriteAllBytes(Path.Combine(gardenQaDir,"outra_"+path),bytes);
            origins.Add(new("Curso B","Grupo B","outra_"+path));
        }
        trackEntries.Add(new($"Lição {i}",$"Matéria {i}",i,i+1,i<2?1:i,10+i,
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)),false,origins));
    }
    var trJson=Path.Combine(trDir,"LifeOS.trilha.json");
    var trModel=new TrackManifest("Curso de teste",startTrack,"06:00","Conferir",trackEntries);
    File.WriteAllText(trJson,System.Text.Json.JsonSerializer.Serialize(trModel));
    var tr=sj.ImportStudyFolder(trDir,null,"Estudos",true,startTrack);
    var trLib=sj.Readings(tr.CollectionId); var plan=sj.Plan(tr.CollectionId)!;
    if(trLib.Count!=5||trLib[0].Courses.Length!=2||trLib.Sum(x=>x.Pdf.TotalPages)!=60||trLib.Any(x=>x.Seen))
        throw new Exception("Vínculos ou páginas incorretos.");
    var firstDay=Journal.Blocks(plan,trLib,startTrack);
    if(firstDay.Count!=3||firstDay[0].Time!=new TimeOnly(6,0)||firstDay[1].Material!.Rank!=2||
        Journal.Blocks(plan,trLib,startTrack.AddDays(-1)).Count!=0 || Journal.Blocks(plan,trLib,startTrack.AddDays(6)).Count!=0)
        throw new Exception("Datas ou matérias do ciclo incorretas.");
    var pdfKey=trLib.First().Pdf.Id;
    sj.UpdatePdfPages(pdfKey,6,10,startTrack);
    sj.Practice(pdfKey,startTrack,10,7,"Conferir frações");
    sj.SetPlanHour(tr.CollectionId,new(7,30));
    var repeat=sj.ImportStudyFolder(trDir,null,"Estudos",true,startTrack);
    var line=sj.Readings(tr.CollectionId)[0];
    if(repeat.PdfsAdded!=0||line.Pdf.PagesRead!=6||!line.Matches(5,startTrack)||!line.Matches(8,startTrack)||line.Matches(6,startTrack)||
        !line.Matches(6,startTrack.AddDays(1))||line.Hits!=7||line.Mistake!="Conferir frações"||sj.Plan(tr.CollectionId)!.Hour!=new TimeOnly(7,30))
        throw new Exception("Reimportação ou filtros perderam a leitura.");
    var nextRev=sj.DueSpacedReviews(startTrack.AddDays(1)).Single(x=>x.PdfId==pdfKey);
    sj.CompleteSpacedReview(nextRev.Id,ReviewEase.Bom,startTrack.AddDays(1));
    if(!sj.Readings(tr.CollectionId)[0].Matches(7,startTrack.AddDays(1))) throw new Exception("Revisão não contabilizada.");
    sj.Practice(pdfKey,startTrack.AddDays(2),1,0,"Erro");
    if(sj.Readings(tr.CollectionId)[0].Next!=startTrack.AddDays(3)) throw new Exception("Erro não antecipou revisão.");
    foreach(var item in trLib.Take(2)) sj.SetPdfCompleted(item.Pdf.Id,true,startTrack);
    if(Journal.Blocks(plan,sj.Readings(tr.CollectionId),startTrack)[0].Material!.Phase!=2) throw new Exception("Não avançou a fase.");
    var backupTrack=Path.Combine(gardenQaDir,"trilha.sqlite");
    sj.Backup(backupTrack);
    var restoreTrack=new Journal(Path.Combine(gardenQaDir,"restaurado.sqlite"));
    restoreTrack.Restore(backupTrack);
    if(restoreTrack.Readings(tr.CollectionId)[0].Attempts!=11 || restoreTrack.Readings(tr.CollectionId).Count!=5)
        throw new Exception("Backup perdeu a trilha.");
    var cycleDb=new Journal(Path.Combine(gardenQaDir,"cycle.sqlite"));
    var cycleId=cycleDb.ImportStudyFolder(trDir,null,"Estudos",true,startTrack).CollectionId;
    var collection=cycleDb.Plan(cycleId)!;
    var coursePdfs=cycleDb.Readings(cycleId);
    var queue=cycleDb.Cycle(collection,coursePdfs,startTrack,startTrack);
    cycleDb.MarkBlock(cycleId,startTrack,0,queue[0]);
    var sat2=startTrack.AddDays(5);var nextStudy=sat2.AddDays(2);
    var after=cycleDb.Cycle(collection,coursePdfs,sat2,sat2);
    if(after[0].Material!=queue[1].Material||after[1].Action!=queue[2].Action)throw new Exception("Fila avançou sem estudar.");
    if(cycleDb.Cycle(collection,coursePdfs,sat2.AddDays(1),sat2.AddDays(1)).Count!=0)throw new Exception("Domingo ocupado.");
    var mondayCycle=new Journal(cycleDb.DatabasePath).Cycle(collection,coursePdfs,nextStudy,nextStudy);
    if(!after.SequenceEqual(mondayCycle))throw new Exception("A fila se perdeu ao reabrir.");
    cycleDb.MarkBlock(cycleId,nextStudy,2,mondayCycle[2]);
    if(!cycleDb.Cycle(collection,coursePdfs,nextStudy,nextStudy).SequenceEqual(mondayCycle))
        throw new Exception("Marcação fora de ordem deslocou os outros blocos.");
    cycleDb.MarkBlock(cycleId,nextStudy,2,null);
    if(!cycleDb.Cycle(collection,coursePdfs,nextStudy.AddDays(1),nextStudy.AddDays(1)).SequenceEqual(mondayCycle))
        throw new Exception("Desmarcar não devolveu o bloco à fila.");
    cycleDb.Energy(nextStudy,true);
    var firstPdf=coursePdfs[0].Pdf;
    cycleDb.ActiveSession(firstPdf,nextStudy,15,3,8,9,"teste de erro");
    if(cycleDb.ReadRhythm().Qualifies(nextStudy))throw new Exception("Baixa energia aceitou menos de 25 min e 10 questões.");
    cycleDb.ActiveSession(firstPdf,nextStudy,0,0,1,1,"");
    if(!cycleDb.ReadRhythm().Qualifies(nextStudy) || cycleDb.LowEnergy(nextStudy.AddDays(1)))throw new Exception("Meta de dez questões ou virada incorreta.");
    cycleDb.Energy(nextStudy.AddDays(1),true);
    cycleDb.ActiveSession(firstPdf,nextStudy.AddDays(1),25,0,0,0,"");
    if(!cycleDb.ReadRhythm().Qualifies(nextStudy.AddDays(1)))throw new Exception("Bloco de 25 min não contado.");
    if(!cycleDb.UpcomingSteps().Select(x=>x.Date).SequenceEqual(new[]{1,7,30}.Select(n=>Journal.NextNonSunday(nextStudy.AddDays(n)))))throw new Exception("Passos incorretos.");
    if(cycleDb.CalendarMarks(nextStudy,nextStudy.AddDays(30)).Values.Sum(x=>x.Reviews)!=3)
        throw new Exception("Calendário duplicou ou omitiu revisões.");
    var quickReview=cycleDb.DueSpacedReviews(nextStudy.AddDays(1)).Single();
    cycleDb.CompleteSpacedReview(quickReview.Id,ReviewEase.Bom,nextStudy.AddDays(1));
    if(cycleDb.Readings(cycleId)[0].Next!=nextStudy.AddDays(7))throw new Exception("Próximo passo não é D+7.");
    try{cycleDb.ActiveSession(firstPdf,nextStudy,50,500,2,3,"teste");throw new Exception("Aceitou páginas excessivas.");}catch(ArgumentException){}
    if(cycleDb.StudyMinutesInRange(nextStudy,nextStudy)!=15)throw new Exception("Sessão inválida contabilizada.");
    var seed=cycleDb.Garden().First();
    if(!cycleDb.Water(seed.Id,startTrack)||cycleDb.Water(seed.Id,startTrack))throw new Exception("Rega duplicou.");
    cycleDb.UpdatePlant(seed.Id,PlantSpecies.Ipe,null);
    if(cycleDb.Garden().Single(x=>x.Id==seed.Id).Completed!=0)throw new Exception("Rega deu crédito.");
    var pendingPdf=mondayCycle[0].Material!.Pdf;
    cycleDb.SetPdfCompleted(pendingPdf.Id,true,nextStudy);
    if(cycleDb.UpcomingSteps().Count(x=>x.Id==pendingPdf.Id)!=3 ||
       cycleDb.Cycle(collection,cycleDb.Readings(cycleId),nextStudy.AddDays(2),nextStudy.AddDays(2))[0].Action!="Praticar questões")
        throw new Exception("Conclusão pela biblioteca não gerou revisão ou manteve leitura passiva.");
    Console.WriteLine("OK: fila, falta, domingo, persistência, 25 min/10 questões, sessão atômica, D+1/7/30 e rega.");
    File.WriteAllText(Path.Combine(gardenQaDir,"modelo_0.pdf"),"modificado");
    try{sj.ImportStudyFolder(trDir,null,"Estudos",true,startTrack);throw new Exception("Não detectou alteração do PDF.");}
    catch(InvalidDataException){}
    if(sj.Readings(tr.CollectionId)[0].Attempts!=11) throw new Exception("Falha de importação mudou o progresso.");
    Console.WriteLine("OK: trilha, interseções, agenda, horários, filtros, questões, revisão antecipada, reimportação, backup, restauração e hash.");
    var rhythmDb=Path.Combine(gardenQaDir,"ritmo.sqlite");
    var rhythmJournal=new Journal(rhythmDb);
    var fri=new DateOnly(2027,1,8);var mon2=fri.AddDays(3);
    rhythmJournal.SetMood(fri,2,mon2);rhythmJournal.SetMood(fri,4,mon2);
    if(rhythmJournal.ReadRhythm().Moods.Single().Value!=4 || rhythmJournal.ReadRhythm().Streak(mon2).Current!=0) throw new Exception("Humor duplicou ou contou foco.");
    rhythmJournal.SetMood(fri,null,mon2);
    if(rhythmJournal.ReadRhythm().Moods.Count!=0) throw new Exception("Não apagou humor.");
    try{rhythmJournal.SetMood(mon2.AddDays(1),1,mon2);throw new Exception("Aceitou humor futuro.");}catch(ArgumentException){}
    rhythmJournal.SetMood(mon2,5,mon2);
    rhythmJournal.SetManualFocus(fri,null,30,mon2);
    rhythmJournal.SetManualFocus(fri,null,40,mon2);
    rhythmJournal.LogStudySession(null,null,fri,25);
    rhythmJournal.LogStudySession(null,null,fri.AddDays(1),1);
    rhythmJournal.LogStudySession(null,null,fri.AddDays(2),5);
    if(rhythmJournal.ReadRhythm().Streak(mon2)!=new Chain(2,2) || rhythmJournal.StudyMinutesInRange(fri,fri)!=65)
        throw new Exception("Domingo ou repetição distorceu sequência.");
    try{rhythmJournal.SetManualFocus(fri,null,1440,mon2);throw new Exception("Aceitou mais de 24 horas.");}catch(ArgumentException){}
    if(rhythmJournal.ManualFocus(fri,null)!=40) throw new Exception("Falha alterou sessão manual anterior.");
    rhythmJournal.SetManualFocus(fri,null,0,mon2);
    if(rhythmJournal.StudyMinutesInRange(fri,fri)!=25) throw new Exception("Correção removeu Pomodoro.");
    rhythmJournal.SetManualFocus(mon2,null,15,mon2);
    if(rhythmJournal.ReadRhythm().Streak(mon2.AddDays(1))!=new Chain(3,3) || rhythmJournal.ReadRhythm().Streak(mon2.AddDays(2))!=new Chain(0,3))
        throw new Exception("Hoje em aberto ou falta não respeitou a virada.");
    var rback=Path.Combine(gardenQaDir,"ritmo-backup.sqlite"); rhythmJournal.Backup(rback);
    var restoredRhythm=new Journal(Path.Combine(gardenQaDir,"ritmo-limpo.sqlite"));
    if(restoredRhythm.ReadRhythm().Activity.Count!=0 || restoredRhythm.ReadRhythm().Moods.Count!=0)throw new Exception("Vazou entre bancos.");
    restoredRhythm.Restore(rback);
    if(restoredRhythm.ReadRhythm().Moods[mon2]!=5 || restoredRhythm.ManualFocus(mon2,null)!=15) throw new Exception("Perdeu humor ou minutos ao restaurar.");
    var keySubject=trLib[0].Pdf.SubjectId;
    sj.SetManualFocus(mon2,keySubject,17,mon2);
    sj.LogStudySession(pdfKey,keySubject,mon2,30);
    var profile=sj.ReadRhythm();
    var stats=profile.BySubject(sj.Readings(tr.CollectionId),startTrack,mon2).Single(b=>b.Id==keySubject);
    var courseStats=profile.BySubject(sj.Readings(tr.CollectionId),mon2,mon2,"Curso B").Single(b=>b.Id==keySubject);
    if(stats.Attempts!=11 || stats.Hits!=7 || stats.Reviews!=1 || stats.Minutes!=47 || stats.ReadPercent!=100 ||
       courseStats.Minutes!=30 || courseStats.Attempts!=0)throw new Exception("Agrupamento por matéria ou período incorreto.");
    using(var downgrade=new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={sj.DatabasePath};Pooling=False"))
    {
        downgrade.Open();using var strip=downgrade.CreateCommand();
        strip.CommandText="DROP TABLE mood_details;DROP TABLE personal_projects;DELETE FROM meta WHERE key='support';DROP TABLE study_block_checks;DROP TABLE manual_focus;DROP TABLE daily_mood;DROP TABLE review_history;DELETE FROM meta WHERE key='rhythm';";
        strip.ExecuteNonQuery();
    }
    var recovered=new Journal(sj.DatabasePath);
    if(recovered.ReadRhythm().BySubject(recovered.Readings(tr.CollectionId),startTrack,mon2).Single(b=>b.Id==keySubject).Reviews!=1)
        throw new Exception("Migração não preservou a data de revisão conhecida.");
    Console.WriteLine("OK: humor, sequência, domingo, repetição, tempo manual, correção, gráficos, migração 0.5, backup e bancos separados.");
    Console.WriteLine("OK: estudos v5 (importação de pasta, ordem natural, páginas PDF, plantas automáticas, Pomodoro e revisão espaçada sem domingo)");
}
finally { if(Directory.Exists(gardenQaDir)) Directory.Delete(gardenQaDir,true); }

sealed class TestAssistantHandler:HttpMessageHandler
{
    public string? Message,Address;
    public string Raw="";
    public bool Authorized,Refuse;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancel)
    {
        Raw=await request.Content!.ReadAsStringAsync(cancel);
        using var json=System.Text.Json.JsonDocument.Parse(Raw);
        Message=json.RootElement.GetProperty("messages").EnumerateArray().Last().GetProperty("content").GetString();
        Address=request.RequestUri!.ToString();Authorized=request.Headers.Authorization!=null;
        return new HttpResponseMessage(Refuse?System.Net.HttpStatusCode.Unauthorized:System.Net.HttpStatusCode.OK){
            Content=new StringContent("""{"choices":[{"message":{"content":"OK"}}]}""")
        };
    }
}
