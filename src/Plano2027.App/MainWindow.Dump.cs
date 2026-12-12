using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Plano2027.Core;

namespace Plano2027.App;

public partial class MainWindow
{
    private string? editingDump;
    private void DumpTitle_KeyDown(object sender,System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        e.Handled = true;
        DumpSave_Click(sender,e);
    }
    private void Dump_Click(object sender,RoutedEventArgs e) => Run(()=>{SetNavigation(DumpNav); RefreshDump(); DumpScroll.ScrollToTop(); DumpTitle.Focus();});
    private void DumpFilter_Changed(object sender,RoutedEventArgs e) { if(IsLoaded) Run(RefreshDump); }
    private void DumpSelection_Changed(object sender,SelectionChangedEventArgs e)
    {
        if(DumpActions is not null) DumpActions.Visibility=DumpList.SelectedItem is DumpItem ? Visibility.Visible : Visibility.Collapsed;
    }
    private void RefreshDump()
    {
        if(journal is null || DumpScroll.Visibility!=Visibility.Visible) return;
        var currentId=(DumpList.SelectedItem as DumpItem)?.Id;
        var all=journal.Dump();
        string query=DumpQuery.Text.Trim();
        var list=all.Where(i=>(DumpFilterKind.SelectedIndex<=0 || DumpFilterKind.SelectedIndex==(int)i.Kind+1)
            && (DumpFilterState.SelectedIndex switch
            {
                0 => i.State is DumpState.Quero or DumpState.EmAndamento,
                >=1 and <=4 => DumpFilterState.SelectedIndex==(int)i.State+1, _=>true
            })
            && (query.Length==0 || PtBr.CompareInfo.IndexOf(i.Title,query,CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)>=0
                || PtBr.CompareInfo.IndexOf(i.Reference,query,CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)>=0)).ToList();
        DumpList.ItemsSource=list;
        DumpList.SelectedItem=list.FirstOrDefault(i=>i.Id==currentId);
        DumpCount.Text=all.Count==0 ? "Sua estante está vazia. Guarde o primeiro título ao lado." :
            list.Count==0 ? "Nenhum título neste filtro." : $"{list.Count} de {all.Count} títulos guardados";
    }
    private void ResetDumpForm()
    {
        editingDump=null; DumpTitle.Clear(); DumpReference.Clear(); DumpMinutes.Clear(); DumpKindInput.SelectedIndex=0;
        DumpSave.Content="Guardar"; DumpFormTitle.Text="Novo título"; DumpCancel.Visibility=Visibility.Collapsed;
    }
    private void DumpSave_Click(object sender,RoutedEventArgs e) => Run(()=>{
        string raw=DumpMinutes.Text.Trim(); int? minutes=null;
        if(raw.Length>0)
        {
            if(!int.TryParse(raw,NumberStyles.None,PtBr,out var count)) throw new ArgumentException("Informe os minutos como número inteiro ou deixe em branco.");
            minutes=count;
        }
        bool changing=editingDump is not null;
        journal!.SaveDump(editingDump,DumpTitle.Text,(DumpKind)DumpKindInput.SelectedIndex,DumpReference.Text,minutes);
        ResetDumpForm(); RefreshDump();
        DumpNotice.Text=changing?"Alteração salva.":"Título salvo neste computador.";
        DumpTitle.Focus();
    });
    private void DumpEdit_Click(object sender,RoutedEventArgs e)
    {
        if(DumpList.SelectedItem is not DumpItem m) return;
        editingDump=m.Id; DumpTitle.Text=m.Title; DumpReference.Text=m.Reference;
        DumpMinutes.Text=m.Minutes?.ToString(PtBr) ?? ""; DumpKindInput.SelectedIndex=(int)m.Kind;
        DumpSave.Content="Salvar"; DumpFormTitle.Text="Editar título"; DumpCancel.Visibility=Visibility.Visible; DumpNotice.Text="";
        DumpTitle.Focus();
    }
    private void DumpCancel_Click(object sender,RoutedEventArgs e) { ResetDumpForm(); DumpNotice.Text=""; }
    private void DumpState_Click(object sender,RoutedEventArgs e) => Run(()=>{
        if(DumpList.SelectedItem is not DumpItem m || sender is not Button {Tag:string v}) return;
        journal!.SetDumpState(m.Id,Enum.Parse<DumpState>(v));
        RefreshDump(); DumpNotice.Text="Situação atualizada. Nada foi agendado.";
    });
}
