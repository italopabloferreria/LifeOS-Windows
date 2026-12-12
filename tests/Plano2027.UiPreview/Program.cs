using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Plano2027.App;
using Plano2027.Core;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if(args.Length!=1) { Console.Error.WriteLine("Uso: UiPreview <pasta-ficticia-inedita>"); return 2; }
        var root=Path.GetFullPath(args[0]);
        if(Directory.Exists(root) || File.Exists(root)) throw new InvalidOperationException("Use uma pasta inédita para não tocar em dados existentes.");
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("PLANO2027_TEST_PROFILE",Path.Combine(root,"perfil-ficticio"));
        var fixture=new Journal(Path.Combine(root,"perfil-ficticio","dados","plano2027.sqlite"));
        var today=DateOnly.FromDateTime(DateTime.Today);
        var current=new TimeOnly(8,45);
        string H(int mins)=>current.AddMinutes(mins).ToString("HH:mm",CultureInfo.InvariantCulture);
        fixture.AddTask("Revisar proposta do projeto","Trabalho",today,H(15),today);
        fixture.AddTask("Aula de Português","Estudos",today,H(105),today);
        fixture.AddTask("Rever orçamento","Finanças",today,"14:30",today);
        fixture.AddTask("Caminhada no parque","Saúde",today,"17:45",today);
        fixture.AddTask("Separar documentos","Pessoal",today.AddDays(-1),null,today);
        var done=fixture.AddTask("Planejar a manhã","Pessoal",today,null,today);
        fixture.Act(done,"concluir",today);
        fixture.AddPlant("Estudos","Banco do Brasil (exemplo)","Português",PlantSpecies.Lavanda,10);
        fixture.AddPlant("Estudos","Banco do Brasil (exemplo)","Matemática Financeira",PlantSpecies.Girassol,10);
        fixture.AddPlant("Estudos","Banco do Brasil (exemplo)","Conhecimentos Bancários",PlantSpecies.Camelia,10);
        fixture.AddPlant("Pessoal","Estante","Ler 20 páginas",PlantSpecies.Jasmim,20);
        var plant=fixture.Garden().Single(p=>p.Subject=="Português");
        fixture.SetPlantProgress(plant.Id,2);
        fixture.SetPlantProgress(fixture.Garden().Single(p=>p.Subject=="Matemática Financeira").Id,7);
        fixture.SetPlantProgress(fixture.Garden().Single(p=>p.Subject=="Conhecimentos Bancários").Id,4);
        fixture.SavePillarRatings(new Dictionary<string,int?> {["Saúde"]=7,["Estudos"]=9,["Trabalho"]=8,
            ["Finanças"]=6,["Relações"]=9,["Casa"]=6,["Lazer"]=9,["Pessoal"]=7});
        fixture.SaveDump(null,"O Hobbit",DumpKind.Livro,"Exemplo · 25 min por sessão",25);
        fixture.SaveDump(null,"A Chegada",DumpKind.Filme,"Exemplo · longa",116);
        fixture.SaveDump(null,"Ruptura",DumpKind.Serie,"Exemplo · por episódio",50);
        fixture.SaveNote(today,"Anotar as ideias da aula antes de sair para caminhar.");
        var app=new App(); app.InitializeComponent();
        var exit=1;
        app.Startup+=(_,_)=>app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
            if(app.MainWindow is not MainWindow window) { File.WriteAllText(Path.Combine(root,"qa-erro.txt"),"Janela principal não abriu."); app.Shutdown(1); return; }
            try{
                window.Width=1250; window.Height=850;
                var content=(FrameworkElement)window.Content;
                window.UpdateLayout();
                void TourClick(MainWindow owner,string name)
                {
                    var b=(Button)owner.FindName(name);
                    if(!b.IsVisible||!b.IsEnabled)throw new Exception("Tutorial: controle não disponível "+name);
                    b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));owner.UpdateLayout();
                }
                bool TourOpen(MainWindow owner)=>((Grid)owner.FindName("TourLayer")).IsVisible;
                if(!TourOpen(window) || ((Button)window.FindName("StudiesNav")).IsHitTestVisible) throw new Exception("Tutorial não abriu isolado.");
                TourClick(window,"TourSkip");
                if(TourOpen(window))throw new Exception("Não pulou o tutorial.");
                TourClick(window,"SettingsNav");TourClick(window,"ReplayTour");
                TourClick(window,"TourNext");TourClick(window,"TourBack");
                if(((ProgressBar)window.FindName("TourProgress")).Value!=1)throw new Exception("Voltar não funcionou.");
                TourClick(window,"TourSkip");TourClick(window,"DashboardNav");
                if(((ScrollViewer)window.FindName("DashboardScroll")).Visibility!=Visibility.Visible)
                    throw new InvalidOperationException("Dashboard não abre como tela inicial.");
                Save(content,Path.Combine(root,"LifeOS-Dashboard.png"));
                window.Width=880; window.Height=620; window.UpdateLayout();
                Save(content,Path.Combine(root,"LifeOS-Compacto.png"));
                window.Width=1250; window.Height=850; window.UpdateLayout();
                void Click(string name) {
                    var button=(Button)window.FindName(name);
                    if(!button.IsVisible || !button.IsEnabled) throw new InvalidOperationException("Ação indisponível: "+name);
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); window.UpdateLayout();
                }
                var tree=(LivingTree)window.FindName("BackdropTree");
                foreach(string page in new[]{"Dashboard","Week","Diary","History","Garden","Studies","Rhythm","Dump","Review","Data","Settings"})
                {
                    Click(page+"Nav");
                    if(!tree.IsVisible || tree.OpacityMask==null || tree.IsHitTestVisible || tree.ActualWidth<500 || Descendants<LivingTree>(content).Count()!=1)
                        throw new Exception("Fundo compartilhado ausente ou duplicado: "+page);
                }
                var showTree=(CheckBox)window.FindName("ShowTree");
                foreach(bool visible in new[]{false,true})
                {
                    showTree.IsChecked=visible;showTree.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.UpdateLayout();
                    if(tree.IsVisible!=visible)throw new Exception("Preferência de fundo ignorada.");
                }
                Click("DashboardNav");
                var quick=(TextBox)window.FindName("QuickTitle");
                var noteToday=(TextBox)window.FindName("QuickNote");
                var diary=(TextBox)window.FindName("NoteText");
                Click("SettingsNav");
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                    var dialog=Application.Current.Windows.OfType<Window>().Single(w=>w.Owner==window);
                    var data=(StackPanel)dialog.Content;
                    data.Children.OfType<TextBox>().Single().Text="Manhã";
                    data.Children.OfType<ComboBox>().Last().SelectedIndex=1;
                    data.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }));
                Click("NewTheme");
                if(((TextBlock)window.FindName("ThemeTitle")).Text!="Manhã")throw new Exception("Tema não aplicado.");
                Save(content,Path.Combine(root,"LifeOS-Configuracoes.png"));
                Click("GardenNav");
                var beds=(StackPanel)window.FindName("GardenBeds");
                var gardenFilters=(WrapPanel)window.FindName("GardenFilters");
                gardenFilters.Children.OfType<Button>().Single(x=>(string)x.Content=="Estudos")
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var coursePanel=(StackPanel)beds.Children.OfType<Border>().Single().Child;
                var cards=coursePanel.Children.OfType<WrapPanel>().Single();
                if(cards.Children.Count!=3) throw new InvalidOperationException("Filtro não mostrou as três matérias.");
                var portuguese=cards.Children.OfType<Button>().Single(x=>System.Windows.Automation.AutomationProperties.GetName(x).StartsWith("Português,",StringComparison.Ordinal));
                window.UpdateLayout();
                if(!HasLabel(portuguese,"Português")) throw new InvalidOperationException("O botão não renderizou o cartão botânico.");
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                    var dialog=Application.Current.Windows.OfType<Window>().Single(w=>w.Owner==window);
                    var data=(StackPanel)dialog.Content;
                    data.Children.OfType<WrapPanel>().First().Children.OfType<Button>().First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    data.Children.OfType<TextBox>().Single().Text="10";
                    data.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }));
                portuguese.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(new Journal(fixture.DatabasePath).Garden().Single(p=>p.Id==plant.Id).Stage!=4)
                    throw new InvalidOperationException("Progresso não chegou a floração persistida.");
                var bloomed=(CheckBox)window.FindName("ShowBloomed");
                bloomed.IsChecked=true;
                if(((StackPanel)((Border)beds.Children.OfType<Border>().Single()).Child).Children.OfType<WrapPanel>().Single().Children.Count!=3)
                    throw new InvalidOperationException("Filtro de floração não trouxe a planta concluída.");
                window.UpdateLayout(); Save(content,Path.Combine(root,"LifeOS-Jardim.png"));
                var radar=(Viewbox)window.FindName("PillarRadar");
                if (radar.Child is not Canvas graph || graph.Children.OfType<System.Windows.Shapes.Polygon>().Single().Points.Count!=8)
                    throw new InvalidOperationException("O radar não ligou todos os oito pilares com notas.");
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                    var dialog=Application.Current.Windows.OfType<Window>().Single(w=>w.Owner==window);
                    var form=(StackPanel)dialog.Content;
                    var rows=(StackPanel)form.Children.OfType<ScrollViewer>().Single().Content;
                    rows.Children.OfType<DockPanel>().SelectMany(d=>d.Children.OfType<TextBox>())
                        .Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Nota de Lazer").Text="10";
                    form.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }));
                ((Button)window.FindName("RatePillars")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(new Journal(fixture.DatabasePath).PillarRatings()["Lazer"]!=10)
                    throw new InvalidOperationException("Avaliação não persistiu.");
                window.UpdateLayout(); Save(content,Path.Combine(root,"LifeOS-Radar.png"));
                ((Button)window.FindName("DumpNav")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ((TextBox)window.FindName("DumpTitle")).Text="Memórias do amanhã";
                var kind=(ComboBox)window.FindName("DumpKindInput");
                window.UpdateLayout();
                kind.Focus();
                kind.IsDropDownOpen=true;
                window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
                window.UpdateLayout();
                if(!kind.IsDropDownOpen || kind.ItemContainerGenerator.ContainerFromIndex(2) is not ComboBoxItem {IsVisible:true})
                    throw new Exception($"Seletor da Estante: aberto={kind.IsDropDownOpen}, visível={kind.IsVisible}, item={kind.ItemContainerGenerator.ContainerFromIndex(2)}, contêiner={kind.ItemContainerGenerator.Status}, popup={((System.Windows.Controls.Primitives.Popup?)kind.Template.FindName("PART_Popup",kind))?.IsOpen}");
                kind.SelectedIndex=2; kind.IsDropDownOpen=false;
                ((TextBox)window.FindName("DumpMinutes")).Text="47";
                ((Button)window.FindName("DumpSave")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ((ComboBox)window.FindName("DumpFilterKind")).SelectedIndex=3;
                ((TextBox)window.FindName("DumpQuery")).Text="memorias";
                var dump=(ListBox)window.FindName("DumpList");
                if(dump.Items.Count!=1 || dump.Items[0] is not DumpItem entry || entry.Minutes!=47)
                    throw new InvalidOperationException("Cadastro e filtros do Dump falharam.");
                dump.SelectedIndex=0;
                ((Button)window.FindName("DumpStart")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(new Journal(fixture.DatabasePath).Dump().Single(i=>i.Id==entry.Id).State!=DumpState.EmAndamento)
                    throw new InvalidOperationException("Situação não persistiu.");
                ((ComboBox)window.FindName("DumpFilterKind")).SelectedIndex=0;
                ((TextBox)window.FindName("DumpQuery")).Text="";
                window.UpdateLayout(); Save(content,Path.Combine(root,"LifeOS-Dump.png"));
                Click("DashboardNav");
                window.UpdateLayout(); Save(content,Path.Combine(root,"LifeOS-Hoje.png"));
                window.Width=960; window.Height=690; window.UpdateLayout(); Save(content,Path.Combine(root,"LifeOS-Hoje-960.png"));
                Click("FilterAreas");
                var options=((Button)window.FindName("FilterAreas")).ContextMenu!;
                options.Items.OfType<MenuItem>().Single(x=>(string)x.Header=="Estudos").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                options.IsOpen=false; window.UpdateLayout();
                var agenda=(ItemsControl)window.FindName("Agenda");
                if(agenda.Items.Count!=1 || ((JournalTask)agenda.Items[0]).Area!="Estudos") throw new InvalidOperationException("Filtro não mostrou unicamente a aula.");
                ((Button)window.FindName("CompleteNext")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(!fixture.Tasks(today,"done").Any(t=>t.Title=="Aula de Português")) throw new InvalidOperationException("Ação do destaque não concluiu a aula.");
                void EditTask(Action<TaskEditorWindow> fill)
                {
                    window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(() => {
                        var editor=Application.Current.Windows.OfType<TaskEditorWindow>().Single(w=>w.Owner==window);
                        fill(editor);
                        editor.UpdateLayout();
                        if(!File.Exists(Path.Combine(root,"LifeOS-Editor.png"))) Save((FrameworkElement)editor.Content,Path.Combine(root,"LifeOS-Editor.png"));
                        ((Button)editor.FindName("Save")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        if(editor.IsVisible) throw new Exception("Falha no editor: "+((TextBlock)editor.FindName("Validation")).Text);
                    }));
                }
                EditTask(editor => {
                    ((TextBox)editor.FindName("TaskTitle")).Text="Aula vinculada Conhecimentos Bancários";
                    var taskPlant=(ComboBox)editor.FindName("TaskPlant");
                    taskPlant.SelectedItem=taskPlant.Items.Cast<object>().Single(item=>item.ToString()!.Contains("Conhecimentos Bancários",StringComparison.Ordinal));
                });
                Click("NewTaskButton");
                if(!agenda.Items.OfType<JournalTask>().Any(t=>t.Title=="Aula vinculada Conhecimentos Bancários" && t.PlantLabel=="Conhecimentos Bancários"))
                    throw new InvalidOperationException("Tarefa vinculada não exibiu a planta na agenda.");
                ((Button)window.FindName("CompleteNext")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(new Journal(fixture.DatabasePath).Garden().Single(p=>p.Subject=="Conhecimentos Bancários").Completed!=5)
                    throw new InvalidOperationException("Concluir tarefa vinculada não avançou a planta de 4 para 5.");
                ((Button)window.FindName("ReviewNav")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var nextMonday=Journal.NextReviewWeekStart(today);
                int beforeReviewCount=new Journal(fixture.DatabasePath).Tasks(nextMonday,"agenda").Count;
                ((Button)window.FindName("GenerateReviewButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                if(new Journal(fixture.DatabasePath).Tasks(nextMonday,"agenda").Count!=beforeReviewCount)
                    throw new InvalidOperationException("Gerar revisão na UI alterou a agenda sem aceite.");
                var leisurePanel=(StackPanel)window.FindName("ReviewLeisurePanel");
                if(!HasTextContaining(leisurePanel,"O Hobbit") || !HasTextContaining(leisurePanel,"A Chegada") || !HasTextContaining(leisurePanel,"Memórias do amanhã"))
                    throw new InvalidOperationException("Revisão não exibiu sugestões de lazer do Dump.");
                Save(content,Path.Combine(root,"LifeOS-Revisao.png"));
                ((Button)window.FindName("SelectAllReviewBlocks")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                    var dialog=Application.Current.Windows.OfType<Window>().Single(w=>w.Owner==window);
                    var form=(StackPanel)dialog.Content;
                    form.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }));
                ((Button)window.FindName("ApplyReviewButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var savedReview=new Journal(fixture.DatabasePath).GetWeeklyReview(nextMonday) ?? throw new InvalidOperationException("Revisão não persistiu.");
                if(savedReview.Blocks.Count==0 || !savedReview.Blocks.All(b=>b.AppliedTaskId is not null))
                    throw new InvalidOperationException("Blocos aceitos não foram aplicados na agenda.");
                if(((Button)window.FindName("ApplyReviewButton")).IsEnabled)
                    throw new InvalidOperationException("Botão Aplicar continuou ativo após aplicar todos os blocos.");
                window.Width=1250; window.Height=940; window.UpdateLayout();
                Click("WeekNav");
                Save(content,Path.Combine(root,"LifeOS-Calendario.png"));
                var firstCell=((UniformGrid)window.FindName("CalendarCells")).Children.OfType<Button>().First(x=>(DateOnly)x.Tag==today.AddDays(1));
                firstCell.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.UpdateLayout();
                var fieldDay=(TextBox)window.FindName("DateTask");
                fieldDay.Text="14:35 Leitura de exemplo";
                var addDaily=Descendants<Button>((Grid)window.FindName("DatePage")).Single(x=>AutomationProperties.GetName(x)=="Adicionar neste dia");
                addDaily.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ((TextBox)window.FindName("DateNote")).Text="Planejar a leitura e a caminhada.";
                window.UpdateLayout();Save(content,Path.Combine(root,"LifeOS-Data.png"));
                Click("MonthViewButton");
                if(!fixture.Note(today.AddDays(1)).Contains("leitura")||!fixture.Tasks(today.AddDays(1),"agenda").Any(x=>x.Time=="14:35"))throw new Exception("Calendário não gravou na data correta.");
                fixture.SaveNote(today.AddDays(1),"");
                window.Height=850; window.UpdateLayout();
                Click("CalendarToday");Click("WeekViewButton");
                ((Button)window.FindName("NextWeekButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                if(((StackPanel)window.FindName("DashboardWeekList")).Children.Count!=7 || !HasTextContaining((StackPanel)window.FindName("DashboardWeekList"),savedReview.Blocks.First().Title))
                    throw new InvalidOperationException("Agenda da próxima semana não exibiu blocos aplicados pela revisão.");
                Save(content,Path.Combine(root,"LifeOS-Dashboard-Semana.png"));
                var syntheticCourse=Path.Combine(root,"Banco do Brasil (pasta fictícia)");
                Directory.CreateDirectory(Path.Combine(syntheticCourse,"Português"));
                Directory.CreateDirectory(Path.Combine(syntheticCourse,"Informática"));
                File.WriteAllText(Path.Combine(syntheticCourse,"Português","Aula 01 - Interpretação.pdf"),"%PDF-1.4\n1 0 obj << /Type /Pages /Count 32 >> endobj\n%%EOF",System.Text.Encoding.Latin1);
                File.WriteAllText(Path.Combine(syntheticCourse,"Português","Aula 02 - Crase.pdf"),"%PDF-1.4\n1 0 obj << /Type /Pages /Count 24 >> endobj\n%%EOF",System.Text.Encoding.Latin1);
                File.WriteAllText(Path.Combine(syntheticCourse,"Informática","Aula 01 - Redes.pdf"),"%PDF-1.4\n1 0 obj << /Type /Pages /Count 28 >> endobj\n%%EOF",System.Text.Encoding.Latin1);
                var studyRes=fixture.ImportStudyFolder(syntheticCourse,null,"Estudos",true,today);
                if(studyRes.SubjectsAdded!=2 || studyRes.PdfsAdded!=3 || studyRes.PlantsCreated!=2)
                    throw new InvalidOperationException("Importação sintética de pasta de estudos falhou no UiPreview.");
                ((Button)window.FindName("StudiesNav")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                Click("LibraryTab");
                if(((StackPanel)window.FindName("StudiesPdfsPanel")).Children.Count==0)
                    throw new InvalidOperationException("Tela Estudos não listou os PDFs da matéria.");
                Click("LearnTab");
                void FinishSession(bool cancel=false,string[]? values=null){
                    window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                        var dlg=Application.Current.Windows.OfType<Window>().Single(w=>w.Owner==window);
                        var fields=(StackPanel)dlg.Content;
                        if(values!=null){
                            var inputs=fields.Children.OfType<TextBox>().ToArray();
                            for(int j=0;j<3;j++)inputs[j].Text=values[j];
                        }
                        var buttons=fields.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().ToList();
                        buttons[cancel?1:0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }));
                    Click("PomodoroFinish");
                }
                FinishSession(true);
                // Não dar crédito por tempo que não passou, nem somar as pausas.
                var seconds=window.GetType().GetField("pomodoroElapsedSeconds",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;
                var baseline=fixture.StudyMinutesInRange(today,today);
                if(baseline!=0) throw new Exception("O relógio inativo deu crédito fictício.");
                seconds.SetValue(window,125); FinishSession();
                if(fixture.StudyMinutesInRange(today,today)!=2) throw new Exception("Tempo de foco incorreto.");
                var pause=Descendants<Button>(content).First(x=>x.IsVisible && x.Tag as string=="5" && x.Content as string=="Pausa 5");
                pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                seconds.SetValue(window,300); Click("PomodoroFinish");
                if(fixture.StudyMinutesInRange(today,today)!=2) throw new Exception("A pausa virou foco.");

                var integrated=Path.Combine(root,"Trilha de teste");
                Directory.CreateDirectory(integrated);
                var docs=new List<TrackEntry>();
                string[] titles=["Compreensão e interpretação de textos","Números inteiros","Sistema financeiro","Estrutura do texto","Ortografia","Razão e proporção","Moedas","Gêneros textuais","Funções","Redes"];
                string[] topics=["Língua Portuguesa","Matemática e lógica","Bancos","Redação"];
                for(int i=0;i<titles.Length;i++){
                    string local=$"ficticio_{i}.pdf";
                    var bytes=System.Text.Encoding.ASCII.GetBytes($"%PDF-1.4\n1 0 obj << /Type /Pages /Count {92+i} >> endobj\n%%EOF");
                    File.WriteAllBytes(Path.Combine(root,local),bytes);
                    List<TrackOrigin> sources=[new("Curso Azul","Módulo",local)];
                    if(i<8){
                        File.WriteAllBytes(Path.Combine(root,"copia_"+local),bytes);
                        sources.Add(new("Curso Verde","Módulo","copia_"+local));
                    }
                    docs.Add(new(titles[i],topics[i%4],i%4,i+1,i<8?1:3,92+i,Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)),false,sources));
                }
                var startDate=Journal.NextNonSunday(today.AddDays(10));
                var manifest=new TrackManifest("Trilha de exemplo",startDate,"06:00","Material fictício para validação.",docs);
                File.WriteAllText(Path.Combine(integrated,"LifeOS.trilha.json"),System.Text.Json.JsonSerializer.Serialize(manifest));
                var track=fixture.ImportStudyFolder(integrated,null,"Estudos",true,today);
                Click("DashboardNav"); Click("StudyShortcut");
                window.Width=1250; window.Height=850; window.UpdateLayout();
                var blocks=(StackPanel)window.FindName("PlanBlocks");
                if(blocks.Children.Count!=3) throw new Exception("Prévia inicial sem três blocos.");
                Save(content,Path.Combine(root,"LifeOS-Estudos.png"));
                var clock=typeof(MainWindow).GetMethod("UpdateClock",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!;
                clock.Invoke(window,[startDate]); window.UpdateLayout();
                void MarkFirstBlock()
                {
                    var row=(DockPanel)blocks.Children[0];
                    ((Button)row.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); window.UpdateLayout();
                }
                MarkFirstBlock();
                if(fixture.CheckedBlocks(track.CollectionId,startDate).Count!=1 || fixture.StudyMinutesInRange(startDate,startDate)!=0 ||
                   fixture.Readings(track.CollectionId)[0].Pdf.Completed)throw new Exception("Bloco atribuiu minutos ou conclusão de PDF.");
                Save(content,Path.Combine(root,"LifeOS-Blocos.png"));
                MarkFirstBlock();
                if(fixture.CheckedBlocks(track.CollectionId,startDate).Count!=0)throw new Exception("Não desmarcou bloco.");
                clock.Invoke(window,[today]); window.UpdateLayout();
                void StudyDialog(string command,params string[] values)
                {
                    var button=Descendants<Button>((WrapPanel)window.FindName("FocusActions")).Single(b=>b.Content as string==command);
                    window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                        var dialog=Application.Current.Windows.OfType<Window>().Single(w=>w.Owner==window);
                        var form=(StackPanel)dialog.Content;
                        var boxes=form.Children.OfType<TextBox>().ToArray();
                        for(int ix=0;ix<values.Length;ix++) boxes[ix].Text=values[ix];
                        form.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }));
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                StudyDialog("Páginas","9");
                StudyDialog("Questões","10","8","Rever o conceito");
                var inspected=fixture.Readings(track.CollectionId)[0];
                if(inspected.Pdf.PagesRead!=9 || inspected.Hits!=8 || inspected.Next!=Journal.NextNonSunday(today.AddDays(1)))
                    throw new Exception("Formulários de leitura e prática não persistiram.");
                Click("TrackNext"); Click("TrackReset");
                ((Button)blocks.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(!((TextBlock)window.FindName("PomodoroTargetLabel")).Text.Contains(titles[1])) throw new Exception("O foco não mudou.");
                Click("LibraryTab"); Click("NextPdfs");
                var pdfPanel=(StackPanel)window.FindName("StudiesPdfsPanel");
                if(pdfPanel.Children.Count!=2) throw new Exception("Paginação não funcionou.");
                var query=(TextBox)window.FindName("StudyQuery");query.Text="numeros";
                if(pdfPanel.Children.Count!=1) throw new Exception("Busca sem acento não corresponde.");
                query.Text="";
                var course=(ComboBox)window.FindName("CoursePicker");
                course.SelectedIndex=2;
                if(((Button)window.FindName("NextPdfs")).IsEnabled) throw new Exception("Filtro de curso sem efeito.");
                var key=fixture.Readings(track.CollectionId).First().Pdf.Id;
                fixture.UpdatePdfPages(key,12,92,today.AddDays(-3));
                fixture.Practice(key,today.AddDays(-3),10,8,"Revisitar conectivos.");
                Click("StudiesNav"); Click("LibraryTab");
                var status=(ComboBox)window.FindName("StatusPicker");
                foreach(var n in new[]{2,4,5,6,8}){
                    status.SelectedIndex=n;
                    if(pdfPanel.Children.Count!=1) throw new Exception($"Filtro {n} incorreto.");
                }
                window.Width=880; window.Height=690; window.UpdateLayout();
                Save(content,Path.Combine(root,"LifeOS-Estudos-compacto.png"));
                window.Width=1250; window.Height=850; window.UpdateLayout();
                Click("RecapTab");
                if(((StackPanel)window.FindName("SpacedReviewsPanel")).Children.Count<1) throw new Exception("Fila de revisões não abriu.");
                Save(content,Path.Combine(root,"LifeOS-Revisoes.png"));
                var reviewFocus=Descendants<Button>((StackPanel)window.FindName("SpacedReviewsPanel")).First(b=>b.Content as string=="Focar 15 min");
                reviewFocus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                if(((TextBlock)window.FindName("PomodoroClock")).Text!="15:00")throw new Exception("Revisão não selecionou 15 minutos.");
                var materials=fixture.Readings(track.CollectionId).ToList();
                for(int n=1;n<materials.Count;n++)
                {
                    var pdf=materials[n].Pdf;
                    fixture.UpdatePdfPages(pdf.Id,(n*17)%84+1,pdf.TotalPages,today.AddDays(-8),0,true);
                    fixture.Practice(pdf.Id,today.AddDays(-4),20,10+n,"");
                }
                for(int i=1;i<=20;i++)
                {
                    var date=today.AddDays(-i);
                    fixture.SetMood(date,1+(i*13)%5,today);
                    if(date.DayOfWeek==DayOfWeek.Sunday||i==9||i==14)continue;
                    var pdf=materials[i%4].Pdf;
                    fixture.LogStudySession(pdf.Id,pdf.SubjectId,date,30+(i*29)%121);
                }
                Click("RhythmNav");
                var moodOptions=(UniformGrid)window.FindName("MoodOptions");
                ((Button)moodOptions.Children[3]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(fixture.ReadRhythm().Moods[today]!=4)throw new Exception("Humor não persistiu.");
                Click("ClearMood");
                if(fixture.ReadRhythm().Moods.ContainsKey(today))throw new Exception("Humor não foi apagado.");
                ((Button)moodOptions.Children[4]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                    var dlg=Application.Current.Windows.OfType<Window>().Single(w=>w.Owner==window);
                    var form=(StackPanel)dlg.Content;
                    form.Children.OfType<ComboBox>().Single().SelectedIndex=1;
                    form.Children.OfType<TextBox>().Single().Text="96";
                    form.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }));
                Click("AddFocus");
                if(fixture.StudyMinutesInRange(today,today)!=98)throw new Exception("Tempo manual não foi somado.");
                Click("PrevMonth");Click("ThisMonth"); Click("MoodMap");
                ((Border)window.FindName("NoticePanel")).Visibility=Visibility.Collapsed;
                Save(content,Path.Combine(root,"LifeOS-Humor.png"));
                Click("YearToggle");
                var yearGrid=(UniformGrid)window.FindName("YearPixels");
                var yearButtons=yearGrid.Children.OfType<Button>().ToList();
                if(yearButtons.Count!=Journal.DaysInYear(today.Year) || !((UniformGrid)window.FindName("MoodOptions")).IsVisible)throw new Exception("Ano em pixels incompleto ou obstruiu os emojis.");
                var dayPixel=yearButtons.Single(b=>Equals(b.Tag,today));
                ((Button)((UniformGrid)window.FindName("PixelChoices")).Children[5]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                if(fixture.ReadRhythm().MoodText(today)!="Motivação")throw new Exception("Emoção não registrada.");
                Save(content,Path.Combine(root,"LifeOS-Pixels.png"));
                ((Button)moodOptions.Children[4]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(fixture.ReadRhythm().Details.ContainsKey(today))throw new Exception("Emoji não atualizou pixel.");
                Click("PrevYear");Click("YearToday");Click("YearToggle");
                Click("StudyMap");
                Save(content,Path.Combine(root,"LifeOS-Trackers.png"));
                window.Width=880; window.Height=690;window.UpdateLayout();
                Save(content,Path.Combine(root,"LifeOS-Trackers-compacto.png"));
                window.Width=1250;window.Height=850;window.UpdateLayout();
                Click("GoSubjectCharts");
                var metric=(ComboBox)window.FindName("ChartMetric");
                var charts=(StackPanel)window.FindName("SubjectBars");
                foreach(int k in new[]{1,0,3,4,2}){
                    metric.SelectedIndex=k;window.UpdateLayout();
                    if(charts.Children.Count!=4) throw new Exception("Gráfico ignorou matéria.");
                }
                Save(content,Path.Combine(root,"LifeOS-Materias.png"));
                ((Button)charts.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.UpdateLayout();
                if(!((StackPanel)window.FindName("LibraryView")).IsVisible || ((ComboBox)window.FindName("SubjectPicker")).SelectedIndex<=0)
                    throw new Exception("Gráfico não abriu a matéria.");
                Click("LearnTab");window.UpdateLayout();
                Click("AssistantNav");
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                    var dlg=Application.Current.Windows.OfType<Window>().Single(w=>w.Owner==window);
                    var panel=(StackPanel)dlg.Content;
                    panel.Children.OfType<TextBox>().First().Text="Clube de leitura";
                    panel.Children.OfType<DatePicker>().First().SelectedDate=DateTime.Today.AddDays(3);
                    panel.Children.OfType<TextBox>().Last().Text="Escolher os capítulos para o encontro";
                    panel.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }));
                Click("AddProject");
                var projectsOpt=(CheckBox)window.FindName("IncludeProjects");projectsOpt.IsChecked=true;
                Click("PrepareAi");
                var preview=(TextBox)window.FindName("AiPreview");
                if(!preview.Text.Contains("Clube de leitura")||preview.Text.Contains("Diário ("))throw new Exception("Filtro de dados de IA falhou.");
                Save(content,Path.Combine(root,"LifeOS-Assistente.png"));
                Click("ConfigureAi");
                var provider=(ListBox)window.FindName("AiProvider");
                var aiPassword=(PasswordBox)window.FindName("AiKey");
                var model=(TextBox)window.FindName("AiModel");
                if(!Equals(provider.SelectedItem,Assistant.ResolveProvider("ollama")) || provider.Items.Count!=6)
                    throw new Exception("Padrão offline ou lista de provedores inválida.");
                foreach(var option in Assistant.Providers)
                {
                    provider.SelectedItem=option;window.UpdateLayout();
                    if(aiPassword.Password.Length!=0 || model.Text!=option.Model || aiPassword.IsVisible==option.Local ||
                       !((TextBlock)window.FindName("ProviderHint")).Text.Contains(option.Notice))
                        throw new Exception("Falha de seleção ou chave compartilhada: "+option.Name);
                    if(!option.Local)aiPassword.Password=Guid.NewGuid().ToString("N");
                }
                provider.SelectedItem=Assistant.ResolveProvider("google");window.UpdateLayout();
                if(preview.Text!="")throw new Exception("Prévia não descartada ao mudar provedor.");
                Save(content,Path.Combine(root,"LifeOS-Provedor.png"));
                Click("AssistantNav");
                if(((CheckBox)window.FindName("IncludeDiary")).IsEnabled || ((CheckBox)window.FindName("IncludeMood")).IsEnabled)
                    throw new Exception("Dados pessoais habilitados para Google.");
                Click("ConfigureAi");provider.SelectedItem=Assistant.ResolveProvider("openai");
                Click("ValidateKey");
                if(!((TextBlock)window.FindName("ConnectionStatus")).Text.Contains("Informe a chave"))
                    throw new Exception("OpenAI sem chave não bloqueada.");
                provider.SelectedItem=Assistant.ResolveProvider("ollama");
                Click("DashboardNav");
                if(!((TextBlock)window.FindName("NextDeadline")).Text.Contains("Clube de leitura"))throw new Exception("Prazo não exibido em Hoje.");
                Click("WeekNav"); Click("MonthViewButton"); Click("CalendarToday");
                var dayDue=((UniformGrid)window.FindName("CalendarCells")).Children.OfType<Button>().FirstOrDefault(b=>Equals(b.Tag,today.AddDays(3)));
                if(dayDue!=null){
                    dayDue.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.UpdateLayout();
                    if(((StackPanel)window.FindName("DateProjects")).Children.Count!=1)throw new Exception("Prazo não chegou à data.");
                }
                Click("DashboardNav");Click("StartNow");
                if(!((TextBlock)window.FindName("PomodoroClock")).Text.StartsWith("15:"))throw new Exception("Atalho não iniciou 15 min.");
                Click("PomodoroStartPause");
                var lowEnergy=(CheckBox)window.FindName("LowMode");
                lowEnergy.IsChecked=true;lowEnergy.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                // Acelerar apenas o tempo decorrido. O último tick, o modal e a gravação são reais.
                var remaining=window.GetType().GetField("pomodoroRemainingSeconds",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;
                remaining.SetValue(window,1);seconds.SetValue(window,899);
                var frame=new DispatcherFrame();
                var watch=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
                int ticks=0; bool recorded=false;
                watch.Tick+=(_,_)=>{
                    var dlg=Application.Current.Windows.OfType<Window>().FirstOrDefault(w=>w.Owner==window && w.Title=="Registrar estudo ativo");
                    if(dlg==null && ++ticks<100)return;
                    watch.Stop();frame.Continue=false;
                    if(dlg==null)return;
                    var container=(StackPanel)dlg.Content;
                    var inputs=container.Children.OfType<TextBox>().ToArray();
                    inputs[0].Text="1";inputs[1].Text="12 / 15";inputs[2].Text="Rever o sinal.";
                    dlg.UpdateLayout();Save(container,Path.Combine(root,"LifeOS-Registro.png"));
                    container.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    recorded=inputs.Length==3 && !dlg.IsVisible;
                    if(dlg.IsVisible)dlg.Close();
                };
                watch.Start();Click("PomodoroStartPause");Dispatcher.PushFrame(frame);
                if(!recorded)throw new Exception("Fim do timer não abriu/salvou o registro ativo.");
                window.UpdateLayout();
                if(!fixture.LowEnergy(today)||!fixture.ActiveNotes().ContainsValue("Rever o sinal."))throw new Exception("Sessão rápida não persistiu.");
                Save(content,Path.Combine(root,"LifeOS-Foco.png"));
                Click("DashboardNav");
                // Testar os controles do painel sem acessar atividade ou arquivos do usuário.
                void Enter(TextBox text)
                {
                    text.Focus();
                    text.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(text),0,Key.Enter){RoutedEvent=Keyboard.KeyDownEvent});
                    window.UpdateLayout();
                }
                Button RowAction(string name) => Descendants<Button>(content)
                    .Single(b=>b.IsVisible && AutomationProperties.GetName(b)==name);
                quick.Text="25:10 Não deve entrar"; Enter(quick);
                if(!((TextBlock)window.FindName("QuickError")).IsVisible || fixture.Tasks(today,"agenda").Any(t=>t.Title.Contains("Não deve"))) throw new Exception("Horário inválido foi aceito.");
                quick.Text="9:15 Conferir capítulo"; Enter(quick);
                var created=fixture.Tasks(today,"agenda").Single(t=>t.Title=="Conferir capítulo");
                if(created.Time!="09:15" || created.Area!="Pessoal" || quick.Text!="") throw new Exception("Captura com horário falhou.");
                var menuTrigger=RowAction("Mais ações para Conferir capítulo");
                menuTrigger.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var menu=menuTrigger.ContextMenu!;
                EditTask(editor => {
                    ((TextBox)editor.FindName("TaskTitle")).Text="Conferir edição";
                    ((TextBox)editor.FindName("TaskTime")).Text="10:20";
                    ((Button)editor.FindName("SetTomorrow")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                });
                var edit=menu.Items.OfType<MenuItem>().Single(i=>(string)i.Header=="Editar tarefa");
                menu.IsOpen=false;
                edit.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); window.UpdateLayout();
                var moved=fixture.Tasks(today.AddDays(1),"agenda").Single(t=>t.Id==created.Id);
                if(moved.OriginalDate!=today || moved.Title!="Conferir edição" || moved.Time!="10:20") throw new Exception("Edição e reagendamento falharam.");
                quick.Text="Linha direta"; Click("QuickSave");
                RowAction("Concluir Linha direta").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); window.UpdateLayout();
                if(!fixture.Tasks(today,"done").Any(t=>t.Title=="Linha direta")) throw new Exception("Conclusão direta falhou.");
                var editButton=RowAction("Editar Revisar proposta do projeto");
                EditTask(editor => ((TextBox)editor.FindName("TaskTitle")).Text="Revisar uma proposta");
                editButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                if(!fixture.Tasks(today,"agenda").Any(t=>t.Title=="Revisar uma proposta")) throw new Exception("Edição direta do título falhou.");
                var oldPending=fixture.Tasks(today,"pending").Single();
                RowAction("Fazer hoje: Separar documentos").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); window.UpdateLayout();
                if(fixture.Tasks(today,"agenda").Single(t=>t.Id==oldPending.Id).OriginalDate!=today.AddDays(-1) || fixture.Tasks(today,"pending").Count!=0) throw new Exception("Pendência duplicada ou origem perdida.");
                for (int i=1;i<=4;i++) fixture.AddTask($"Pendência {i}","Estudos",today.AddDays(-i),null,today);
                Click("DashboardNav");
                var pending=(ItemsControl)window.FindName("Pending");
                if(pending.Items.Count!=3) throw new Exception("Recorte de pendências incorreto.");
                ((CheckBox)window.FindName("ShowAll")).IsChecked=true;
                if(pending.Items.Count!=4) throw new Exception("Ver todas não mostra as quatro pendências.");
                noteToday.Text="Guardar uma ideia. Preparar a leitura antes do passeio.";
                Click("DiaryNav");
                if(diary.Text!=fixture.Note(today) || diary.Text!=noteToday.Text) throw new Exception("O diário não abriu o texto rápido.");
                diary.Select(0,17);
                EditTask(editor => {
                    if(((TextBox)editor.FindName("TaskTitle")).Text!="Guardar uma ideia") throw new Exception("Trecho do diário incorreto.");
                });
                Click("FromDiary");
                if(!fixture.Tasks(today,"agenda").Any(t=>t.Title=="Guardar uma ideia") || !fixture.Note(today).Contains("passeio")) throw new Exception("A conversão não preservou a nota original.");
                window.UpdateLayout(); Save(content,Path.Combine(root,"LifeOS-Diario.png"));
                ((DatePicker)window.FindName("NoteDate")).SelectedDate=DateTime.Today.AddDays(-2);
                diary.Text="Outra página"; Click("DashboardNav");
                if(fixture.Note(today.AddDays(-2))!="Outra página" || !noteToday.Text.Contains("passeio")) throw new Exception("Páginas do diário misturadas.");
                Click("HistoryNav");
                Save(content,Path.Combine(root,"LifeOS-Historico.png"));
                if(!HasTextContaining((ItemsControl)window.FindName("HistoryList"),"Conferir edição")) throw new Exception("Histórico sem tarefa editada.");
                Click("DashboardNav");
                noteToday.Text="Último registro do dia";
                int expected=fixture.Tasks(today,"agenda").Count+fixture.Tasks(today,"pending").Count;
                clock.Invoke(window,[today.AddDays(1)]); window.UpdateLayout();
                if(noteToday.Text!="" || fixture.Note(today)!="Último registro do dia" || pending.Items.Count!=expected || agenda.Items.Cast<JournalTask>().All(t=>t.Id!=created.Id)) throw new Exception("Falha na virada simulada da janela aberta.");
                clock.Invoke(window,[today]); window.UpdateLayout();
                if(noteToday.Text!="Último registro do dia") throw new Exception("A navegação de data perdeu a nota.");
                string? activeProfile=Environment.GetEnvironmentVariable("PLANO2027_TEST_PROFILE");
                Environment.SetEnvironmentVariable("LIFEOS_PROFILE",activeProfile);
                Environment.SetEnvironmentVariable("PLANO2027_TEST_PROFILE",Path.Combine(root,"vazio"));
                var empty=new MainWindow {Width=1080,Height=740};
                empty.Show(); empty.UpdateLayout();
                if(!TourOpen(empty))throw new Exception("Guia omitido no perfil novo.");
                Save((FrameworkElement)empty.Content,Path.Combine(root,"LifeOS-Tutorial.png"));
                empty.Width=880;empty.Height=570;empty.UpdateLayout();
                for(int step=1;step<=12;step++){
                    if(((ProgressBar)empty.FindName("TourProgress")).Value!=step)throw new Exception("Etapa incorreta.");
                    if(step==3)Save((FrameworkElement)empty.Content,Path.Combine(root,"LifeOS-Tutorial-compacto.png"));
                    var spotlight=(Button)empty.FindName("TourSpot");
                    var tip=(Border)empty.FindName("TourTip");
                    var hole=new Rect(Canvas.GetLeft(spotlight),Canvas.GetTop(spotlight),spotlight.ActualWidth,spotlight.ActualHeight);
                    var callout=new Rect(Canvas.GetLeft(tip),Canvas.GetTop(tip),tip.ActualWidth,tip.ActualHeight);
                    if(hole.Width<10 || hole.Height<10 || callout.IntersectsWith(hole))
                        throw new Exception($"Destaque inválido na etapa {step}: {hole} / {callout}");
                    if(step is 4 or 7 or 9 or 11)Save((FrameworkElement)empty.Content,Path.Combine(root,$"Tour-{step}.png"));
                    TourClick(empty,step%2==0?"TourNext":"TourSpot");
                }
                if(TourOpen(empty))throw new Exception("Tutorial permaneceu aberto.");
                empty.Width=1080;empty.Height=740;empty.UpdateLayout();
                if(((ItemsControl)empty.FindName("Agenda")).Items.Count!=0) throw new Exception("O perfil inicial não está vazio.");
                Save((FrameworkElement)empty.Content,Path.Combine(root,"LifeOS-Vazio.png"));
                if(((TextBox)empty.FindName("QuickNote")).Text!="" || ((ItemsControl)empty.FindName("Pending")).Items.Count!=0)throw new Exception("Notas ou pendências de outro perfil.");
                ((TextBox)empty.FindName("QuickNote")).Text="Registro de teste novo";
                empty.Close();
                var prefsPath=Path.Combine(root,"vazio","assistant.json");
                File.WriteAllText(prefsPath,"""{"Provider":4,"Model":"kimi-k3"}""");
                var again=new MainWindow();
                again.Show();again.UpdateLayout();
                if(TourOpen(again))throw new Exception("Guia reapareceu no mesmo perfil.");
                if(((TextBox)again.FindName("QuickNote")).Text!="Registro de teste novo")throw new Exception("Nota do novo perfil se perdeu.");
                if(!Equals(((ListBox)again.FindName("AiProvider")).SelectedItem,Assistant.ResolveProvider("opencode")))
                    throw new Exception("A preferência da versão 0.8.0 mudou de provedor.");
                again.Close();
                File.WriteAllText(prefsPath,"""{"Id":"openai","Model":"gpt-5.4-mini"}""");
                var restored=new MainWindow();
                restored.Show();restored.UpdateLayout();
                if(!Equals(((ListBox)restored.FindName("AiProvider")).SelectedItem,Assistant.ResolveProvider("openai")) ||
                    ((PasswordBox)restored.FindName("AiKey")).Password.Length!=0)
                    throw new Exception("Falha na leitura da preferência de IA por identificador.");
                restored.Close();
                Environment.SetEnvironmentVariable("LIFEOS_PROFILE",null);
                Environment.SetEnvironmentVariable("PLANO2027_TEST_PROFILE",activeProfile);
                noteToday.Text="QA: anotação fictícia.";
                window.Close();
                if(fixture.Note(today)!="QA: anotação fictícia.") throw new InvalidOperationException("Anotação não persistiu ao fechar.");
                if(fixture.Tasks(today,"pending").Count!=4) throw new InvalidOperationException("As pendências foram alteradas pelo filtro.");
                File.WriteAllText(Path.Combine(root,"qa-ok.txt"),"Entrada rápida por Enter, edição, reagendamento, conclusão direta, pendências, seleção do diário, histórico, virada simulada, perfil vazio, radar com oito eixos e nota 10 salva; Dump com cadastro, busca, filtro e situação salvos; vínculo aula→planta e revisão local validados; Jardim, Hoje e diário preservados.");
                exit=0;
            }catch(Exception e){File.WriteAllText(Path.Combine(root,"qa-erro.txt"),e.ToString());app.Shutdown(1);}
        }));
        app.Run();
        return exit;
    }
    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T:DependencyObject
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
        {
            var child=VisualTreeHelper.GetChild(parent,i);
            if(child is T candidate) yield return candidate;
            foreach(var item in Descendants<T>(child)) yield return item;
        }
    }
    private static bool HasLabel(DependencyObject node,string text)
    {
        if (node is TextBlock t && t.Text==text) return true;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
            if(HasLabel(VisualTreeHelper.GetChild(node,i),text)) return true;
        return false;
    }
    private static bool HasTextContaining(DependencyObject node,string fragment)
    {
        if (node is TextBlock t && t.Text.Contains(fragment,StringComparison.Ordinal)) return true;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
            if(HasTextContaining(VisualTreeHelper.GetChild(node,i),fragment)) return true;
        return false;
    }
    private static void Save(FrameworkElement view,string target)
    {
        var bmp=new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth),(int)Math.Ceiling(view.ActualHeight),96,96,PixelFormats.Pbgra32);
        bmp.Render(view);
        var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var file=File.Create(target); encoder.Save(file);
    }
}
