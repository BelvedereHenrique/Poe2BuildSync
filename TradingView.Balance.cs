using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Poe2BuildSync.Trading;
using Button=System.Windows.Controls.Button;
using HorizontalAlignment=System.Windows.HorizontalAlignment;

namespace Poe2BuildSync;

public partial class TradingView
{
    private Candle[] _bars=[];
    private int _bar;
    private int _days;
    private int _page;
    private TimeZoneInfo _zone=TimeZoneInfo.Local;
    private DateOnly _today;
    private bool Hourly=>Period.SelectedIndex==3;
    private int _hour;
    private int LocalHour()=>TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,_zone).Hour;
    private Guid _movementId;
    private string ChartUnit=>Currency.SelectedItem as string ?? "Ex";
    private DateOnly LocalToday()=>DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,_zone).DateTime);

    private DateTimeOffset? ReadTime(string text,TimeZoneInfo zone)
    {
        if (!DateTime.TryParseExact(text.Trim(),TimeFormat,CultureInfo.InvariantCulture,DateTimeStyles.None,out var time) ||
            zone.IsInvalidTime(time) || zone.IsAmbiguousTime(time) || time.Year<2000 || time.Year>9998)
        {
            Notice("Use yyyy-MM-dd HH:mm and a valid, unambiguous local time.");
            return null;
        }
        var result=new DateTimeOffset(time,zone.GetUtcOffset(time));
        if (result>DateTimeOffset.UtcNow) {Notice("Choose a time no later than now.");return null;}
        return result;
    }

    private void Period_Changed(object sender,SelectionChangedEventArgs e)
    {
        if (_binding || _scope==null) return;
        Notice();
        _page=0;
        RenderBalance();
    }
    private void PageTime_Click(object sender,RoutedEventArgs e)
    {
        _page=Math.Max(0,_page+(sender==Earlier ? 1 : -1));
        RenderBalance();
    }
    private void RenderBalance(DateOnly? focus=null,int? hour=null)
    {
        if (_scope==null) return;
        var zoneId=_history.FirstOrDefault(e=>e.Movement)?.Zone;
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(zoneId ?? "",out _zone!)) _zone=TimeZoneInfo.Local;
        _today=LocalToday();
        _hour=LocalHour();
        int count=Period.SelectedIndex switch {1=>30,2=>8,3=>24,_=>7};
        _days=count==8 ? 7 : 1;
        var last=_days==1 ? _today : _today.AddDays(-((int)_today.DayOfWeek+6)%7);
        var start=last.AddDays(Hourly ? -_page : -(count-1+_page*count)*_days);
        Earlier.IsEnabled=start.Year>2000;
        Later.IsEnabled=_page>0;
        _bars=Candle.Build(_history,ChartUnit,_zone,start,count,_days,Hourly);
        _bar=Hourly ? hour ?? _hour : Math.Clamp(((focus ?? _today).DayNumber-start.DayNumber)/_days,0,count-1);
        Net.Text=$"{_bars[^1].Close:+0.######;-0.######;0} {ChartUnit}   net";
        var through=Hourly ? start : start.AddDays(count*_days-1);
        Summary.Text=$"{start:dd MMM yyyy} – {(through>_today ? _today : through):dd MMM yyyy}   ·   {_zone.Id}   ·   Starts at zero, excludes pending entries";
        ChartLegend.Text="Select a candle to see movements. The wick marks the high and low. The body runs from open to close.";
        DrawChart();
        ShowEntries();
    }
    private void Add_Click(object sender,RoutedEventArgs e)
    {
        if (Movement.IsVisible) return;
        Notice();
        _movementId=Guid.NewGuid();
        QuantityLabel.Text="Amount · "+ChartUnit;
        Quantity.Clear();
        Direction.SelectedIndex=0;
        Pending.IsChecked=false;
        var now=TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,_zone);
        WhenBox.Text=(_page==0 && (!Hourly || _bar==now.Hour) ? now.DateTime :
            _bars[_bar].Start.ToDateTime(new TimeOnly(Hourly ? _bar : 12,0))).ToString(TimeFormat,CultureInfo.InvariantCulture);
        Movement.Visibility=Visibility.Visible;
        Currency.IsEnabled=Period.IsEnabled=false;
        Quantity.Focus();
    }
    private void HideMovement_Click(object sender,RoutedEventArgs e)
    {
        Movement.Visibility=Visibility.Collapsed;
        Currency.IsEnabled=Period.IsEnabled=true;
        Notice();
    }
    private void SaveMovement_Click(object sender,RoutedEventArgs e)
    {
        if (!Movement.IsVisible) return;
        if (!Ask.Number(Quantity.Text,out var amount)) { Notice("Enter a positive amount and choose Received or Spent.");return; }
        if (ReadTime(WhenBox.Text,_zone) is not {} instant) return;
        var date=DateOnly.FromDateTime(instant.DateTime);
        if (date<_bars[0].Start || date>=_bars[^1].Start.AddDays(_days))
        { Notice("Choose a date in this period, or use the arrows to change periods.");return; }
        var entry=new TradeEntry(_movementId,1,Direction.SelectedIndex==0 ? EntryKind.Received : EntryKind.Spent,instant,
            new(amount,ChartUnit),Status:Pending.IsChecked==true ? FlowStatus.Pending : FlowStatus.Confirmed,Zone:_zone.Id);
        if (!Save(entry,_movementId)) return;
        HideMovement_Click(sender,e);
        RenderBalance(date,instant.Hour);
    }

    private void Chart_SizeChanged(object sender,SizeChangedEventArgs e)=>DrawChart();
    private void DrawChart()
    {
        if (_bars.Length==0 || Chart.ActualHeight<=0 || Chart.ActualWidth<150) return;
        var min=_bars.Min(b=>b.Low);
        var max=_bars.Max(b=>b.High);
        if (max==min) {max++; min--;}
        var h=Chart.ActualHeight-44;
        if (h<=0) return;
        double Y(decimal amount)=>10+h*(double)((max-amount)/(max-min));
        Chart.Children.Clear();
        ChartScale.Children.Clear();
        Chart.ColumnDefinitions.Clear();
        void Mark(decimal amount)
        {
            var label=Label(amount.ToString("0.####"),amount==0 ? "Gold" : "Muted",12);
            label.Width=64;
            label.TextWrapping=TextWrapping.NoWrap;
            label.TextTrimming=TextTrimming.CharacterEllipsis;
            label.ToolTip=amount.ToString();
            Canvas.SetTop(label,Y(amount)-8);
            ChartScale.Children.Add(label);
        }
        Mark(0);
        if (_bars.Any(b=>b.High!=0 || b.Low!=0))
        {
            if (Y(0)-Y(max)>18) Mark(max);
            if (Y(min)-Y(0)>18) Mark(min);
        }
        var axis=new Border { Background=Ink("GoldDim"),VerticalAlignment=VerticalAlignment.Top,Height=1,Margin=new Thickness(0,Y(0),0,0) };
        Grid.SetColumnSpan(axis,_bars.Length);
        Chart.Children.Add(axis);
        double width=Math.Clamp(Chart.ActualWidth/_bars.Length*.44,4,36);
        for (int i=0;i<_bars.Length;i++)
        {
            Chart.ColumnDefinitions.Add(new ColumnDefinition());
            var b=_bars[i];
            var color=Ink(b.Close>b.Open ? "Success" : b.Close<b.Open ? "Danger" : "Muted");
            var plot=new Grid {Width=Math.Max(4,Chart.ActualWidth/_bars.Length-4),Height=Chart.ActualHeight-4};
            void Line(double w,decimal low,decimal high) => plot.Children.Add(new Border
            {
                Background=color,Width=w,Height=Math.Max(2,Y(low)-Y(high)),VerticalAlignment=VerticalAlignment.Top,
                HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,Y(high),0,0)
            });
            Line(1,b.Low,b.High);
            Line(width,Math.Min(b.Close,b.Open),Math.Max(b.Close,b.Open));
            if (_bars.Length<=8 || i%(Hourly ? 4 : 5)==0 || i==_bars.Length-1)
            {
                var date=Label(Hourly ? $"{i:00}" : b.Start.ToString(_bars.Length>8 ? "dd" : "dd MMM"),i==_bar ? "Gold" : "Muted",12);
                date.VerticalAlignment=VerticalAlignment.Bottom;
                date.HorizontalAlignment=HorizontalAlignment.Center;
                plot.Children.Add(date);
            }
            int index=i;
            var button=ActionButton("",()=>{_bar=index;DrawChart();ShowEntries();});
            button.Content=plot;
            button.Padding=button.Margin=new Thickness(0);
            button.BorderThickness=new Thickness(0,0,0,2);
            button.BorderBrush=i==_bar ? Ink("Gold") : System.Windows.Media.Brushes.Transparent;
            button.Background=i==_bar ? Ink("NavActive") : System.Windows.Media.Brushes.Transparent;
            if (i==_bar) plot.Children.Insert(0,new Border {Height=1,VerticalAlignment=VerticalAlignment.Top,
                Background=Ink("GoldDim"),Margin=new Thickness(0,Y(0),0,0)});
            button.ToolTip=$"{b.Start:dd MMM}"+(Hourly ? $" {i:00}:00" : "")+$"   ·   {ChartUnit}\n{Describe(b)}";
            System.Windows.Automation.AutomationProperties.SetName(button,button.ToolTip.ToString());
            Grid.SetColumn(button,i);
            Chart.Children.Add(button);
        }
    }

    private static string Describe(Candle b)=>
        $"Open  {b.Open:0.######}     High  {b.High:0.######}     Low  {b.Low:0.######}     Close  {b.Close:0.######}";
    private void ShowEntries()
    {
        var b=_bars[_bar];
        PeriodTitle.Text=$"{b.Start:dd MMM}"+(Hourly ? $" {_bar:00}:00" : _days==7 ? $" – {b.Start.AddDays(6):dd MMM}" : "")+
            $"   ·   {b.Entries.Count(e=>e.Status==FlowStatus.Confirmed)} confirmed";
        Totals.Text=Describe(b)+"   "+ChartUnit;
        Entries.Children.Clear();
        if (b.Entries.Length==0) Entries.Children.Add(Label("No entries for this period. Choose + Movement to record a receipt or expense."));
        foreach (var e in b.Entries.Reverse())
        {
            var line=new DockPanel {Margin=new Thickness(0,2,0,2)};
            void Change(string title,FlowStatus status)
            {
                var op=Guid.NewGuid();
                var button=ActionButton(title,()=>
                {
                    if (Save(e with {Status=status,Revision=e.Revision+1},op)) { SyncListing(); RenderBalance(b.Start,_bar); }
                });
                DockPanel.SetDock(button,Dock.Right);
                line.Children.Add(button);
            }
            if (e.Status==FlowStatus.Pending)
            {
                Change("Confirm",FlowStatus.Confirmed);
                Change("Cancel",FlowStatus.Canceled);
            }
            if (e.Status==FlowStatus.Confirmed) Change("Reverse entry",FlowStatus.Corrected);
            var time=TimeZoneInfo.ConvertTime(e.At,_zone);
            var stamp=Label($"{time:dd MMM  HH:mm}    {e.Status}");
            if (_ledger==null && ActualWidth<710) DockPanel.SetDock(stamp,Dock.Top);
            else stamp.Width=215;
            line.Children.Add(stamp);
            var delta=e.AmountIn(ChartUnit);
            line.Children.Add(Label($"{delta:+0.######;-0.######} {ChartUnit}   {e.Name}",
                e.Status!=FlowStatus.Confirmed ? "Muted" : delta>0 ? "Success" : "Danger",14));
            Entries.Children.Add(line);
        }
    }
}
