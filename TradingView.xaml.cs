using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Data.Sqlite;
using Poe2BuildSync.Crafting;
using Poe2BuildSync.Services;
using Poe2BuildSync.Trading;
using Listing=Poe2BuildSync.Trading.Listing;
using Button=System.Windows.Controls.Button;
using Clipboard=System.Windows.Clipboard;
using UserControl=System.Windows.Controls.UserControl;
using Brush=System.Windows.Media.Brush;

namespace Poe2BuildSync;

public partial class TradingView : UserControl
{
    private readonly TradeLedger? _ledger;
    private readonly Action<string> _copyText;
    private readonly DispatcherTimer _tick=new(){Interval=TimeSpan.FromSeconds(30)};
    private TradeScope? _scope;
    private Guid _profile;
    private string? _preference;
    private string _profileName="";
    private int _generation;
    private TradeEntry[] _history=[];
    private Listing? _selected;
    private MerchantItem? _item;
    private EntryKind _action;
    private bool _binding=true;
    private Guid _operation;
    private const string TimeFormat="yyyy-MM-dd HH:mm";
    internal Func<string?>? LastInspection;
    internal event Action? GuideRequested;
    internal bool BalanceOpen=>BalancePage.Visibility==Visibility.Visible;
    internal bool HasListing=>_selected!=null;
    internal TradeEntry[] Events=>_history;

    public TradingView():this(TradeLedger.Local) { }
    internal TradingView(TradeLedger? ledger,Action<string>? copyText=null)
    {
        _ledger=ledger;
        _copyText=copyText ?? Clipboard.SetText;
        InitializeComponent();
        InitialUnit.ItemsSource=Unit.ItemsSource=Currency.ItemsSource=Ask.Units.Keys.ToArray();
        InitialUnit.SelectedIndex=Currency.SelectedIndex=0;
        Cut.ItemsSource=Enumerable.Range(1,10).Select(n=>$"{n*5}%").ToArray();
        Cut.SelectedIndex=1;
        InitializeCompanion();
        SideValidate.Click+=(_,_)=>ValidationRequested?.Invoke();
        FlipPage.ValidateGame.Click+=(_,_)=>ValidationRequested?.Invoke();
        FlipPage.ShowFlips.Click+=(_,_)=>SetPage(false,flip:true);
        FlipPage.ScanTour.Click+=(_,_)=>ReplayRequested?.Invoke();
        FlipPage.RateGuideRequested+=()=>GuideRequested?.Invoke();
        Period.ItemsSource=new[]{"Last 7 days","Last 30 days","Last 8 weeks","Day by hour"};
        Direction.ItemsSource=new[]{"Received","Spent"};
        Period.SelectedIndex=Direction.SelectedIndex=0;
        _tick.Tick+=(_,_)=>Tick();
        IsVisibleChanged+=(_,_)=>{
            if (!IsVisible) { _tick.Stop(); _tourHost?.Stop(); }
            else if (_ledger!=null) { Tick(); _tick.Start(); }
        };
        _binding=false;
    }

    private Brush Ink(string key)=>(Brush)FindResource(key+"Brush");
    private static Visibility Show(bool visible)=>visible ? Visibility.Visible : Visibility.Collapsed;
    private void Notice(string text="")
    {
        Feedback.Text=text;
        Feedback.Visibility=Show(text.Length>0);
    }
    private TextBlock Label(string text,string color="Muted",int size=13) => new()
    {
        Text=text,Foreground=Ink(color),TextWrapping=TextWrapping.Wrap,FontSize=size,VerticalAlignment=VerticalAlignment.Center
    };
    private Button ActionButton(string text,Action click)
    {
        var button=new Button{Content=text,Padding=new Thickness(10,5,10,5),Margin=new Thickness(4,2,0,2)};
        if (text=="") button.Template=(ControlTemplate)FindResource("TradeButton");
        button.Click+=(_,_)=>click();
        return button;
    }

    internal void Forget()
    {
        _tourHost?.Stop();
        FlipPage.Reset();
        _generation++;
        ClearCompanion();
        _scope=null;
        _profile=Guid.Empty;
        _preference=null;
        _history=[];
        _selected=null;
        _snapshot=null;
        _item=null;
        _bars=[];
        _page=0;
        ChartScale.Children.Clear();
        Workspace.Visibility=ChooseLeague.Visibility=Visibility.Collapsed;
        Movement.Visibility=Visibility.Collapsed;
        Currency.IsEnabled=Period.IsEnabled=true;
        Currency.SelectedIndex=Period.SelectedIndex=0;
        LeagueName.Clear();
        ShowClosed.IsChecked=false;
        ListingList.Children.Clear();
        History.Children.Clear();
        Entries.Children.Clear();
        Chart.Children.Clear();
        Notice();
    }

    internal async void Open(Guid profile,string name,string league)
    {
        if (_ledger==null) return;
        _profileName=name;
        if (_profile==profile && _preference==league && _scope!=null)
        {
            ContextLabel.Text=$"{name}   ·   {_scope.League}   ·   PC";
            Inspected.Visibility=Show(LastInspection?.Invoke()!=null);
            Tick();
            return;
        }
        Forget();
        _profile=profile;
        _preference=league;
        if (string.IsNullOrWhiteSpace(league))
        {
            ContextLabel.Text=name+"   ·   PC";
            ChooseLeague.Visibility=Visibility.Visible;
            Notice("Looking up the current league. You can also enter its name here.");
            int generation=_generation;
            try
            {
                var leagues=await TradeMarket.Leagues(CancellationToken.None);
                if (generation!=_generation || _scope!=null || LeagueName.Text.Length>0) return;
                league=TradeMarket.DefaultLeague(leagues) ?? "";
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or KeyNotFoundException or
                InvalidOperationException or OperationCanceledException)
            {
                if (generation==_generation && _scope==null) Notice("Enter your league name to work offline.");
                return;
            }
        }
        UseLeague(league);
    }
    private void League_Click(object sender,RoutedEventArgs e)=>UseLeague(LeagueName.Text.Trim());
    private void UseLeague(string league)
    {
        if (_ledger==null) return;
        if (string.IsNullOrWhiteSpace(league)) { Notice("Enter a league name."); return; }
        _generation++;
        _scope=new(_profile,league);
        ContextLabel.Text=$"{_profileName}   ·   {league}   ·   PC";
        ChooseLeague.Visibility=Visibility.Collapsed;
        Workspace.Visibility=Visibility.Visible;
        SetPage(false);
        try
        {
            _history=_ledger.Read(_scope);
            if (_ledger==TradeLedger.Local && ProjectStore.Tablets.Exists) _snapshot=ProjectStore.Tablets.Latest();
        }
        catch (Exception ex) when (StoreError(ex)) { StorageNotice(ex); }
        ListListings();
        if (Listings().FirstOrDefault(l=>l.Active) is {} first) SelectListing(first);
        else NewListing();
        RunWhenReady();
    }
    private static bool StoreError(Exception ex)=>ex is SqliteException or IOException or InvalidDataException or
        UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException;
    private void StorageNotice(Exception ex)
    {
        Notice(ex switch
        {
            InvalidOperationException or InvalidDataException when ex.Message.StartsWith("This ") => ex.Message,
            SqliteException {SqliteErrorCode:5 or 6} => "History is busy. Keep your edits and try again.",
            _=>"Could not access trading history. Your draft is still here. Check local storage before retrying."
        });
    }
    private bool Save(TradeEntry entry,Guid operation)
    {
        if (_scope==null || _ledger==null) return false;
        try
        {
            _ledger.Append(_scope,entry,operation);
            _history=_ledger.Read(_scope);
            Notice();
            return true;
        }
        catch (Exception ex) when (StoreError(ex)) { StorageNotice(ex); return false; }
    }

    private void Page_Click(object sender,RoutedEventArgs e)
    {
        if (_scope==null) return;
        SetPage(sender==BalanceTab || sender==SideBalance,sender==JournalTab || sender==FullDesk,
            sender==FlipTab || sender==SideFlip);
        GuideRequested?.Invoke();
    }
    private void SetPage(bool balance,bool journal=false,bool flip=false)
    {
        Notice();
        bool compact=Compact;
        if (Scanning) FlipPage.EndScan();
        Companion.Visibility=Visibility.Collapsed;
        DeskHeader.Visibility=Visibility.Visible;
        BalancePage.Visibility=Show(balance);
        JournalPage.Visibility=Show(journal);
        ListingsPage.Visibility=Show(!balance && !journal && !flip);
        if (flip && _scope!=null) FlipPage.Open(_scope,_ledger==TradeLedger.Local);
        FlipPage.Visibility=Show(flip);
        FlipTab.BorderBrush=flip ? Ink("Gold") : System.Windows.Media.Brushes.Transparent;
        DeskTour.ToolTip=flip ? "Walk through Market Flip":"Walk through Trading with sample items and prices";
        BalanceTab.BorderBrush=balance ? Ink("Gold") : System.Windows.Media.Brushes.Transparent;
        JournalTab.BorderBrush=journal ? Ink("Gold") : System.Windows.Media.Brushes.Transparent;
        ListingsTab.BorderBrush=balance || journal || flip ? System.Windows.Media.Brushes.Transparent : Ink("Gold");
        if (balance) RenderBalance();
        if (journal) RenderJournal();
        if (compact) { ResetCard(); Resized?.Invoke(); }
    }
    private IEnumerable<Listing> Listings()=>_history.Where(e=>e.InListings).GroupBy(e=>e.Id)
        .Select(g=>new Listing(g.OrderBy(e=>e.Revision).ToArray())).OrderByDescending(l=>l.Last.Sequence);
    private void Closed_Click(object sender,RoutedEventArgs e)=>ListListings();
    private void ListListings()
    {
        ListingList.Children.Clear();
        foreach (var listing in Listings().Where(l=>l.Active || ShowClosed.IsChecked==true))
        {
            var last=listing.Last;
            var content=new StackPanel();
            content.Children.Add(Label(last.Name,listing.Active ? "Text" : "Muted",15));
            var amount=Label($"{last.Price.Label}   ·   {(listing.Active ? Listing.Age(listing.Since,DateTimeOffset.UtcNow) : "Inactive")}",
                listing.Active ? "Gold" : "Muted");
            amount.Margin=new Thickness(0,4,0,3);
            content.Children.Add(amount);
            content.Children.Add(Label($"{last.Base}   #{last.Code}".Trim(),"Muted",12));
            var button=ActionButton("",()=>{Notice(); SelectListing(listing); GuideRequested?.Invoke();});
            button.Content=content;
            button.HorizontalContentAlignment=System.Windows.HorizontalAlignment.Stretch;
            button.BorderThickness=new Thickness(2,0,0,0);
            button.Padding=new Thickness(12,9,10,9);
            button.Margin=new Thickness(0,0,0,2);
            bool active=_selected?.Last.Id==last.Id;
            button.BorderBrush=active ? Ink("Gold") : Ink("Panel");
            button.Background=active ? Ink("NavActive") : Ink("Panel");
            ListingList.Children.Add(button);
        }
        if (ListingList.Children.Count==0)
            ListingList.Children.Add(new Border { Padding=new Thickness(14),Child=Label("No active listings for this character and league.") });
    }

    private void Tick()
    {
        if (_scope==null) return;
        if (Compact) { SideTick(); return; }
        if (FlipPage.IsVisible) return;
        if (_rate is { Current:false } && _selected is {Active:true}) Reprice();
        if (BalanceOpen)
        {
            if (_today!=LocalToday() || Hourly && _hour!=LocalHour()) RenderBalance();
            return;
        }
        if (_selected!=null)
        {
            UpdateClocks(_selected);
        }
        ListListings();
    }
    private void Track_Click(object sender,RoutedEventArgs e)
    {
        if (Editor.IsVisible) { NameBox.Focus(); return; }
        Notice();
        NewListing();
        GuideRequested?.Invoke();
    }
    private void NewListing()
    {
        _selected=null;
        _item=null;
        _operation=Guid.NewGuid();
        Editor.Visibility=Visibility.Visible;
        Detail.Visibility=Visibility.Collapsed;
        Inspected.Visibility=Show(LastInspection?.Invoke()!=null);
        NameBox.Clear();
        BaseLabel.Text="";
        InitialAmount.Clear();
        InitialUnit.SelectedIndex=0;
        InitialLot.Text="1";
        Flexible.IsChecked=KnowStart.IsChecked=false;
        ListingTime.Visibility=Visibility.Collapsed;
        Matches.Children.Clear();
        StartTracking.Content="Start tracking";
        DetailsScroll.ScrollToHome();
        ListListings();
    }
    private void Start_Click(object sender,RoutedEventArgs e)
    {
        ListingTime.Visibility=Show(KnowStart.IsChecked==true);
        ListedAt.Text=DateTime.Now.ToString(TimeFormat,CultureInfo.InvariantCulture);
    }
    private void Paste_Click(object sender,RoutedEventArgs e)
    {
        try { LoadItem(Clipboard.GetText()); }
        catch (ExternalException) { Notice("Clipboard busy. Try again."); }
    }
    private void Inspected_Click(object sender,RoutedEventArgs e)=>LoadItem(LastInspection?.Invoke() ?? "");
    internal void LoadItem(string raw)
    {
        if (MerchantItem.Parse(raw) is not {} item) { Notice("Copy an English item in PoE2, then choose Paste item."); return; }
        NewListing();
        _item=item;
        NameBox.Text=item.Name;
        BaseLabel.Text=item.Base;
        if (item.Price is {} price)
        {
            InitialAmount.Text=price.AmountText;
            InitialUnit.SelectedItem=price.Unit;
            InitialLot.Text=price.Lot.ToString();
            Flexible.IsChecked=price.Negotiable;
            Notice();
        }
        else Notice("No single supported price note. Enter the price, currency and lot size.");
        foreach (var match in Listings().Where(l=>l.Active && l.Last.Fingerprint==item.Fingerprint))
        {
            if (Matches.Children.Count==0)
            {
                Matches.Children.Add(Label("Possible matches · Open an existing listing or track another copy.","Gold"));
                StartTracking.Content="Track separately";
            }
            var last=match.Last;
            Matches.Children.Add(ActionButton($"#{last.Code}   {last.Price.Label}   ·   {last.At.ToLocalTime():dd MMM HH:mm}",
                ()=>{ Notice(); SelectListing(match); GuideRequested?.Invoke(); }));
        }
    }

    private void SaveListing_Click(object sender,RoutedEventArgs e)
    {
        if (_scope==null || _selected!=null) return;
        if (string.IsNullOrWhiteSpace(NameBox.Text) || !Ask.Number(InitialAmount.Text,out var value) ||
            !int.TryParse(InitialLot.Text,out int lot) || InitialUnit.SelectedItem is not string unit)
        { Notice("Enter a listing name, positive price and whole lot size."); return; }
        var price=new Ask(value,unit,lot,Flexible.IsChecked==true);
        if (!price.Valid) { Notice("Use a positive lot size. Bulk prices need a whole amount."); return; }
        DateTimeOffset? listed=null;
        if (KnowStart.IsChecked==true)
        {
            listed=ReadTime(ListedAt.Text,TimeZoneInfo.Local);
            if (listed==null) return;
        }
        var row=new TradeEntry(_operation,1,EntryKind.Start,DateTimeOffset.UtcNow,price,NameBox.Text.Trim(),
            _item?.Base ?? "",_item?.Fingerprint ?? "",Listed:listed);
        if (Save(row,_operation)) { SelectListing(Listings().First(l=>l.Last.Id==row.Id)); GuideRequested?.Invoke(); }
    }

    private void UpdateClocks(Listing listing)
    {
        var end=listing.Active ? DateTimeOffset.UtcNow : listing.Last.At;
        string elapsed=listing.First.Listed is {} actual ? "Listed for  "+Listing.Age(actual,end) :
            "Tracked for  "+Listing.Age(listing.First.At,end);
        Clocks.Text=$"{elapsed}       ·       At this price  {Listing.Age(listing.Since,end)}";
    }

    private void SelectListing(Listing listing)
    {
        _selected=listing;
        _chosen=null;
        _confirming=null;
        _rate=null;
        _item=null;
        var last=listing.Last;
        Detail.Visibility=Visibility.Visible;
        Editor.Visibility=Confirmation.Visibility=Visibility.Collapsed;
        ListingName.Text=last.Name;
        Subtitle.Text=string.Join("   ·   ",new[]{last.Base,"#"+last.Code,listing.Active ? "Tracking" : "Inactive",
            last.Previous is Guid prior ? "Relisted from #"+prior.ToString("N")[..6].ToUpperInvariant() : ""}
            .Where(s=>s.Length>0));
        CurrentAsk.Text=last.Price.Label;
        UpdateClocks(listing);
        History.Children.Clear();
        foreach (var e in listing.Events.Reverse())
        {
            string action=e.Kind switch { EntryKind.Start=>"Tracked",EntryKind.Stop=>"Stopped",EntryKind.Change=>"Changed",
                EntryKind.Relist=>"Relisted",EntryKind.Sale=>e.Status==FlowStatus.Corrected ? "Sale reversed" : "Sold",_=>"Rechecked" };
            if (e.Evidence==MerchantEditor.SubmissionEvidence) action="Submitted";
            var line=new DockPanel {Margin=new Thickness(0,4,0,4)};
            var price=Label(e.Price.Label,"Text",14);
            if (e.Evidence.Length>0) price.ToolTip=e.Evidence;
            if (e.Kind==EntryKind.Change && e.Price.Unit==listing.First.Price.Unit &&
                e.Price.Lot==listing.First.Price.Lot)
            {
                var change=(e.Price.Amount/listing.First.Price.Amount-1)*100;
                action+=$"   {change:+0.##;-0.##;0}% from start";
            }
            DockPanel.SetDock(price,Dock.Right);
            line.Children.Add(price);
            line.Children.Add(Label($"{e.At.ToLocalTime():dd MMM yyyy   HH:mm}     {action}"));
            History.Children.Add(line);
        }
        Pricing.Visibility=StopTracking.Visibility=MarkSale.Visibility=Show(listing.Active);
        Relist.Visibility=Show(last.Kind==EntryKind.Stop && !_history.Any(e=>e.Previous==last.Id));
        TimelineHeading.IsEnabled=Pricing.IsEnabled=true;
        ListListings();
        if (listing.Active) SetupPricing(last.Price);
        DetailsScroll.ScrollToHome();
    }
}
