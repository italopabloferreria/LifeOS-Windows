using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using Plano2027.Core;

namespace Plano2027.App;

public partial class MainWindow
{
    private bool showYear;
    private int drawnYear;
    private readonly Dictionary<DateOnly,Button> pixels=new();
    private static string PixelColor(Rhythm stats,DateOnly day)=>stats.Details.TryGetValue(day,out var code)?
        Journal.Emotions[code-1].Color:MoodColors[stats.Moods.GetValueOrDefault(day)];

    private void YearToggle_Click(object sender,RoutedEventArgs e)=>Run(()=>{
        showYear=!showYear;RefreshRhythm();
        if(showYear)YearSheet.BringIntoView();else RhythmScroll.ScrollToTop();
    });

    private void YearChange_Click(object sender,RoutedEventArgs e)=>Run(()=>{
        int change=int.Parse((string)((Button)sender).Tag);
        ShowDay(change==0?shownToday:SelectedDay.AddYears(change));
    });
    private void PixelNote_Click(object sender,RoutedEventArgs e)=>Run(()=>{
        SaveNote();Diary_Click(sender,e);NoteDate.SelectedDate=SelectedDay.ToDateTime(TimeOnly.MinValue);
    });

    private void RenderYear(Rhythm stats)
    {
        YearSheet.Visibility=showYear?Visibility.Visible:Visibility.Collapsed;
        MonthSheet.Visibility=WeekStudySheet.Visibility=showYear?Visibility.Collapsed:Visibility.Visible;
        YearToggle.Content=showYear?"Fechar ano":"Ano em pixels";
        if(!showYear)return;
        var date=SelectedDay;
        int year=date.Year;
        if(drawnYear!=year)
        {
            pixels.Clear();YearPixels.Children.Clear();
            string[] months=["","J","F","M","A","M","J","J","A","S","O","N","D"];
            void Header(string text) {
                var label=Label(text,11,"#436252",true,Zero);
                label.HorizontalAlignment=HorizontalAlignment.Center;label.VerticalAlignment=VerticalAlignment.Center;
                YearPixels.Children.Add(label);
            }
            foreach(string month in months)Header(month);
            for(int row=1;row<=31;row++){
                Header(row.ToString());
                for(int column=1;column<=12;column++){
                    if(row>DateTime.DaysInMonth(year,column)){YearPixels.Children.Add(new Border());continue;}
                    var day=new DateOnly(year,column,row);
                    var button=new Button{Tag=day,Margin=new(1),Padding=Zero,MinWidth=0,MinHeight=0,Focusable=true};
                    button.Click+=(_,_)=>ShowDay(day);
                    pixels.Add(day,button);
                    YearPixels.Children.Add(button);
                }
            }
            drawnYear=year;
        }
        YearTitle.Text=$"Ano em pixels   ·   {year}";
        PrevYear.IsEnabled=year>1;NextYear.IsEnabled=year<shownToday.Year;
        PixelClear.IsEnabled=stats.Moods.ContainsKey(date);
        PixelDate.Text=$"{date:dd/MM/yyyy}  ·  {stats.MoodText(date)}";
        int filled=0;
        foreach(var (day,button) in pixels)
        {
            bool marked=stats.Moods.ContainsKey(day);
            if(marked)filled++;
            button.IsEnabled=day<=shownToday;
            button.Background=Brush(marked?PixelColor(stats,day):day>shownToday?"#ECEFEA":"#FFFFFF");
            button.BorderBrush=Brush(day==date?"#143D31":marked?"#788B80":"#A8B9AC");
            button.BorderThickness=new(day==date?2:1);
            var tip=$"{day:dd/MM/yyyy} · {(day>shownToday?"Data futura":stats.MoodText(day))}";
            button.ToolTip=tip;AutomationProperties.SetName(button,tip);
        }
        PixelChoices.Children.Clear();ScaleLegend.Children.Clear();
        StackPanel Legend(string title,string color)
        {
            var line=new StackPanel{Orientation=Orientation.Horizontal,Margin=new(4,6,6,6)};
            line.Children.Add(new Border{Background=Brush(color),Height=14,Width=14,CornerRadius=new(2),Margin=new(0,0,6,0)});
            line.Children.Add(Label(title,12,"#294738",true,Zero));return line;
        }
        for(int i=1;i<=Journal.Emotions.Length;i++)
        {
            int code=i;
            var item=Journal.Emotions[code-1];
            bool selected=stats.Details.GetValueOrDefault(date)==code;
            PixelChoices.Children.Add(Tile(item.Name,Legend(item.Name,item.Color),()=>{
                journal!.SetEmotion(date,code,shownToday);RefreshRhythm();
            },selected?SoftHex:"#FCFCF9",selected?AccentHex:"#DBE2D9"));
        }
        for(int level=1;level<=5;level++)ScaleLegend.Children.Add(Legend(MoodNames[level],MoodColors[level]));
        PixelSummary.Text=$"{filled} de {pixels.Count} dias registrados. Branco: sem registro. Cinza: data futura.";
    }
}
