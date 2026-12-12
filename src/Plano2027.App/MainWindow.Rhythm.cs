using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Plano2027.Core;

namespace Plano2027.App;

public partial class MainWindow
{
    private DateOnly? rhythmDay;
    private bool moodMap;
    private DateOnly SelectedDay=>rhythmDay??shownToday;
    private static readonly string[] MoodNames=["Sem registro","Péssimo","Ruim","Regular","Bem","Ótimo"];
    private static readonly string[] MoodColors=["#F0F1ED","#EAA98F","#F2C294","#EFD795","#B6D8AA","#7FBCA1"];
    private static readonly string[] Weekdays=["Seg","Ter","Qua","Qui","Sex","Sáb","Dom"];
    private static string StreakText(int n)=>n==1?"1 dia de estudo":$"{n} dias de estudo";
    private static string TimeLabel(int m)=>m>=60?$"{m/60}h"+(m%60>0?$"{m%60:00}":""):$"{m} min";
    private static string TimeColor(int m)=>m>=100?"#285F4B":m>=50?"#89B398":m>0?"#A7CBB2":"#DCEADA";
    private static readonly Thickness Zero=new(0);

    private void Rhythm_Click(object sender,RoutedEventArgs e)=>Run(()=>{
        rhythmDay=null; SetNavigation(RhythmNav); RefreshRhythm(); RhythmScroll.ScrollToTop();
    });
    private void PrevMonth_Click(object sender,RoutedEventArgs e)=>ShowDay(SelectedDay.AddMonths(-1));
    private void NextMonth_Click(object sender,RoutedEventArgs e)=>ShowDay(SelectedDay.AddMonths(1));
    private void ThisMonth_Click(object sender,RoutedEventArgs e)=>ShowDay(shownToday);
    private void StudyMap_Click(object sender,RoutedEventArgs e){moodMap=false;Run(RefreshRhythm);}
    private void MoodMap_Click(object sender,RoutedEventArgs e){moodMap=true;Run(RefreshRhythm);}
    private void ClearMood_Click(object sender,RoutedEventArgs e)=>Run(()=>SaveMood(null));
    private void SaveMood(int? level)
    {
        journal!.SetMood(SelectedDay,level,shownToday);
        RefreshRhythm();
    }
    private void ShowDay(DateOnly date)=>Run(()=>{
        rhythmDay=date>shownToday?shownToday:date;
        RefreshRhythm();
    });
    private void AddFocus_Click(object sender,RoutedEventArgs e)=>Run(()=>ManualDialog(SelectedDay,null));

    private static void Tint(Button b,bool selected)
    {
        b.Background=Brush(selected?"#245942":"#F3F5F0");
        b.Foreground=Brush(selected?"#FFFFFF":"#345341");
        b.BorderBrush=b.Background;
        b.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
    }

    private Button Tile(string description,UIElement content,Action click,string color,string border="#FFFFFF")
    {
        var b=new Button{Content=content,Style=(Style)FindResource("BotanicalCard"),Padding=Zero,Margin=new(2),
            Background=Brush(color),BorderBrush=Brush(border),ToolTip=description,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        AutomationProperties.SetName(b,description);
        b.Click+=(_,_)=>Run(click);
        return b;
    }

    private static Viewbox Face(int mood,double size)
    {
        var art=new Canvas{Width=40,Height=40};
        art.Children.Add(new Ellipse{Width=40,Height=40,Fill=Brush(MoodColors[mood])});
        string expression=mood switch{
            1=>"M10 29 Q20 15 30 29 M10 15 L15 12 M25 12 L30 15",
            2=>"M12 27 Q20 21 28 27",
            3=>"M13 25 H27",
            4=>"M11 23 Q20 33 29 23",
            _=>"M10 22 Q20 37 30 22 M10 15 Q13 10 16 15 M24 15 Q27 10 30 15"
        };
        if(mood!=5) expression+=" M13 16 V17.5 M27 16 V17.5";
        art.Children.Add(new Path{Data=Geometry.Parse(expression),Stroke=Brush("#2C4036"),StrokeThickness=2.4,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
        return new Viewbox{Child=art,Height=size,Width=size};
    }

    private void RefreshRhythm()
    {
        var stats=journal!.ReadRhythm();
        var days=stats.Activity.ToLookup(x=>x.Day);
        var date=SelectedDay;
        var chain=stats.Streak(shownToday);
        var mood=stats.Moods.GetValueOrDefault(date);
        RhythmDate.Text=LongDate(date);
        MoodHeading.Text=date==shownToday?"Como você está?":$"Como foi {date:dd/MM}?";
        MoodFeedback.Text=mood==0?"Escolha um rosto para registrar o dia.":$"{date:dd/MM}  ·  {MoodNames[mood]}   ·   salvo neste caderno";
        ClearMood.IsEnabled=mood!=0;
        MoodOptions.Children.Clear();
        for(int i=1;i<=5;i++)
        {
            int value=i;
            var content=new StackPanel{Margin=new Thickness(0,7,0,5)};
            content.Children.Add(Face(i,31));
            var text=Label(MoodNames[i],12,"#314D3F",i==mood,new(0,4,0,0));text.TextAlignment=TextAlignment.Center;
            content.Children.Add(text);
            var option=Tile("Humor: "+MoodNames[i],content,()=>SaveMood(value),i==mood?"#F1F6ED":"#FFFFFF",i==mood?"#72987A":"#FFFFFF");
            option.Name="Mood"+i;
            MoodOptions.Children.Add(option);
        }
        StreakValue.Text=chain.Current switch {0=>"Vamos começar?",1=>"1 dia",_=>$"{chain.Current} dias"};
        StreakRecord.Text=$"Recorde  ·  {chain.Best}";
        ChainHint.Text="Últimos 14 dias. Domingo livre não quebra a sequência.";
        ChainStrip.Children.Clear();
        for(int i=13;i>=0;i--)
        {
            var day=shownToday.AddDays(-i);
            bool active=stats.Qualifies(day);
            var rest=day.DayOfWeek==DayOfWeek.Sunday;
            var mark=Label(rest?"–":active?"✓":"",12,rest?"#6A7F70":"#FFFFFF",true,Zero);
            mark.TextAlignment=TextAlignment.Center;
            var tile=Tile($"{day:dd/MM} · {(rest?"domingo livre":active?"estudou":"sem estudo")}",mark,()=>ShowDay(day),
                rest?"#F2F4ED":active?"#337054":"#CFDFD2",i==0?"#244F3C":"#E4EFE6");
            tile.Height=21;tile.Margin=new(1);ChainStrip.Children.Add(tile);
        }
        Tint(StudyMap,!moodMap);Tint(MoodMap,moodMap);
        var first=new DateOnly(date.Year,date.Month,1);
        PrevMonth.IsEnabled=first.Year>1 || first.Month>1;
        NextMonth.IsEnabled=first.AddMonths(1)<=shownToday;
        MonthLabel.Text=PtBr.TextInfo.ToTitleCase(date.ToString("MMMM yyyy",PtBr));
        var offset=((int)first.DayOfWeek+6)%7;
        var last=DateTime.DaysInMonth(date.Year,date.Month);
        int activeDays=0,entries=0;
        MonthGrid.Children.Clear();
        foreach(var name in Weekdays)
        {
            var header=Label(name,12,"#67776E",false,Zero);header.TextAlignment=TextAlignment.Center;
            header.VerticalAlignment=VerticalAlignment.Center;MonthGrid.Children.Add(header);
        }
        for(int i=0;i<offset;i++) MonthGrid.Children.Add(new Border());
        for(int i=0;i<last;i++)
        {
            var day=first.AddDays(i);
            int mins=days[day].Sum(x=>x.Minutes);
            int value=stats.Moods.GetValueOrDefault(day);
            bool active=days.Contains(day);
            bool future=day>shownToday;
            if(active)activeDays++; if(value>0)entries++;
            string fill=moodMap && value>0?MoodColors[value]:!moodMap && active?TimeColor(mins):
                future?"#FAFAF8":day.DayOfWeek==DayOfWeek.Sunday?"#F5EFE4":"#F0F3EF";
            var mark=Label(day.Day.ToString(),13,(!moodMap && mins>=100)?"#FFFFFF":"#233C30",day==date,Zero);
            mark.TextAlignment=TextAlignment.Center;
            var message=$"{day:dd/MM} · {MoodNames[value]} · {(active?TimeLabel(mins)+" de foco, com atividade":"sem atividade")}";
            var cell=Tile(message,mark,()=>ShowDay(day),fill,day==date?"#174F36":"#FFFFFF");
            cell.Height=34; cell.IsEnabled=!future; cell.BorderThickness=new(day==date?2:1);
            MonthGrid.Children.Add(cell);
        }
        MonthHint.Text=moodMap?$"{entries} registros de humor. Selecione um dia para ver ou alterar.":
            $"{activeDays} dias com atividade. Verde mais escuro indica mais minutos. Selecione um dia para ver os detalhes.";
        var start=Journal.CurrentWeekStart(date);
        var totals=Enumerable.Range(0,7).Select(i=>days[start.AddDays(i)].Sum(x=>x.Minutes)).ToArray();
        WeekTotal.Text=$"{start:dd/MM} a {start.AddDays(6):dd/MM}    ·    {TimeLabel(totals.Sum())}    ·    barras em min";
        TimeBars.Children.Clear();
        for(int i=0;i<7;i++)
        {
            var day=start.AddDays(i);
            var column=new StackPanel{Height=152,VerticalAlignment=VerticalAlignment.Bottom};
            int minutes=totals[i];
            double h=minutes==0?3:Math.Max(6,103.0*minutes/Math.Max(1,totals.Max()));
            var n=Label(day>shownToday?"–":minutes.ToString(),12,"#365C48",true,new(0,103-h,0,3));
            n.TextAlignment=TextAlignment.Center;column.Children.Add(n);
            column.Children.Add(new Border{Height=h,CornerRadius=new(4,4,1,1),MaxWidth=34,
                Background=Brush(minutes==0?"#DDE6DD":day==date?"#265D45":"#87AF96"),Margin=new(2,0,2,4)});
            var shortDay=Label(Weekdays[i],12,"#4F675A",day==date,Zero);shortDay.TextAlignment=TextAlignment.Center;
            column.Children.Add(shortDay);
            var tile=Tile($"{day:dd/MM}: {minutes} minutos",column,()=>ShowDay(day),day==date?"#F0F5ED":"#FFFFFF");
            tile.IsEnabled=day<=shownToday;tile.Margin=Zero;TimeBars.Children.Add(tile);
        }
        var list=days[date].ToList();
        DayFocusHeader.Text=$"{date:dd/MM}   ·   {TimeLabel(list.Sum(x=>x.Minutes))} de foco";
        DayFocusInfo.Text=list.Count==0?"Nenhuma atividade. Use o Pomodoro ou registre o tempo estudado fora do app.":
            $"{list.Sum(x=>x.Pages)} págs. registradas   ·   {list.Sum(x=>x.Attempts)} questões   ·   {list.Sum(x=>x.Reviews)} revisões";
        var options=journal.FocusOptions();
        DaySubjects.Children.Clear();
        foreach(var group in list.GroupBy(x=>x.SubjectId).OrderByDescending(g=>g.Sum(a=>a.Minutes)))
        {
            string name=options.FirstOrDefault(x=>x.Id==group.Key)?.Name.Split("  ·  ")[0]??"Estudo livre";
            var details=new List<string>();
            if(group.Sum(x=>x.Minutes)>0)details.Add(TimeLabel(group.Sum(x=>x.Minutes)));
            if(group.Sum(x=>x.Pages)>0)details.Add($"{group.Sum(x=>x.Pages)} págs.");
            if(group.Sum(x=>x.Attempts)>0)details.Add($"{group.Sum(x=>x.Hits)}/{group.Sum(x=>x.Attempts)} acertos");
            if(group.Sum(x=>x.Reviews)>0)details.Add($"{group.Sum(x=>x.Reviews)} revisões");
            if(details.Count==0)details.Add(group.Any(x=>x.Finished)?"PDF concluído":"Bloco feito");
            DaySubjects.Children.Add(Label($"{name}   ·   {string.Join("  ·  ",details)}",13,"#315940",true,new(0,2,0,3)));
        }
    }

    private void ManualDialog(DateOnly date,string? subject)
    {
        var db=journal!;
        var form=new StackPanel{Margin=new(22)};
        form.Children.Add(Label($"Tempo manual   ·   {date:dd/MM}",21,"#213C30",false,new(0,0,0,8),"Georgia"));
        form.Children.Add(Label("Só o tempo fora do Pomodoro. O valor substitui o total manual desta matéria no dia. Use 0 para remover.",14,"#53695D",false,new(0,0,0,12)));
        var options=db.FocusOptions();
        var combo=new ComboBox{ItemsSource=options,DisplayMemberPath="Name",MaxDropDownHeight=240};
        AutomationProperties.SetName(combo,"Matéria");form.Children.Add(combo);
        form.Children.Add(Label("Minutos fora do aplicativo",13,"#284C3B",true,new(0,8,0,2)));
        var box=new TextBox{MaxLength=4};
        AutomationProperties.SetName(box,"Minutos manuais");form.Children.Add(box);
        combo.SelectionChanged+=(_,_)=>{ if(combo.SelectedItem is FocusOption item)box.Text=db.ManualFocus(date,item.Id).ToString(); };
        combo.SelectedItem=options.FirstOrDefault(x=>x.Id==subject)??options[0];
        var win=GardenDialog("Tempo de estudo",form);
        var save=StudyAction("Salvar tempo",()=>{
            if(combo.SelectedItem is not FocusOption choice||!int.TryParse(box.Text,out int value))
                throw new ArgumentException("Escolha a matéria e informe os minutos.");
            db.SetManualFocus(date,choice.Id,value,shownToday);
            win.DialogResult=true;
        });
        save.IsDefault=true;save.Style=(Style)FindResource("Primary");form.Children.Add(save);
        win.Loaded+=(_,_)=>{box.Focus();box.SelectAll();};
        if(win.ShowDialog()==true) {Refresh();Notify("Tempo manual atualizado.");}
    }
}
