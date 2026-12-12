using Plano2027.Core;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Plano2027.App;

public partial class MainWindow
{
    private DateOnly? selectedDate;
    private DateOnly CalendarDay=>selectedDate??shownToday;
    private int calendarView=2;
    private bool updatingPicker;
    private void Week_Click(object sender,RoutedEventArgs e)=>Run(()=>{
        SaveNote();SetNavigation(WeekNav);RenderWeek();WeekScroll.ScrollToTop();
    });
    private void CalendarView_Click(object sender,RoutedEventArgs e)=>Run(()=>{
        SaveNote();calendarView=int.Parse((string)((Button)sender).Tag);RenderWeek();WeekScroll.ScrollToTop();
    });
    private void CalendarJump_Changed(object sender,SelectionChangedEventArgs e)
    {
        if(!updatingPicker && CalendarJump.SelectedDate is DateTime date && IsLoaded)
            Run(()=>SelectCalendarDay(DateOnly.FromDateTime(date)));
    }
    private void SelectCalendarDay(DateOnly day)
    {
        SaveNote();selectedDate=day;calendarView=0; RenderWeek();WeekScroll.ScrollToTop();
    }
    private void CurrentWeek_Click(object sender,RoutedEventArgs e)=>Run(()=>MoveDates(0));
    private void PrevWeek_Click(object sender,RoutedEventArgs e)=>Run(()=>MoveDates(-1));
    private void NextWeek_Click(object sender,RoutedEventArgs e)=>Run(()=>MoveDates(1));
    private void MoveDates(int n)
    {
        SaveNote();
        selectedDate=n==0?null:calendarView==2?CalendarDay.AddMonths(n):CalendarDay.AddDays(calendarView==0?n:7*n);
        RenderWeek();WeekScroll.ScrollToTop();
    }
    private void RenderWeek()
    {
        if(journal==null)return;
        SaveNote();
        var day=CalendarDay;
        updatingPicker=true;
        try{CalendarJump.SelectedDate=day.ToDateTime(TimeOnly.MinValue);}
        finally{updatingPicker=false;}
        Tint(DayViewButton,calendarView==0);Tint(WeekViewButton,calendarView==1);Tint(MonthViewButton,calendarView==2);
        DatePage.Visibility=calendarView==0?Visibility.Visible:Visibility.Collapsed;
        DashboardWeekList.Visibility=calendarView==1?Visibility.Visible:Visibility.Collapsed;
        MonthPage.Visibility=calendarView==2?Visibility.Visible:Visibility.Collapsed;
        CalendarNew.Content=$"＋ Tarefa em {day:dd/MM}";
        if(calendarView==1){RenderSevenDays();return;}
        var rhythm=journal.ReadRhythm();var plan=journal.Plan();
        if(calendarView==0){DrawDatePage(day,rhythm,plan);return;}
        var first=new DateOnly(day.Year,day.Month,1);
        var start=Journal.CurrentWeekStart(first);
        var last=first.AddDays(DateTime.DaysInMonth(day.Year,day.Month)-1);
        var end=Journal.CurrentWeekStart(last).AddDays(6);
        var tasks=journal.TasksInRange(start,end);
        var marks=journal.CalendarMarks(start,end);
        var deadlines=journal.Projects().Where(p=>!p.Done).ToLookup(p=>p.Deadline);
        var activity=rhythm.Activity.ToLookup(x=>x.Day);
        WeekRangeLabel.Text=PtBr.TextInfo.ToTitleCase(first.ToString("MMMM yyyy",PtBr));
        WeekSummary.Text=$"{tasks.Count(t=>t.PlannedDate>=first && t.PlannedDate<=last)} em aberto   ·   {marks.Where(x=>x.Key>=first && x.Key<=last).Sum(x=>x.Value.Completed)} concluídas";
        CalendarCells.Children.Clear();MonthWeekNames.Children.Clear();
        foreach(string name in Weekdays){
            var header=Label(name.ToUpper(PtBr),12,"#637265",true,new(0,5,0,4));header.TextAlignment=TextAlignment.Center;
            MonthWeekNames.Children.Add(header);
        }
        for(int n=0;n<=end.DayNumber-start.DayNumber;n++)
        {
            var date=start.AddDays(n);
            bool outside=date.Month!=day.Month, today=date==shownToday;
            var list=tasks.Where(x=>x.PlannedDate==date).ToList();
            var info=marks.GetValueOrDefault(date)??new(0,false,0);
            var box=new StackPanel{Height=82,Margin=new(6,6,6,5)};
            var head=new DockPanel();
            var badges=Label((info.Note?"✎ ":"")+(info.Completed>0?$"✓{info.Completed}":""),11,AccentHex,true,Zero);
            DockPanel.SetDock(badges,Dock.Right);head.Children.Add(badges);
            head.Children.Add(Label(date.Day.ToString(),15,today?AccentHex:"#304539",true,Zero));box.Children.Add(head);
            var snippets=new List<(string Text,string Color)>();
            foreach(var due in deadlines[date])snippets.Add(("Prazo: "+due.Name,"#8F4931"));
            if(activity.Contains(date))
            {
                int mins=activity[date].Sum(x=>x.Minutes);
                snippets.Add((mins>0?$"• {TimeLabel(mins)} de foco":"• Estudo feito",AccentHex));
            }
            else if(plan!=null && date>=plan.Start && date>=shownToday && date.DayOfWeek!=DayOfWeek.Sunday)
                snippets.Add(("• Estudos",AccentHex));
            if(info.Reviews>0)snippets.Add(($"{info.Reviews} p/ revisar","#964B32"));
            snippets.AddRange(list.Select(t=>((t.Time is string h?h+" ":"")+t.Title,date<shownToday?"#93492D":"#284638")));
            for(int k=0;k<Math.Min(3,snippets.Count);k++)
            {
                var line=Label(k==2 && snippets.Count>3?$"+ {snippets.Count-2} itens":snippets[k].Text,12,snippets[k].Color,k==0,new(0,3,0,0));
                line.TextWrapping=TextWrapping.NoWrap;line.TextTrimming=TextTrimming.CharacterEllipsis;box.Children.Add(line);
            }
            var cell=Tile($"{date:dd/MM/yyyy} • {list.Count} tarefas • {info.Completed} concluídas",box,()=>SelectCalendarDay(date),
                today?SoftHex:outside?"#F2F2EF":date.DayOfWeek==DayOfWeek.Sunday?"#F7F3EA":"#FFFEFB",date==day||today?AccentHex:"#DBE3DB");
            cell.Tag=date;cell.Opacity=outside?.64:1;cell.BorderThickness=new(date==day?2:1);
            CalendarCells.Children.Add(cell);
        }
    }
    private Button DeadlineLink(PersonalProject project)=>Tile("Abrir projeto: "+project.Name,
        Label("Prazo   ·   "+project.Name+"   →",13,"#87482E",true,new(8)),()=>Assistant_Click(this,new()),"#FCF1E7");
    private DateOnly? draftDate;
    private readonly Dictionary<DateOnly,string> drafts=new();
    private void DrawDatePage(DateOnly day,Rhythm stats,StudyPlan? plan)
    {
        var db=journal!;
        if(draftDate!=day)
        {
            if(draftDate is DateOnly old) drafts[old]=DateTask.Text;
            DateTask.Text=drafts.GetValueOrDefault(day,"");draftDate=day;
        }
        if(loadedNoteDay!=day)NoteDate.SelectedDate=day.ToDateTime(TimeOnly.MinValue);
        if(loadedNoteDay!=day)throw new InvalidOperationException("Não foi possível abrir a página.");
        var todo=db.Tasks(day,"agenda");var done=db.Tasks(day,"done");
        DateProjects.Children.Clear();
        foreach(var due in db.Projects().Where(p=>!p.Done && p.Deadline==day))DateProjects.Children.Add(DeadlineLink(due));
        DateTasks.ItemsSource=todo;DateDone.ItemsSource=done;
        WeekRangeLabel.Text=LongDate(day)+" de "+day.Year;
        WeekSummary.Text=$"{todo.Count} em aberto   ·   {done.Count} concluídas";
        DateTaskTip.Text=todo.Count==0?"Lista livre. Adicione uma tarefa com Enter.":day<shownToday?"Pendências desta data. Concluir registra a ação hoje.":"Clique no título para editar ou no círculo para concluir.";
        DateDoneHeader.Text=done.Count==0?"":$"Concluídas em {day:dd/MM}";
        var activity=stats.Activity.Where(x=>x.Day==day).ToList();
        DateStudy.Children.Clear();
        if(plan!=null && day>=plan.Start && day.DayOfWeek!=DayOfWeek.Sunday && day>=shownToday)
        {
            var library=db.Readings(plan.CollectionId);
            var blocks=db.Cycle(plan,library,day,shownToday);var finished=db.CheckedBlocks(plan.CollectionId,day);
            if(day!=shownToday)DateStudy.Children.Add(Label("Previsão se concluir os blocos anteriores",12,"#57715D",false,new(0,3,0,5)));
            for(int i=0;i<blocks.Count;i++)
            {
                var row=blocks[i];var title=$"{(finished.ContainsKey(i)?"✓ ":"")}Bloco {i+1}   ·   {row.Action}   ·   {row.Material?.Subject??"livre"}";
                DateStudy.Children.Add(Tile(title,Label(title,13,AccentHex,true,new(8)),()=>{
                    selectedCollectionId=plan.CollectionId;trackDate=day;Studies_Click(this,new());SelectPlanDate();
                },SoftHex));
            }
        }
        if(activity.Count>0)
        {
            var names=db.FocusOptions();
            DateStudy.Children.Add(Label($"Registrado: {TimeLabel(activity.Sum(x=>x.Minutes))}  ·  {activity.Sum(x=>x.Pages)} págs.  ·  {activity.Sum(x=>x.Attempts)} questões  ·  {activity.Sum(x=>x.Reviews)} revisões",13,"#355541",true,new(0,8,0,4)));
            foreach(var group in activity.GroupBy(x=>x.SubjectId))
                DateStudy.Children.Add(Label((names.FirstOrDefault(x=>x.Id==group.Key)?.Name.Split("  ·  ")[0]??"Livre")+"  ·  "+TimeLabel(group.Sum(x=>x.Minutes)),13,"#526859",false,new(0,2,0,2)));
        }
        if(DateStudy.Children.Count==0)DateStudy.Children.Add(Label(day.DayOfWeek==DayOfWeek.Sunday?"Domingo livre.":"Sem estudos registrados.",13,"#55715F",false,Zero));
        var reviews=db.UpcomingSteps().Where(x=>x.Date==day).Select(x=>x.Id).Union(db.DueSpacedReviews(day).Where(x=>x.NextDate==day).Select(x=>x.PdfId)).Count();
        if(reviews>0)DateStudy.Children.Add(StudyAction($"{reviews} para revisar  →",()=>{Studies_Click(this,new());ShowStudyTab(2);}));
        DateMood.Visibility=day>shownToday?Visibility.Collapsed:Visibility.Visible;
        DateMood.Content=$"Humor: {stats.MoodText(day)}   →";
    }
    private void DateTask_KeyDown(object sender,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;DateTaskAdd_Click(sender,e);}}
    private void DateTaskAdd_Click(object sender,RoutedEventArgs e)=>Run(()=>{
        string text=DateTask.Text.Trim();var parts=text.Split(' ',2);string? hour=null;
        if(parts[0].Contains(':') && char.IsDigit(parts[0][0]))
        {
            if(!TimeOnly.TryParseExact(parts[0],["H:mm","HH:mm"],CultureInfo.InvariantCulture,DateTimeStyles.None,out var time))
            {DateTaskTip.Text="Horário inválido. Use 14:30.";return;}
            hour=time.ToString("HH:mm");text=parts.Length==2?parts[1].Trim():"";
        }
        if(text.Length==0){DateTaskTip.Text="Escreva a tarefa.";return;}
        journal!.AddTask(text,"Pessoal",CalendarDay,hour,shownToday);DateTask.Clear(); RenderWeek();DateTask.Focus();
    });
    private void OpenDateNote_Click(object sender,RoutedEventArgs e)=>Run(()=>{ SaveNote(); SetNavigation(DiaryNav);NoteText.Focus(); });
    private void OpenDateTrackers_Click(object sender,RoutedEventArgs e)=>Run(()=>{SaveNote();showYear=false;rhythmDay=CalendarDay;SetNavigation(RhythmNav);RefreshRhythm();RhythmScroll.ScrollToTop();});
    private void OpenDateHistory_Click(object sender,RoutedEventArgs e)=>Run(()=>{HistoryDate.SelectedDate=CalendarDay.ToDateTime(TimeOnly.MinValue);History_Click(sender,e);});
}
