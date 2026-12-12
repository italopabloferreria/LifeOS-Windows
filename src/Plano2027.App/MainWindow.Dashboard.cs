using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Plano2027.Core;

namespace Plano2027.App;

public partial class MainWindow
{
    private string? gardenPillar;
    private void Garden_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        SetNavigation(GardenNav);
        RefreshGarden();BackdropTree.Gust();
        GardenScroll.ScrollToTop();
    });
    private void CompletedPlants_Changed(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) Run(RefreshGarden);
    }

    private static string SpeciesName(PlantSpecies species) => species switch
    {
        PlantSpecies.Camelia => "Camélia", PlantSpecies.Ipe => "Ipê", _ => species.ToString()
    };
    private static string GrowthName(int stage) => stage switch
    {
        0 => "Semente", 1 => "Broto", 2 => "Folhagem", 3 => "Botão", _ => "Floração"
    };

    private void RefreshGarden()
    {
        if (journal is null || GardenScroll.Visibility != Visibility.Visible) return;
        DrawRadar();
        var plants = journal.Garden();
        var care=journal.PlantCare(shownToday);
        int growing = plants.Count(p => p.Completed < p.Goal);
        GardenCount.Text = $"{growing} em crescimento  ·  {plants.Count(p=>p.Completed==p.Goal)} em floração";
        var pillars = plants.Select(p=>p.Pillar).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (!pillars.Contains(gardenPillar ?? "",StringComparer.OrdinalIgnoreCase)) gardenPillar = null;
        GardenFilters.Children.Clear();
        void AddFilter(string title, string? value)
        {
            var button = new Button { Content=title, Style=(Style)FindResource("Quiet"), Margin=new Thickness(0,0,7,5) };
            if (string.Equals(value,gardenPillar,StringComparison.OrdinalIgnoreCase))
            {
                button.Background=Brush("#DCE5D0"); button.FontWeight=FontWeights.SemiBold;
                AutomationProperties.SetName(button,title+", selecionado");
            }
            button.Click += (_,_)=>Run(()=>{ gardenPillar=value; RefreshGarden(); });
            GardenFilters.Children.Add(button);
        }
        AddFilter("Todos os pilares",null);
        foreach (var p in pillars) AddFilter(p,p);
        var filtered = plants.Where(p=>(gardenPillar is null || p.Pillar.Equals(gardenPillar,StringComparison.OrdinalIgnoreCase)) &&
            (p.Completed<p.Goal || ShowBloomed.IsChecked==true)).ToList();
        GardenEmpty.Text=plants.Count==0 ? "Plante sua primeira meta ou matéria. Cada uma acompanha um progresso próprio." :
            "Nenhuma planta em crescimento neste filtro. Marque “Mostrar em floração” para ver as concluídas.";
        GardenEmpty.Visibility = filtered.Count==0 ? Visibility.Visible : Visibility.Collapsed;
        GardenBeds.Children.Clear();
        foreach(var pillarGroup in filtered.GroupBy(p=>p.Pillar,StringComparer.OrdinalIgnoreCase))
        {
            GardenBeds.Children.Add(Label(pillarGroup.Key.ToUpper(PtBr),11,"#526A52",true,new(0,12,0,5)));
            foreach(var bed in pillarGroup.GroupBy(p=>p.Bed,StringComparer.OrdinalIgnoreCase))
            {
                var field = new StackPanel();
                field.Children.Add(Label(bed.Key,21,"#263E2F",true,new(0,0,0,2),"Georgia"));
                field.Children.Add(Label($"{bed.Count()} nesta visualização",12,"#526A52",false,new(0,0,0,12)));
                var cards = new WrapPanel();
                foreach(var plant in bed) cards.Children.Add(Card(plant,care[plant.Id].Today));
                field.Children.Add(cards);
                GardenBeds.Children.Add(new Border { Background=Brush("#F0F2E9"), BorderBrush=Brush("#DCE1D0"),
                    BorderThickness=new Thickness(1), CornerRadius=new CornerRadius(14), Padding=new Thickness(13),
                    Margin=new Thickness(0,0,0,12), Child=field });
            }
        }
    }

    private static TextBlock Label(string value,double size,string color,bool bold,Thickness padding,string font="Segoe UI") =>
        new() { Text=value, FontSize=size, Foreground=Brush(color), FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            Margin=padding, FontFamily=new FontFamily(font), TextWrapping=TextWrapping.Wrap };

    private Button Card(GardenPlant plant,bool watered)
    {
        var stack = new StackPanel { Width=160 };
        var art=PlantArt(plant.Species,plant.Stage);
        stack.Children.Add(art);
        stack.Children.Add(Label(plant.Subject,15,"#263E2F",true,new(0,8,0,3)));
        stack.Children.Add(Label($"{SpeciesName(plant.Species)} · {GrowthName(plant.Stage)}",12,"#526A52",false,new(0,0,0,5)));
        stack.Children.Add(new ProgressBar { Value=plant.Percent, Height=5, Foreground=Brush("#638668"), Background=Brush("#E4E8DD"),
            BorderThickness=new Thickness(0), Focusable=false });
        stack.Children.Add(Label($"{plant.Completed} de {plant.Goal} etapas · {plant.Percent}%",12,"#344D3B",false,new(0,6,0,0)));
        stack.Children.Add(Label(watered?"✓ Regada hoje":"Cuidar da planta   →",12,AccentHex,true,new(0,6,0,0)));
        var card = new Button { Content=stack, Style=(Style)FindResource("BotanicalCard"), Background=Brush("#FFFCF6"),
            Padding=new Thickness(9), Margin=new Thickness(0,0,8,8), VerticalAlignment=VerticalAlignment.Stretch };
        AutomationProperties.SetName(card,$"{plant.Subject}, {SpeciesName(plant.Species)}, {plant.Percent} por cento. Abrir progresso.");
        card.MouseEnter+=(_,_)=>Sway(art);
        card.GotKeyboardFocus+=(_,_)=>Sway(art);
        card.Click += (_,_)=>Run(()=>PlantDetails(plant));
        return card;
    }

    private static FrameworkElement PlantArt(PlantSpecies species,int stage)
    {
        var board = new Canvas { Width=160,Height=88,ClipToBounds=true };
        void Oval(double x,double y,double w,double h,string fill,double angle=0)
        {
            var obj = new Ellipse { Width=w,Height=h,Fill=Brush(fill),RenderTransformOrigin=new(0.5,0.5),RenderTransform=new RotateTransform(angle) };
            Canvas.SetLeft(obj,x-w/2); Canvas.SetTop(obj,y-h/2); board.Children.Add(obj);
        }
        void Figure(string path,string color,double width=1)
        {
            board.Children.Add(new System.Windows.Shapes.Path { Data=Geometry.Parse(path), Stroke=Brush(color),
                StrokeThickness=width, StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round });
        }
        var colors = species switch
        {
            PlantSpecies.Lavanda => ("#846D9B","#B7A6C7"), PlantSpecies.Girassol => ("#DBA943","#FFE298"),
            PlantSpecies.Camelia => ("#B86E72","#E7AFAB"), PlantSpecies.Ipe => ("#B87597","#EBBAD0"),
            PlantSpecies.Samambaia => ("#497F55","#91BA75"), PlantSpecies.Cacto => ("#5E8F75","#D9B277"),
            _ => ("#CBBCA1","#FFF3D3")
        };
        Oval(80,47,74,66,"#E9E8D6");
        Figure("M 24,67 Q 47,53 65,69 M 107,69 Q 125,59 140,69","#DADCCD");
        Oval(80,76,86,9,"#D7CDB7");
        Oval(80,72,38,5,"#B7A887");
        if(stage==0)
        {
            Figure("M80 68 Q84 53 79 44","#5E8361",2);
            Oval(72,48,19,9,colors.Item1,28);Oval(88,43,19,8,"#88A674",-30);
            Oval(80,68,10,6,colors.Item1,-30);
            Figure("M 76,68 Q 80,64 84,67","#FAF0D6");
        }
        else
        {
            var tip=stage switch {1=>53,2=>39,3=>32,_=>27};
            Figure($"M 79,72 Q 83,57 80,{tip}","#527450",2.5);
            double leafWidth = species switch { PlantSpecies.Lavanda=>16, PlantSpecies.Girassol=>24, PlantSpecies.Camelia=>20, PlantSpecies.Cacto=>14, _=>18 };
            double leafHeight = species switch { PlantSpecies.Lavanda=>4, PlantSpecies.Girassol=>13, PlantSpecies.Camelia=>9, PlantSpecies.Cacto=>13, _=>7 };
            string leafTone = species switch { PlantSpecies.Lavanda=>"#769389", PlantSpecies.Girassol=>"#7F994C", PlantSpecies.Camelia=>"#4F795E", _=>"#739764" };
            Oval(69,61,leafWidth,leafHeight,leafTone,35); Oval(90,57,leafWidth,leafHeight,"#88A577",-31);
            if(stage>=2)
            {
                Oval(71,49,leafWidth,leafHeight,leafTone,33); Oval(90,44,leafWidth,leafHeight,"#87A771",-35);
                if(species==PlantSpecies.Girassol) Figure("M 61,44 L 78,53 M 83,48 L 99,39","#BDD28C",0.8);
                if(species==PlantSpecies.Camelia) { Oval(68,47,8,2,"#B2C59F",30); Oval(93,42,8,2,"#B2C59F",-32); }
                if(species==PlantSpecies.Lavanda) { Oval(76,35,9,6,colors.Item2,35); Oval(83,38,8,5,colors.Item1,-31); }
            }
            if(stage==3)
            {
                Oval(80,28,species==PlantSpecies.Girassol?18:12,species==PlantSpecies.Lavanda?22:15,colors.Item1);
                Oval(77,25,species==PlantSpecies.Girassol?10:7,6,colors.Item2,-29);
            }
            if(stage==4)
            {
                if(species is PlantSpecies.Samambaia or PlantSpecies.Cacto)
                {
                    for(int i=0;i<5;i++) { Oval(68+i*2.5,43-i*4,19-i,6,colors.Item1,32); Oval(92-i*2.5,42-i*4,19-i,6,colors.Item2,-33); }
                    Oval(80,26,7,12,colors.Item1);
                }
                else if(species==PlantSpecies.Lavanda)
                {
                    for(int i=0;i<5;i++) { Oval(76,36-i*5,9,6,colors.Item1,38); Oval(84,34-i*5,9,6,colors.Item2,-38); }
                }
                else
                {
                    int petals=species==PlantSpecies.Girassol?11:7;
                    for(int i=0;i<petals;i++)
                    {
                        double a=i*Math.PI*2/petals;
                        Oval(80+Math.Cos(a)*10,27+Math.Sin(a)*10,13,8,i%2==0?colors.Item1:colors.Item2,a*180/Math.PI);
                    }
                    Oval(80,27,12,12,species==PlantSpecies.Girassol?"#765437":"#C7985F");
                    Oval(78,25,3,3,"#F1D090");
                }
            }
        }
        return new Border { Background=Brush("#F5F0E5"), CornerRadius=new CornerRadius(6), Height=88, Child=board };
    }

    private Window GardenDialog(string title, StackPanel fields) => new()
    {
        Owner=this, Title=title, Content=fields, Width=400, SizeToContent=SizeToContent.Height,
        ResizeMode=ResizeMode.NoResize, WindowStartupLocation=WindowStartupLocation.CenterOwner,
        Background=Brush("#FAF8F4"), ShowInTaskbar=false
    };

    private void PlantDetails(GardenPlant plant)
    {
        var fields=new StackPanel{Margin=new Thickness(22)};
        fields.Children.Add(Label(plant.Subject,23,"#263E2F",true,new(0,0,0,4),"Georgia"));
        fields.Children.Add(Label($"{plant.Pillar} / {plant.Bed} · {SpeciesName(plant.Species)}",13,"#526A52",false,new(0,0,0,10)));
        var state=journal!.PlantCare(shownToday)[plant.Id];
        var image=new Border{Height=96};fields.Children.Add(image);
        var kinds=Enum.GetValues<PlantSpecies>();
        var species=new ComboBox{ItemsSource=kinds.Select(SpeciesName).ToArray(),SelectedIndex=(int)plant.Species};
        AutomationProperties.SetName(species,"Espécie da planta");fields.Children.Add(species);
        var tools=new WrapPanel{Margin=new(0,5,0,6)};
        var water=StudyAction(state.Today?"✓ Regada hoje":"Regar",()=>{});
        water.IsEnabled=!state.Today;
        var days=Label($"{state.Count} regas",13,"#416354",false,new(7,7,0,0));
        water.Click+=(_,_)=>Run(()=>{
            journal.Water(plant.Id,shownToday);water.Content="✓ Regada hoje";water.IsEnabled=false;
            days.Text=$"{journal.PlantCare(shownToday)[plant.Id].Count} regas";Sway(image);
            RefreshGarden();
        });
        tools.Children.Add(water);tools.Children.Add(days);fields.Children.Add(tools);
        fields.Children.Add(Label("Regar é um carinho diário. Não altera suas metas.",12,"#556954",false,Zero));
        fields.Children.Add(Label($"Total concluído de {plant.Goal} etapas (aulas, páginas ou marcos)",13,"#263E2F",false,new(0,10,0,5)));
        var total=new TextBox { Text=plant.Completed.ToString(PtBr) };
        AutomationProperties.SetName(total,"Total de etapas concluídas");
        fields.Children.Add(total);
        var adjust=new WrapPanel();
        fields.Children.Add(adjust);
        int Value()=>int.TryParse(total.Text,out int n)?Math.Clamp(n,0,plant.Goal):plant.Completed;
        void Draw()
        {
            var preview=plant with{Completed=Value(),Species=kinds[species.SelectedIndex]};
            image.Child=PlantArt(preview.Species,preview.Stage);Sway(image);
        }
        species.SelectionChanged+=(_,_)=>Draw();total.TextChanged+=(_,_)=>Draw();Draw();
        bool linked=state.Collection!=null;
        total.IsReadOnly=linked;
        if(!linked){
            adjust.Children.Add(StudyAction("− 1",()=>total.Text=Math.Max(0,Value()-1).ToString()));
            adjust.Children.Add(StudyAction("+ 1 etapa",()=>total.Text=Math.Min(plant.Goal,Value()+1).ToString()));
        }
        else adjust.Children.Add(Label("Avança ao concluir PDFs na biblioteca.",13,AccentHex,true,new(0,3,0,7)));
        var save=new Button{ Content="Salvar progresso",IsDefault=true,Style=(Style)FindResource("Primary"),HorizontalAlignment=HorizontalAlignment.Left,Margin=new(0,12,0,0) };
        fields.Children.Add(save);
        var dialog=GardenDialog("Progresso da planta",fields);
        if(linked)adjust.Children.Add(StudyAction("Abrir matéria  →",()=>{
            dialog.DialogResult=false;selectedCollectionId=state.Collection;
            Studies_Click(this,new());FilterSubject(state.Subject!,null);
        }));
        save.Click+=(_,_)=>Run(()=>{
            if(!int.TryParse(total.Text,NumberStyles.None,PtBr,out int value)) throw new ArgumentException("Informe um número inteiro.");
            journal!.UpdatePlant(plant.Id,kinds[species.SelectedIndex],linked?null:value);dialog.DialogResult=true;
        });
        dialog.Loaded+=(_,_)=>{total.Focus();total.SelectAll();};
        if(dialog.ShowDialog()==true) RefreshGarden();
    }

    private void AddPlant_Click(object sender,RoutedEventArgs e) => Run(()=>{
        var fields=new StackPanel{Margin=new Thickness(22)};
        TextBox Input(string title,string initial="")
        {
            fields.Children.Add(Label(title,13,"#263E2F",false,new(0,6,0,4)));
            var box=new TextBox{Text=initial}; AutomationProperties.SetName(box,title); fields.Children.Add(box); return box;
        }
        var p=Input("Pilar",gardenPillar ?? "Estudos");
        var b=Input("Canteiro (curso ou projeto)");
        var s=Input("Nome da planta (matéria ou meta)");
        fields.Children.Add(Label("Espécie",13,"#263E2F",false,new(0,6,0,4)));
        var choices=Enum.GetValues<PlantSpecies>();
        var species=new ComboBox{ItemsSource=choices.Select(SpeciesName).ToList(),SelectedIndex=0};
        AutomationProperties.SetName(species,"Espécie"); fields.Children.Add(species);
        var goal=Input("Quantidade de etapas na meta","10");
        var save=new Button{ Content="Plantar",IsDefault=true,Style=(Style)FindResource("Primary"),HorizontalAlignment=HorizontalAlignment.Left,Margin=new(0,12,0,0) };
        fields.Children.Add(save);
        var dialog=GardenDialog("Nova planta",fields);
        dialog.Loaded+=(_,_)=>b.Focus();
        save.Click+=(_,_)=>Run(()=>{
            if(!int.TryParse(goal.Text,NumberStyles.None,PtBr,out int n)) throw new ArgumentException("Informe um número inteiro de etapas.");
            journal!.AddPlant(p.Text,b.Text,s.Text,choices[species.SelectedIndex],n); dialog.DialogResult=true;
        });
        if(dialog.ShowDialog()==true) { gardenPillar=null; RefreshGarden(); }
    });
}
