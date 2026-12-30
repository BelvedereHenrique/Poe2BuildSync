using System.Net.Http;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using Poe2BuildSync.Crafting;
using Poe2BuildSync.Services;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace Poe2BuildSync;

public partial class PriceCheckView : System.Windows.Controls.UserControl
{
    private CancellationTokenSource? _request;
    private CancellationTokenSource? _itemArtwork;
    private CancellationTokenSource? _listingArtwork;
    private static readonly ItemIconService Icons = new();
    private PriceItem? _item;
    private MarketCheck? _result;
    internal bool HasItem => _item != null;
    internal string? ItemCopy { get; private set; }
    internal bool HasCurrentResult => _result != null && MarketLoader.Visibility != Visibility.Visible &&
        Stale.Visibility != Visibility.Visible && Review.Visibility != Visibility.Visible;
    internal FrameworkElement GuideFilter => _filterInputs.FirstOrDefault(x =>
        x.Min?.IsVisible == true && x.Filter.Group.StartsWith("stat:")).Min ?? (FrameworkElement)FilterScroll;
    private string? _league;
    private string? _requestedLeague;
    private readonly List<(PriceFilter Filter, CheckBox Selection, TextBox? Min, TextBox? Max, ComboBox? Option)> _filterInputs = [];
    private sealed record TradeOption(string Id, string Label);
    private readonly ComboBox _seller = new();
    private readonly ComboBox _currency = new();

    public PriceCheckView()
    {
        InitializeComponent();
        Filters.AddHandler(CheckBox.CheckedEvent,new RoutedEventHandler(FilterChanged));
        Filters.AddHandler(CheckBox.UncheckedEvent,new RoutedEventHandler(FilterChanged));
        Filters.AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler(FilterChanged));
        Filters.AddHandler(ComboBox.SelectionChangedEvent,new SelectionChangedEventHandler(FilterChanged));
        var ageTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        ageTimer.Tick += (_, _) =>
        {
            if (Results.ItemsSource is PriceListingCard[] cards)
                foreach (var card in cards) card.RefreshAge();
        };
        IsVisibleChanged += (_, _) =>
        {
            ageTimer.IsEnabled = IsVisible;
            if (IsVisible) return;
            if (MarketLoader.Visibility == Visibility.Visible)
                Status.Text = _result == null ? "Search interrupted. Press Enter to retry." :
                    "Search interrupted. Showing previous results.";
            _request?.Cancel();
            CancelArtwork(ref _itemArtwork);
            CancelArtwork(ref _listingArtwork);
        };
    }

    internal event Action<string, PriceItem, System.Windows.Media.ImageSource?>? ItemOpened;

    internal bool CanResume(string? raw, string leagueOverride) =>
        raw != null && raw == ItemCopy && _league != null && leagueOverride == _requestedLeague;

    internal async void ShowItem(string? raw, string leagueOverride, bool resume = false)
    {
        // Navigation can return to an edited search. A fresh game copy still starts over.
        if (resume && CanResume(raw, leagueOverride))
        {
            if (!IsVisible) return;
            Focus();
            if (ScannedIcon.Source == null && _itemArtwork == null) _ = ShowItemArtworkAsync(_item!);
            if (Results.ItemsSource is PriceListingCard[] cards && _listingArtwork == null)
                _ = ShowListingArtworkAsync(cards);
            return;
        }
        if (!BindItem(raw, leagueOverride)) return;
        // Move focus off the button that opened the item so Enter runs the default search.
        if (IsVisible) Focus();
        var opened = _item!;
        var artwork = ShowItemArtworkAsync(opened);
        if (_league == null) await LoadLeaguesAsync();
        await artwork;
        if (ReferenceEquals(opened, _item)) ItemOpened?.Invoke(raw!, opened, ScannedIcon.Source);
    }

    internal bool BindItem(string? raw, string leagueOverride)
    {
        _request?.Cancel();
        _request = null;
        MarketLoader.Visibility = Visibility.Collapsed;
        CancelArtwork(ref _itemArtwork);
        CancelArtwork(ref _listingArtwork);
        ScannedIcon.Source = null;
        ScannedIcon.Visibility = Visibility.Collapsed;
        _result = null;
        Results.ItemsSource = null;
        Summary.Text=SelectionCount.Text="";
        Stale.Visibility=UndoButton.Visibility=Review.Visibility=Visibility.Collapsed;
        _highlight=null;
        _undo=_fix=null;
        FilterScroll.ScrollToTop();
        MarketScroll.ScrollToTop();
        OpenTrade.Visibility = Visibility.Collapsed;
        Filters.Children.Clear();
        _filterInputs.Clear();
        var item = _item = raw == null ? null : PriceItem.Parse(raw);
        ItemCopy=item==null ? null : raw;
        _requestedLeague = leagueOverride;
        ResetButton.IsEnabled=item!=null;
        ItemName.Text = item?.Name ?? "Hover over an item and try again";
        ItemBase.Text = item?.BaseType == item?.Name ? "" : item?.BaseType ?? "";
        ItemStates.Text = string.Join("  ·  ",item?.States ?? []);
        ItemDefences.Children.Clear();
        foreach (var defence in item?.Defences() ?? [])
        {
            var stat = new TextBlock { Text = $"{defence.Name} {defence.Current}", Margin = new Thickness(0,0,12,0) };
            stat.Inlines.Add(new System.Windows.Documents.Run($" ({defence.AtTwenty})")
            {
                FontSize = 11, Foreground = (System.Windows.Media.Brush)FindResource("GoldBrush")
            });
            ItemDefences.Children.Add(stat);
        }
        ItemDefences.Visibility = ItemDefences.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ItemBase.Visibility = ItemBase.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ItemStates.Visibility = ItemStates.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = item == null ? "No English item text was copied." : "Choose the details that matter, then search. Prices are asking prices from online sellers.";
        _league = item != null && !string.IsNullOrWhiteSpace(leagueOverride) ? leagueOverride : null;
        SearchButton.IsEnabled = _league != null;
        LeagueName.Text = item == null ? "" : _league == null ? "Finding the current league…" : $"League · {_league}";
        if (item == null) return false;
        RebuildFilters(item);
        return true;
    }

    private async Task ShowItemArtworkAsync(PriceItem item)
    {
        var request = _itemArtwork = new CancellationTokenSource();
        try
        {
            var image = await Icons.GetAsync(item.BaseType,item.UniqueName,request.Token,item.Magic);
            if (_itemArtwork != request || request.IsCancellationRequested || image == null) return;
            ScannedIcon.Source = image;
            ScannedIcon.Visibility = Visibility.Visible;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        finally { if (_itemArtwork == request) _itemArtwork = null; request.Dispose(); }
    }

    private async Task ShowListingArtworkAsync(PriceListingCard[] cards)
    {
        var request = _listingArtwork = new CancellationTokenSource();
        try { await Task.WhenAll(cards.Select(card => card.LoadAsync(request.Token))); }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        finally { if (_listingArtwork == request) _listingArtwork = null; request.Dispose(); }
    }

    private static void CancelArtwork(ref CancellationTokenSource? request)
    {
        var active = request;
        request = null;
        active?.Cancel();
    }

    private void FillFilters(PriceItem item)
    {
        static string Group(PriceFilter filter) => filter.Group == "stat:rune" ? "Socket effects" :
            filter.Group.StartsWith("stat:") ? "Modifiers" : filter.Group switch
        {
            "req_filters" => "Requirements", "misc_filters" => "Miscellaneous", "pseudo" => "Pseudo filters",
            "map_filters" => "Endgame filters", _ => ""
        };
        var groups = item.Filters.ToLookup(Group);
        var more = AddSection(Filters, "More filters", false);
        var header = groups[""].Where(filter=>!filter.Numeric);
        foreach (var filter in header.OrderBy(filter => filter.Field switch
        {
            "category" => 0, "type" => 1, "name" => 2, "rarity" => 3, "quality" => 4, "ilvl" => 6, _ => 5
        })) AddFilter(more, filter);
        var stats = groups["Modifiers"].Concat(groups["Socket effects"]).ToArray();
        if (stats.Length > 0 || item.Unsearchable.Length > 0)
        {
            var toggle = new System.Windows.Controls.Button
            {
                FontSize = 12, MinHeight = 24, MinWidth = 82, Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(5, 0, 0, 0),
                ToolTip = "Toggle modifier and socket-effect filters"
            };
            int first = _filterInputs.Count;
            var modifiers = AddSection(Filters, "Modifiers", true, stats.Length > 0 ? toggle : null);
            if (stats.Any(f=>f.Numeric))
            {
                var bounds=new System.Windows.Controls.Primitives.UniformGrid
                    { Rows=1, Columns=2, Width=100, HorizontalAlignment=System.Windows.HorizontalAlignment.Right };
                foreach (var name in new[]{"Min","Max"})
                    bounds.Children.Add(new TextBlock { Text=name,FontSize=12,TextAlignment=TextAlignment.Center,
                        Foreground=(System.Windows.Media.Brush)FindResource("MutedBrush") });
                modifiers.Children.Add(bounds);
            }
            foreach (var filter in groups["Modifiers"]) AddFilter(modifiers, filter);
            if (groups.Contains("Socket effects"))
            {
                modifiers.Children.Add(new TextBlock
                {
                    Text = "Socket effects", FontWeight = FontWeights.SemiBold, Margin = new Thickness(1, 4, 0, 1)
                });
                foreach (var filter in groups["Socket effects"]) AddFilter(modifiers, filter);
            }
            var selections = _filterInputs.Skip(first).Select(input => input.Selection).ToArray();
            void RefreshToggle()
            {
                var caption = selections.Length > 0 && selections.All(selection => selection.IsChecked == true)
                    ? "Clear all" : "Enable all";
                toggle.Content = caption;
                System.Windows.Automation.AutomationProperties.SetName(toggle, caption + " affix filters");
            }
            foreach (var selection in selections)
            {
                selection.Checked += (_, _) => RefreshToggle();
                selection.Unchecked += (_, _) => RefreshToggle();
            }
            toggle.Click += (_, _) =>
            {
                bool enabled = selections.Any(selection => selection.IsChecked != true);
                foreach (var selection in selections) selection.IsChecked = enabled;
            };
            RefreshToggle();
            foreach (var modifier in item.Unsearchable)
                modifiers.Children.Add(new TextBlock
                {
                    Text = $"{modifier.Source} · {modifier.Text}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 1, 0, 1),
                    Foreground = (System.Windows.Media.Brush)FindResource("PendingBrush"),
                    ToolTip = "Visible on the item. No verified trade filter."
                });
        }

        var properties = groups[""].Where(filter=>filter.Numeric).ToArray();
        if (properties.Length > 0)
        {
            var panel = AddSection(more, "Item properties", true);
            foreach (var filter in properties.OrderBy(filter=>filter.Field=="quality" ? 0 : filter.Field=="ilvl" ? 2 : 1))
                AddFilter(panel, filter);
        }
        if (item.GrantedSkills.Length > 0)
        {
            var skills = AddSection(more, "Granted skills", true);
            foreach (var skill in item.GrantedSkills)
                skills.Children.Add(new TextBlock { Text = skill, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,3,0,3) });
        }
        foreach (var name in new[] { "Requirements", "Miscellaneous", "Endgame filters", "Pseudo filters" })
        {
            if (!groups.Contains(name)) continue;
            var panel = AddSection(more, name, name == "Pseudo filters");
            foreach (var filter in groups[name]) AddFilter(panel, filter);
        }
        var trade = AddSection(more, "Trade filters", false);
        AddPicker(trade, "Seller status", _seller,
        [
            new("available","Available"), new("securable","Instant buyout"), new("onlineleague","Online in this league"),
            new("online","Online"), new("any","Any")
        ]);
        AddPicker(trade, "Price currency", _currency,
            new[] { new TradeOption("", "Any currency"), new("exalted_divine", "Exalted or Divine") }
            .Concat(new[] { "exalted", "divine", "chaos", "aug", "transmute", "regal", "vaal", "alch", "annul", "mirror" }
                .Select(id => new TradeOption(id, TradeMarket.CurrencyName(id)))).ToArray());
    }

    private StackPanel AddSection(StackPanel parent, string title, bool open, System.Windows.Controls.Button? action = null)
    {
        var panel = new StackPanel { Margin = new Thickness(4,2,0,2) };
        parent.Children.Add(new Expander
        {
            Header = title, Content = panel, Tag = action, IsExpanded = open, Margin = new Thickness(0,4,0,0),
            Style = (Style)FindResource("PriceSection")
        });
        return panel;
    }

    private void AddPicker(StackPanel parent, string label, ComboBox input, TradeOption[] options)
    {
        var previous = input.SelectedValue as string;
        if (input.Parent is System.Windows.Controls.Panel oldParent) oldParent.Children.Remove(input);
        input.Style = (Style)FindResource("VariantPicker");
        input.DisplayMemberPath = nameof(TradeOption.Label);
        input.SelectedValuePath = nameof(TradeOption.Id);
        input.ItemsSource = options;
        input.SelectedValue = options.Any(option => option.Id == previous) ? previous : options[0].Id;
        System.Windows.Automation.AutomationProperties.SetName(input,label);
        parent.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0,5,0,3) });
        parent.Children.Add(input);
    }

    private void AddFilter(StackPanel panel, PriceFilter filter)
    {
        var caption = filter.Source == "Rune" && filter.Label.EndsWith(" (rune)",StringComparison.OrdinalIgnoreCase)
            ? filter.Label[..^" (rune)".Length] : filter.Label;
        var label = new TextBlock { Text = caption, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        if (filter.Source is { } source && source is not ("Explicit" or "Rune"))
            label.Inlines.InsertBefore(label.Inlines.FirstInline,new System.Windows.Documents.Run($"{source} · ")
            {
                Foreground = (System.Windows.Media.Brush)FindResource("PendingBrush"), FontSize = 12
            });
        if (filter.Source == "Rune") label.Foreground = (System.Windows.Media.Brush)FindResource("SocketText");
        if (filter.Perfect)
        {
            label.Foreground = (System.Windows.Media.Brush)FindResource("GoldBrush");
            label.FontWeight = FontWeights.SemiBold;
            label.Inlines.Add(new System.Windows.Documents.Run("  Perfect roll")
            {
                FontSize = 11, Foreground = (System.Windows.Media.Brush)FindResource("SuccessBrush")
            });
        }
        if (filter.AffixSide is { } side)
        {
            label.Inlines.InsertBefore(label.Inlines.FirstInline, new System.Windows.Documents.Run(side[..1] + " ")
            {
                FontSize = 10, FontWeight = FontWeights.Normal, ToolTip = side,
                Foreground = side == "Prefix" ? System.Windows.Media.Brushes.LightCoral : System.Windows.Media.Brushes.LightSkyBlue
            });
        }
        var selection = new CheckBox
        {
            Tag = filter, IsChecked = filter.Default, MinHeight = 22, Margin = new Thickness(0,1,0,1),
            Content = label, VerticalAlignment = VerticalAlignment.Center, Style = (Style)FindResource("PriceFilterCheck")
        };
        if (filter.Value is PriceOption current)
        {
            panel.Children.Add(selection);
            var input = new ComboBox
            {
                Style = (Style)FindResource("VariantPicker"), DisplayMemberPath = nameof(TradeOption.Label),
                SelectedValuePath = nameof(TradeOption.Id), ItemsSource = new TradeOption[] { new("true","Yes"), new("false","No") },
                SelectedValue = current.Option, Visibility = Visibility.Collapsed, Margin = new Thickness(24,0,4,4)
            };
            System.Windows.Automation.AutomationProperties.SetName(input,filter.Label);
            panel.Children.Add(input);
            selection.Checked += (_, _) => input.Visibility = Visibility.Visible;
            selection.Unchecked += (_, _) => input.Visibility = Visibility.Collapsed;
            _filterInputs.Add((filter, selection, null, null, input));
            return;
        }
        if (!filter.Numeric)
        {
            panel.Children.Add(selection);
            _filterInputs.Add((filter, selection, null, null, null));
            return;
        }

        var original = filter.Value as PriceRange;
        var min = Bound("Minimum", original?.Min);
        var max = Bound("Maximum", original?.Max);
        var bounds = new System.Windows.Controls.Primitives.UniformGrid
        {
            Rows = 1, Columns = 2, Width = 100, Margin = new Thickness(7,0,0,0),
            VerticalAlignment = VerticalAlignment.Center
        };
        bounds.Children.Add(min);
        bounds.Children.Add(max);
        var row = new DockPanel { MinHeight = 29, Margin = new Thickness(0,2,0,2) };
        DockPanel.SetDock(bounds,Dock.Right);
        row.Children.Add(bounds);
        row.Children.Add(selection);
        panel.Children.Add(row);
        _filterInputs.Add((filter, selection, min, max, null));

        TextBox Bound(string label, decimal? value)
        {
            var box = new TextBox
            {
                Tag = label.StartsWith("Min") ? "Min" : "Max",
                Text = value?.ToString(CultureInfo.InvariantCulture) ?? "",
                FontSize = 13, MinHeight = 25, Padding = new Thickness(3,2,3,2),
                Margin = new Thickness(0,0,4,0), ToolTip = label + (filter.PositiveText == null ? "" : " · Enter reductions as negative percentages") + " · Drag left or right, or click to type"
            };
            System.Windows.Automation.AutomationProperties.SetName(box, $"{label} · {filter.Label}");
            box.TextChanged += (_, _) => selection.IsChecked = true;
            EnableDrag(box, value ?? original?.Min ?? original?.Max ?? 0, filter.Group.StartsWith("stat:", StringComparison.Ordinal));
            return box;
        }
    }

    private async Task LoadLeaguesAsync()
    {
        using var request = new CancellationTokenSource();
        _request = request;
        try
        {
            var leagues = await TradeMarket.Leagues(request.Token);
            if (request.IsCancellationRequested || _request != request) return;
            _league = TradeMarket.DefaultLeague(leagues);
            SearchButton.IsEnabled = _league != null;
            LeagueName.Text = _league == null ? "Current league unavailable" : $"League · {_league}";
            if (_league == null) Status.Text += " Choose a specific league in Settings.";
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) when (TradeFailure(ex))
        {
            if (_request == request)
            {
                LeagueName.Text = "Current league unavailable";
                Status.Text = "Could not load the trade leagues. Scan again or choose a specific league in Settings.";
            }
        }
        finally { if (_request == request) _request = null; }
    }

    private void MarketLoader_VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        var spin = MarketLoader.IsVisible && SystemParameters.ClientAreaAnimation && TryFindResource("ReduceMotion") is not true
            ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.6)) { RepeatBehavior = RepeatBehavior.Forever }
            : null;
        OrbitRotation.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, spin);
    }

    private async void Search_Click(object sender, RoutedEventArgs e) =>
        await SearchAsync((league,filters,seller,currency,token)=>TradeMarket.CheckItem(league,filters,seller,currency,token));

    internal async Task SearchAsync(Func<string,PriceFilter[],string,string?,CancellationToken,Task<MarketCheck>> search)
    {
        ClearReview();
        var selected = new List<PriceFilter>();
        foreach (var input in _filterInputs.Where(input => input.Selection.IsChecked == true))
        {
            if (input.Option?.SelectedValue is string option)
            {
                selected.Add(input.Filter with { Value = new PriceOption(option) });
                continue;
            }
            if (input.Min == null || input.Max == null) { selected.Add(input.Filter); continue; }
            if (!TryBound(input.Min.Text, out var min) || !TryBound(input.Max.Text, out var max) || min > max)
            {
                Status.Text = "Check your filters.";
                bool reversed=TryBound(input.Min.Text,out var low) && TryBound(input.Max.Text,out var high) && low>high;
                ShowReview(input.Filter,reversed?"Minimum is higher than maximum.":"Enter a valid numeric range.",
                    reversed?"Swap values and retry":"Edit range",()=>
                    {
                        if (!reversed) { input.Min.Focus(); input.Min.SelectAll(); return; }
                        (input.Min.Text,input.Max.Text)=(input.Max.Text,input.Min.Text);
                        Search_Click(this,new RoutedEventArgs());
                    });
                return;
            }
            selected.Add(input.Filter with { Value = min == null && max == null && input.Filter.Group.StartsWith("stat:")
                ? null : new PriceRange(min, max) });
        }
        var league = _league;
        if (selected.Count == 0 || league == null)
        {
            Status.Text = "Choose a league and select at least one filter.";
            return;
        }
        _request?.Cancel();
        using var request = new CancellationTokenSource();
        _request = request;
        SearchButton.IsEnabled = false;
        Status.Text = "";
        MarketLoader.Visibility = Visibility.Visible;
        int submitted=_changes;
        try
        {
            var seller = _seller.SelectedValue as string ?? "available";
            var result = await search(league, selected.ToArray(),
                seller, _currency.SelectedValue as string, request.Token);
            if (request.IsCancellationRequested || _request != request) return;
            CancelArtwork(ref _listingArtwork);
            _result = result;
            Stale.Visibility=submitted==_changes?Visibility.Collapsed:Visibility.Visible;
            Summary.Text=PriceListingCard.Summarize(result.Listings);
            if (result.Total==0 && submitted==_changes) SuggestRelaxation();
            Status.Text = result.Total == 0 ? "No matching listings. Try fewer filters." :
                $"{result.Total:N0} matches · Showing {result.Listings.Length} priced listings in trade order.";
            var cards = result.Listings.Select(listing => new PriceListingCard(listing)).ToArray();
            Results.ItemsSource = cards;
            MarketScroll.ScrollToTop();
            MarketLoader.Visibility = Visibility.Collapsed;
            OpenTrade.Visibility = Visibility.Visible;
            _ = ShowListingArtworkAsync(cards);
            if (seller == "available" && result.Listings.Any(l => (l.BaseType ?? l.Base).EndsWith(" Tablet")))
            {
                try
                {
                    var saved = await Task.Run(() => ProjectStore.Tablets.CaptureTablets(result));
                    if (_result == result) Status.Text += $" · {saved} full-use samples saved for Tablet Analysis.";
                }
                catch (Exception ex)
                {
                    if (_result == result) Status.Text += $" Could not save Tablet samples. {ex.Message}";
                }
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) when (TradeFailure(ex))
        {
            if (_request == request && submitted==_changes && ex.Data[nameof(PriceFilter)] is PriceFilter problem)
            {
                Status.Text=_result==null?"Search blocked.":"Search blocked. Showing previous results.";
                ShowReview(problem,"No verified trade filter for this modifier.","Skip this filter and search",()=>
                {
                    var input=FindInput(problem);
                    if (input==null) return;
                    input.IsChecked=false;
                    SetUndo(()=>input.IsChecked=true);
                    Search_Click(this,new RoutedEventArgs());
                });
            }
            else if (_request == request) Status.Text = (ex is HttpRequestException
                ? "Official trade could not complete the search. Check the league or try again later."
                : ex.Message) + (_result == null ? "" : " Showing previous results.");
        }
        finally
        {
            if (_request == request)
            {
                MarketLoader.Visibility = Visibility.Collapsed;
                _request = null;
                SearchButton.IsEnabled = _league != null;
            }
        }
    }

    private static bool TryBound(string text, out decimal? bound)
    {
        bound = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite |
            NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out var parsed)) return false;
        bound = parsed;
        return true;
    }

    private static bool TradeFailure(Exception ex) =>
        ex is HttpRequestException or IOException or JsonException or KeyNotFoundException or
            NotSupportedException or InvalidOperationException or OperationCanceledException;

    private void OpenTrade_Click(object sender, RoutedEventArgs e)
    {
        if (_result == null) return;
        try { TradeMarket.Open(_result.Link); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        { Status.Text = "Windows couldn't open the trade search in your browser."; }
    }
}
