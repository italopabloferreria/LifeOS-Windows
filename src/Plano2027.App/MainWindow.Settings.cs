using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Media.Animation;

namespace Plano2027.App;

public partial class MainWindow
{
    private record Palette(string Name,string Accent,string Paper,string Foliage);
    private record Appearance(string Name,bool Tree,bool Leaves,int Level,List<Palette> Added);
    private static readonly Palette[] Builtin=[
        new("Bosque","#245844","#FCFBF7","#38674A"), new("Outono","#904A30","#FCF7EE","#AC6034"),
        new("Lavanda","#644B7E","#FAF7FD","#796594"), new("Lagoa","#245A72","#F3F9FB","#357478")];
    private Appearance appearance=new("Bosque",true,true,1,[]);
    private string AppearancePath=>Path.Combine(configDir,"appearance.json");
    private bool applying;
    private string AccentHex=>CurrentPalette.Accent;
    private Palette CurrentPalette=>Builtin.Concat(appearance.Added).FirstOrDefault(x=>x.Name==appearance.Name)??Builtin[0];
    private string SoftHex=>BlendPaper(.14);
    private string BlendPaper(double ratio)
    {
        var a=((SolidColorBrush)Brush(AccentHex)).Color;var p=((SolidColorBrush)Brush(CurrentPalette.Paper)).Color;
        byte Mix(byte x,byte y)=>(byte)(x*ratio+y*(1-ratio));
        return $"#{Mix(a.R,p.R):X2}{Mix(a.G,p.G):X2}{Mix(a.B,p.B):X2}";
    }
    private bool Motion=>appearance.Tree && appearance.Level>0 && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
    private void MotionState()
    {
        bool on=Motion && IsActive && WindowState!=WindowState.Minimized;
        BackdropTree.SetMotion(on,appearance.Level,appearance.Leaves);
        BreezeButton.IsEnabled=GardenBreeze.IsEnabled=Motion;
        MotionHint.Text=!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast?"Movimento desativado pelas preferências de acessibilidade do Windows.":
            "Brisas ocasionais. A animação pausa quando a janela fica em segundo plano.";
    }

    private void InitAppearance()
    {
        try
        {
            if(File.Exists(AppearancePath) && JsonSerializer.Deserialize<Appearance>(File.ReadAllText(AppearancePath)) is {Added:not null,Level:>=0 and <=2} saved &&
                saved.Added.All(p=>p!=null && p.Name?.Length is >0 and <=26 && Builtin.Any(b=>b.Paper==p.Paper) && Builtin.Any(b=>b.Accent==p.Accent) && Builtin.Any(b=>b.Foliage==p.Foliage)))
                appearance=saved;
        }
        catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException){}
        BreezeLevel.ItemsSource=new[]{"Parado","Suave","Moderado"};
        ApplyAppearance();
        Activated+=(_,_)=>MotionState();
        Deactivated+=(_,_)=>MotionState();
        StateChanged+=(_,_)=>MotionState();
    }

    private void Persist(Appearance next)
    {
        var temp=AppearancePath+".new-"+Guid.NewGuid().ToString("N");
        try{ File.WriteAllText(temp,JsonSerializer.Serialize(next));File.Move(temp,AppearancePath,true); }
        finally{if(File.Exists(temp))File.Delete(temp);}
        appearance=next;ApplyAppearance();SetNavigation(SettingsNav);
    }

    private void ApplyAppearance()
    {
        applying=true;
        try
        {
            Resources["BgPaper"]=Brush(CurrentPalette.Paper);
            Resources["BgSidebar"]=Brush(BlendPaper(.065));
            Resources["BgSageTint"]=Brush("#C9"+SoftHex[1..]);
            Resources["BgSurface"]=Brush("#B8FFFFFF");
            Resources["Accent"]=Brush(AccentHex);Resources["Ink"]=Brush(AccentHex);
            ThemeTitle.Text=appearance.Name;
            ShowTree.IsChecked=appearance.Tree;FallingLeaves.IsChecked=appearance.Leaves;
            BreezeLevel.SelectedIndex=appearance.Level;
            FallingLeaves.IsEnabled=BreezeLevel.IsEnabled=appearance.Tree;
            BackdropTree.Paint(CurrentPalette.Foliage);
            BackdropTree.Visibility=appearance.Tree?Visibility.Visible:Visibility.Collapsed;
            MotionState();
            ThemeCards.Children.Clear();
            foreach(var p in Builtin.Concat(appearance.Added))
            {
                var content=new StackPanel{Margin=new(11)};
                var swatches=new WrapPanel();
                foreach(var color in new[]{p.Paper,p.Accent,p.Foliage})
                    swatches.Children.Add(new Border{Background=Brush(color),Width=29,Height=19,Margin=new(0,0,3,0),CornerRadius=new(5),BorderThickness=new(1),BorderBrush=Brush("#D7DCD1")});
                content.Children.Add(swatches);
                bool active=p.Name==appearance.Name;
                content.Children.Add(Label((active?"✓  ":"")+p.Name,14,p.Accent,true,new(0,7,0,0)));
                var tile=Tile(p.Name,content,()=>Persist(appearance with{Name=p.Name}),p.Paper,active?p.Accent:"#D8E0D6");
                tile.Width=147;tile.Margin=new(0,0,9,8);ThemeCards.Children.Add(tile);
            }
            RemoveTheme.Visibility=appearance.Added.Contains(CurrentPalette)?Visibility.Visible:Visibility.Collapsed;
        }
        finally{applying=false;}
    }
    private void Settings_Click(object sender,RoutedEventArgs e)
    {
        SetNavigation(SettingsNav);SettingsScroll.ScrollToTop();BackdropTree.Gust();
    }
    private void Breeze_Click(object sender,RoutedEventArgs e){BackdropTree.Gust();}
    private void Effects_Changed(object sender,RoutedEventArgs e)=>Run(()=>{
        Persist(appearance with{Tree=ShowTree.IsChecked==true,Leaves=FallingLeaves.IsChecked==true,Level=BreezeLevel.SelectedIndex});
        BackdropTree.Gust();
    });
    private void Wind_Changed(object sender,SelectionChangedEventArgs e){if(IsLoaded && !applying)Effects_Changed(sender,e);}
    private void ResetAppearance_Click(object sender,RoutedEventArgs e)=>Run(()=>Persist(new("Bosque",true,true,1,appearance.Added)));
    private void RemoveTheme_Click(object sender,RoutedEventArgs e)=>Run(()=>{
        if(MessageBox.Show(this,"Excluir este tema personalizado?","Aparência",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        Persist(appearance with{Name="Bosque",Added=appearance.Added.Where(p=>p!=CurrentPalette).ToList()});
    });
    private void NewTheme_Click(object sender,RoutedEventArgs e)=>Run(()=>{
        var box=new StackPanel{Margin=new(21)};
        box.Children.Add(Label("Criar tema",22,AccentHex,false,new(0,0,0,12),"Georgia"));
        box.Children.Add(Label("Nome",13,AccentHex,true,Zero));
        var name=new TextBox{MaxLength=26};AutomationProperties.SetName(name,"Nome do tema");box.Children.Add(name);
        ComboBox Pick(string title,string value,Func<Palette,string> select,string[] names)
        {
            box.Children.Add(Label(title,13,AccentHex,true,new(0,6,0,1)));
            var cb=new ComboBox{ItemsSource=names,SelectedIndex=Array.FindIndex(Builtin,x=>select(x)==value)};
            AutomationProperties.SetName(cb,title);box.Children.Add(cb);return cb;
        }
        var paper=Pick("Papel",CurrentPalette.Paper,p=>p.Paper,["Marfim","Areia","Lilás claro","Névoa"]);
        var accent=Pick("Destaques",AccentHex,p=>p.Accent,["Floresta","Telha","Ameixa","Petróleo"]);
        var crown=Pick("Folhas",CurrentPalette.Foliage,p=>p.Foliage,["Sálvia","Cobre","Jacarandá","Eucalipto"]);
        var dialog=GardenDialog("Criar tema",box);
        var save=StudyAction("Salvar e aplicar",()=>{
            string title=name.Text.Trim();
            if(title.Length==0||Builtin.Concat(appearance.Added).Any(p=>p.Name.Equals(title,StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Informe um nome novo para o tema.");
            Palette palette=new(title,Builtin[accent.SelectedIndex].Accent,Builtin[paper.SelectedIndex].Paper,Builtin[crown.SelectedIndex].Foliage);
            Persist(appearance with{Name=title,Added=[..appearance.Added,palette]});
            dialog.DialogResult=true;
        });
        save.IsDefault=true;save.Style=(Style)FindResource("Primary");box.Children.Add(save);
        dialog.ShowDialog();
    });

    private void Sway(FrameworkElement element)
    {
        if(!Motion)return;
        var tilt=new RotateTransform();
        element.RenderTransformOrigin=new(.5,.85);element.RenderTransform=tilt;
        var animation=new DoubleAnimationUsingKeyFrames();
        foreach(var (ms,v) in new[]{(0,0),(170,-4),(420,3),(660,-1),(900,0)})
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(v,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));
        tilt.BeginAnimation(RotateTransform.AngleProperty,animation);
    }
}
