using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;

namespace Plano2027.App;

public partial class MainWindow
{
    private sealed record GuidePage(string Title,string Body,string Example,string Hint,string Glyph);
    private static readonly GuidePage[] Guide =
    [
        new("Boas-vindas ao seu caderno",
            "Em Hoje, escreva uma tarefa na Agenda e pressione Enter. O horário é opcional. Você também pode anotar uma ideia no Diário rápido.",
            "Exemplo: 14:30 Ler um capítulo",
            "Este exemplo não será adicionado à sua agenda.",
            "M3,3 H21 V21 H3 Z M7,12 L11,16 L18,8"),
        new("Cada dia tem uma página",
            "Abra o Calendário e escolha uma data. Você pode planejar o dia, consultar a semana ou ver o mês inteiro.",
            "Não deu tempo de concluir?",
            "A tarefa fica em Pendências. Faça hoje ou reagende sem criar outra cópia.",
            "M3,5 H21 V21 H3 Z M3,10 H21 M8,3 V7 M16,3 V7 M8,15 H10 M14,15 H16"),
        new("Estude no seu ritmo",
            "Em Estudos, clique em Escolher pasta e selecione seus PDFs. Na Biblioteca, escolha um material, clique em Focar e inicie o Pomodoro.",
            "Modo baixa energia · 25 min ou 10 questões",
            "Ao registrar, informe os acertos sobre o total. Exemplo: 8 / 10.",
            "M12,5 A8,8 0 1 0 12,21 A8,8 0 1 0 12,5 M9,2 H15 M12,2 V5 M12,9 V13 L15,15"),
        new("Seu caderno fica neste computador",
            "Use Meus dados para criar um backup. Já usava o LifeOS? Escolha Trocar de pasta e selecione a pasta que contém plano2027.sqlite.",
            "Quer rever este guia?",
            "Abra Configurações → Rever tutorial. Lá você também pode mudar o tema e a árvore de fundo.",
            "M12,2 L21,5 V11 Q21,18 12,22 Q3,18 3,11 V5 Z M8,12 L11,15 L16,9")
    ];

    private string TourMarker => Path.Combine(configDir,"tutorial.v1.done");
    private int tourIndex;
    private bool replayTour;

    private void ReplayTour_Click(object sender,RoutedEventArgs e) => ShowTour(true);
    private void ShowTour(bool replay=false)
    {
        replayTour=replay;
        TourLandscape.Background??=Hillside.Create();
        TourProgress.Maximum=Guide.Length;
        NotebookWorkspace.IsEnabled=false;
        TourLayer.Visibility=Visibility.Visible;
        RenderTour(0);
        if(!IsLoaded) Loaded+=(_,_)=>{ if(TourLayer.IsVisible) TourNext.Focus(); };
    }

    private void RenderTour(int page)
    {
        tourIndex=page;
        var item=Guide[page];
        TourStep.Text=$"Guia rápido   ·   {page+1} de {Guide.Length}";
        TourProgress.Value=page+1;
        TourTitle.Text=item.Title;
        TourBody.Text=item.Body;
        TourExample.Text=item.Example;
        TourHint.Text=item.Hint;
        TourGlyph.Data=Geometry.Parse(item.Glyph);
        TourBack.Visibility=page>0?Visibility.Visible:Visibility.Hidden;
        bool last=page==Guide.Length-1;
        TourNext.Content=last?(replayTour?"Concluir":"Começar"):"Próximo";
        TourSkip.Visibility=last?Visibility.Hidden:Visibility.Visible;
        TourSkip.Content=replayTour?"Fechar tutorial":"Pular tutorial";
        AutomationProperties.SetHelpText(TourNext,$"{TourStep.Text}. {item.Title}. {item.Body} {item.Example} {item.Hint}");
        TourNext.Focus();
    }

    private void TourNext_Click(object sender,RoutedEventArgs e)
    {
        if(tourIndex+1<Guide.Length) RenderTour(tourIndex+1);
        else CloseTour();
    }
    private void TourBack_Click(object sender,RoutedEventArgs e)
    {
        if(tourIndex>0) RenderTour(tourIndex-1);
    }
    private void TourSkip_Click(object sender,RoutedEventArgs e) => CloseTour();
    private void CloseTour()
    {
        TourLayer.Visibility=Visibility.Collapsed;
        NotebookWorkspace.IsEnabled=true;
        if(replayTour) ReplayTour.Focus(); else QuickTitle.Focus();
        try
        {
            if(!File.Exists(TourMarker)) File.WriteAllText(TourMarker,"1");
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            Notify("Não foi possível salvar a preferência. O guia poderá aparecer novamente.");
        }
    }
}
