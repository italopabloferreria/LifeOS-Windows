using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Plano2027.Core;

namespace Plano2027.App;

public partial class MainWindow
{
    private static readonly Assistant AiClient=new(new HttpClient(new HttpClientHandler{
        AllowAutoRedirect=false,UseCookies=false,UseProxy=false
    }){Timeout=TimeSpan.FromSeconds(90),MaxResponseContentBufferSize=1024*1024});
    private AiOption Provider=>(AiOption)AiProvider.SelectedItem;
    private CancellationTokenSource? aiCancellation;
    private record Connection(string? Id=null,int? Provider=null,string? Model=null);
    private string AiPrefs=>Path.Combine(configDir,"assistant.json");

    private void InitAssistant()
    {
        AiInstructions.Text=Assistant.Instructions;
        AiProvider.ItemsSource=Assistant.Providers;
        Connection? prefs=null;
        try{
            if(File.Exists(AiPrefs))prefs=JsonSerializer.Deserialize<Connection>(File.ReadAllText(AiPrefs));
        }
        catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException){}
        AiProvider.SelectedItem=Assistant.ResolveProvider(prefs?.Id,prefs?.Provider);
    }
    private void Provider_Changed(object sender,SelectionChangedEventArgs e)
    {
        if(AiProvider.SelectedIndex<0)
        {
            // Ctrl+clique não deve deixar o assistente sem um destino definido.
            AiProvider.SelectedItem=e.RemovedItems.OfType<AiOption>().FirstOrDefault() ?? Assistant.ResolveProvider(null);
            return;
        }
        if(!string.IsNullOrWhiteSpace(AiModel.Text) && IsLoaded)AskText.Clear();
        AiKey.Clear();AiModel.Text=Provider.Model;
        ApiKeyPanel.Visibility=ForgetKey.Visibility=Provider.Local?Visibility.Collapsed:Visibility.Visible;
        GetKey.Content=Provider.Local?"Instalar Ollama  ↗":"Obter chave no provedor  ↗";
        ProviderHint.Text=Provider.Notice;
        ValidateKey.Content=Provider.Local?"Testar conexão":"Validar chave e modelo";
        ConnectionEdited(sender,e);
    }
    private void ConnectionEdited(object sender,RoutedEventArgs e)
    {
        if(ConnectionStatus==null)return;
        ConnectionStatus.Text="Conexão ainda não testada.";
        ClearPrivateContext();
    }
    private void ProviderPortal_Click(object sender,RoutedEventArgs e)=>Run(()=>
        Process.Start(new ProcessStartInfo(Provider.Portal){UseShellExecute=true}));
    private void ForgetKey_Click(object sender,RoutedEventArgs e)=>AiKey.Clear();
    private void ConfigureAi_Click(object sender,RoutedEventArgs e)
    {
        Settings_Click(sender,e);AiSettings.IsExpanded=true;SettingsScroll.ScrollToTop();
        AiProvider.Focus();
    }
    private void Assistant_Click(object sender,RoutedEventArgs e)=>Run(()=>{
        SaveNote();SetNavigation(AssistantNav);RenderProjects();
        AssistantScroll.ScrollToTop();
        var provider=Provider;
        AssistantProvider.Text=provider.Name+"   ·   "+provider.Plan+"   ·   "+AiModel.Text;
        bool privateData=AllowJournal;
        IncludeDiary.IsEnabled=IncludeMood.IsEnabled=privateData;
        SharingHint.Text=provider.Local?
            "Últimos 7 dias de estudos, humor ou diário. Use um modelo realmente local. Nada é enviado ao montar a prévia.":
            privateData?
            "Nuvem: apague informações pessoais e sigilosas antes de enviar. Diário e humor só entram se você os marcar. Prefira o Ollama local.":
            "Google AI Studio: diário e humor desativados. Não envie informações pessoais ou sensíveis. "+provider.Notice;
        SendQuestion.Content=provider.Local?"Consultar Ollama":"Confirmar envio…";
    });

    private void RenderProjects()
    {
        var projects=journal!.Projects();
        ProjectRows.Children.Clear(); ClosedRows.Children.Clear();
        var first=projects.FirstOrDefault(p=>!p.Done && p.Deadline.HasValue);
        string Due(DateOnly day)
        {
            int n=day.DayNumber-shownToday.DayNumber;
            return day.ToString("dd/MM/yyyy")+"   ·   "+(n switch{
                0=>"vence hoje",1=>"vence amanhã",<0=>$"prazo vencido há {-n} dia(s)",_=>$"faltam {n} dias"});
        }
        ProjectHint.Text=first?.Deadline is DateOnly deadline?$"{first.Name}   ·   {Due(deadline)}":"Cadastre um projeto com prazo e próxima ação. Funciona sem IA.";
        foreach(var item in projects)
        {
            var box=new StackPanel{Margin=new(11,7,11,8)};
            box.Children.Add(Label(item.Name,16,AccentHex,true,Zero));
            if(item.Deadline is {} date)box.Children.Add(Label(item.Done?"Concluído":Due(date),13,!item.Done&&date<=shownToday?"#9B482C":"#4B6451",false,new(0,3,0,0)));
            if(item.Next.Length>0)box.Children.Add(Label(item.Next,14,"#33483A",false,new(0,3,0,0)));
            (item.Done?ClosedRows:ProjectRows).Children.Add(Tile("Editar projeto: "+item.Name,box,()=>ProjectDialog(item),SoftHex));
        }
        ClosedProjects.Visibility=ClosedRows.Children.Count>0?Visibility.Visible:Visibility.Collapsed;
    }
    private void AddProject_Click(object sender,RoutedEventArgs e)=>Run(()=>ProjectDialog(new(0,"",null,"",false)));
    private void ProjectDialog(PersonalProject p)
    {
        var fields=new StackPanel{Margin=new(20)};
        void Add(string caption,Control control){
            fields.Children.Add(Label(caption,14,AccentHex,true,new(0,7,0,4)));
            System.Windows.Automation.AutomationProperties.SetName(control,caption);
            fields.Children.Add(control);
        }
        var name=new TextBox{Text=p.Name,MaxLength=120}; Add("Projeto",name);
        var date=new DatePicker{SelectedDate=p.Deadline?.ToDateTime(TimeOnly.MinValue)}; Add("Prazo final (opcional)",date);
        var next=new TextBox{Text=p.Next,MaxLength=250}; Add("Próxima ação (opcional)",next);
        var done=new CheckBox{Content="Concluído",IsChecked=p.Done,Margin=new(0,9,0,12)};fields.Children.Add(done);
        var dialog=GardenDialog("Projeto",fields);
        var save=StudyAction("Salvar projeto",()=>{
            journal!.SaveProject(new(p.Id,name.Text,date.SelectedDate is DateTime d?DateOnly.FromDateTime(d):null,next.Text,done.IsChecked==true));
            dialog.DialogResult=true;
        });
        save.Style=(Style)FindResource("Primary");save.IsDefault=true;fields.Children.Add(save);
        if(dialog.ShowDialog()==true){PreviewChanged(this,new()); RenderProjects();}
    }

    private bool AllowJournal=>Provider.Id!="google";
    private void PrepareAi_Click(object sender,RoutedEventArgs e)=>Run(()=>{
        SaveNote();
        if(string.IsNullOrWhiteSpace(AskText.Text))throw new ArgumentException("Escreva uma pergunta.");
        AiPreview.Text=journal!.PrepareQuestion(shownToday,AskText.Text,new(
            IncludeProjects.IsChecked==true,IncludeAgenda.IsChecked==true,IncludeStudy.IsChecked==true,
            AllowJournal&&IncludeMood.IsChecked==true,AllowJournal&&IncludeDiary.IsChecked==true));
        AiPreviewPanel.Visibility=Visibility.Visible;
        AssistantStatus.Text="Prévia local. Nada enviado.";
        AiResult.Visibility=Visibility.Collapsed;AiResult.Clear();
        AiPreview.BringIntoView();
    });
    private void ClearPrivateContext()
    {
        if(AiPreviewPanel==null)return;
        foreach(var item in new[]{IncludeProjects,IncludeAgenda,IncludeStudy,IncludeMood,IncludeDiary})item.IsChecked=false;
        PreviewChanged(this,new());
    }
    private void PreviewChanged(object sender,RoutedEventArgs e)
    {
        if(AiPreviewPanel==null)return;
        aiCancellation?.Cancel();
        AiPreview.Clear(); AiResult.Clear();
        AiPreviewPanel.Visibility=AiResult.Visibility=Visibility.Collapsed;AssistantStatus.Text="";
    }
    private void CancelQuestion_Click(object sender,RoutedEventArgs e)=>aiCancellation?.Cancel();
    private void ClearAssistant_Click(object sender,RoutedEventArgs e){AskText.Clear();ClearPrivateContext();}
    private async void TestAi_Click(object sender,RoutedEventArgs e)=>await Consult(true);
    private async void SendQuestion_Click(object sender,RoutedEventArgs e)=>await Consult(false);
    private async Task Consult(bool test)
    {
        if(aiCancellation!=null)return;
        var provider=Provider;
        string model=AiModel.Text.Trim();
        var status=test?ConnectionStatus:AssistantStatus;
        if(!provider.Local && AiKey.Password.Length==0){status.Text="Informe a chave em Configurações → Inteligência artificial.";return;}
        string? preview=test?null:AiPreview.Text;
        if(!provider.Local)
        {
            string description=test?"Enviar apenas o teste “Responda apenas OK.”?":"Enviar o texto da prévia e as instruções fixas? Não envie informações pessoais ou sigilosas.";
            if(!test && (IncludeDiary.IsChecked==true || IncludeMood.IsChecked==true))
                description+="\nAtenção: você selecionou diário ou humor. Confira se a prévia não contém dados sensíveis.";
            if(MessageBox.Show(this,$"{provider.Name} · {model}\n\n{description}\n\nO provedor pode registrar o texto e cobrar pela consulta. Continuar?",
                "Confirmar consulta externa",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        }
        using var cancel=new CancellationTokenSource();
        aiCancellation=cancel;
        AiProviderPanel.IsEnabled=ApiKeyPanel.IsEnabled=ForgetKey.IsEnabled=ValidateKey.IsEnabled=SendQuestion.IsEnabled=PrepareAi.IsEnabled=AiPreview.IsEnabled=false;
        CancelQuestion.Visibility=test?Visibility.Collapsed:Visibility.Visible;
        status.Text="Consultando "+provider.Name+"…";
        try{
            var reply=await AiClient.Ask(provider,model,provider.Local?"":AiKey.Password,preview,cancel.Token);
            if(cancel.IsCancellationRequested)return;
            if(test)
            {
                status.Text="Conexão e modelo validados. A chave não será gravada.";
                // Nunca persistir a chave nem texto livre digitado como nome de modelo.
                try { File.WriteAllText(AiPrefs,JsonSerializer.Serialize(new {provider.Id,provider.Model})); }
                catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){status.Text+=" Não foi possível salvar o provedor.";}
            }
            else{
                AiResult.Text=reply; AiResult.Visibility=Visibility.Visible;
                status.Text="Resposta da IA. Confira os prazos. Nenhuma alteração foi feita.";AiResult.BringIntoView();
            }
        }
        catch(OperationCanceledException){status.Text=cancel.IsCancellationRequested?"Consulta cancelada.":"Tempo de espera esgotado.";}
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException){status.Text=ex.Message;}
        catch(Exception){status.Text=provider.Local?"Confira se o Ollama está aberto e o modelo está instalado.":"Falha de conexão ou resposta incompatível. Confira o provedor.";}
        finally{
            aiCancellation=null;
            AiProviderPanel.IsEnabled=ApiKeyPanel.IsEnabled=ForgetKey.IsEnabled=ValidateKey.IsEnabled=SendQuestion.IsEnabled=PrepareAi.IsEnabled=AiPreview.IsEnabled=true;
            CancelQuestion.Visibility=Visibility.Collapsed;
        }
    }
}
