using Poe2BuildSync.Crafting;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Button=System.Windows.Controls.Button;
using TextBox=System.Windows.Controls.TextBox;
using CheckBox=System.Windows.Controls.CheckBox;
using Brush=System.Windows.Media.Brush;
using Clipboard=System.Windows.Clipboard;
using UserControl=System.Windows.Controls.UserControl;
using Orientation=System.Windows.Controls.Orientation;

namespace Poe2BuildSync;

public partial class ProfitView : UserControl
{
    internal event Action? ScanRequested;
    internal Guid? CurrentDraft => _base==null ? null : _draftId;
    internal Func<string?>? LastInspection,LastCheck;
    internal Func<CancellationToken,Task<string>> Download=RollWeights.DownloadData;
    internal Func<string,PriceFilter[],CancellationToken,Action<DateTimeOffset>,Task<MarketCheck>> Search=
        (league,filters,token,wait)=>TradeMarket.CheckItem(league,filters,"available",null,token,wait);
    private string _league="";
    private Guid _profile;
    private ProjectStore? _store;
    private CancellationTokenSource? _work;
    private string? _data;
    private DateTimeOffset _fetched;
    private ItemSnapshot? _item;
    private SaleBase? _base;
    private bool _binding,_sample;
    private readonly Dictionary<string,TextBox> _prices=new();
    private readonly List<(PriceFilter Filter,CheckBox Check,TextBox? Box)> _filters=[];
    private const string Model="Waymark compares priced sandbox actions within the step and spending limits. Craft of Exile supplies modifier weights, the Well offer mix and Vaal outcomes. Estimates group similar rolls. Vaal cards share one forecast per omen choice. Checked modifiers count toward the sale price. Adjust special resale estimates above.";
    private sealed record Threshold(SaleTier Row)
    {
        public override string ToString() => $"At least {Row.Low}   ·   roll {Row.Low}–{Row.High}   ·   iLvl {Row.Level}";
    }

    public ProfitView()
    {
        InitializeComponent();
        IsVisibleChanged+=(_,_)=>{ if (!IsVisible) Abort(); };
        foreach (var box in new[]{Sell,Hit,Miss,Budget,LostHit,VaalUnchanged,VaalReroll,VaalEnchant,VaalSocket}) box.TextChanged+=PriceChanged;
        Depth.ItemsSource=new[]{1,2,3,4,5,6};
        Depth.SelectedItem=3;
        Depth.SelectionChanged+=PriceChanged;
        RiskLimit.ItemsSource=new[]{"0%","10%","25%","50%","75%","90%","100%"};
        RiskLimit.SelectionChanged+=PriceChanged;
        foreach (var box in new[]{MinLevel,MaxLevel,Sellers}) box.TextChanged+=FilterChanged;
    }

    internal void Configure(Guid profile,string league,ProjectStore store,string shortcut)
    {
        _store=store;
        Scan.Content="Scan  ·  "+shortcut;
        if (_profile!=profile || _league!=league)
        {
            Abort();
            CloseReview();
            _profile=profile;
            _league=league;
            _item=null;
            _base=null;
            _sample=false;
            _tree=null;
            _quotes.Clear();
            ClearComparisons();
            Bench.Visibility=SwitchMode.Visibility=NewItem.Visibility=Visibility.Collapsed;
            ImportBar.Visibility=Visibility.Visible;
            Workspace.Visibility=Visibility.Collapsed;
            Intro.Visibility=Visibility.Visible;
            Status.Text="Copy an item in PoE2 with Ctrl+Alt+C, then paste it here.";
        }
        LeagueName.Text=league.Length>0 ? league : "Choose a trade league";
        if (_base==null) LoadDrafts();
        RefreshControls();
    }

    private void RefreshControls()
    {
        bool busy=_work!=null;
        PasteUpgrade.Visibility=Show(_item!=null && _tree!=null && !_sample && _update==null);
        PasteUpgrade.IsEnabled=!busy;
        Workbench.IsEnabled=_update==null;
        Review.IsEnabled=!busy;
        Recovery.IsEnabled=!busy;
        SwitchMode.IsEnabled=CompareTargets.IsEnabled=_update==null;
        Check.IsEnabled=Solve.IsEnabled=_update==null;
        Cancel.Visibility=busy ? Visibility.Visible : Visibility.Collapsed;
        Solve.Visibility=_base?.Pool!=null && !busy && Workspace.Visibility==Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
        Check.Visibility=!busy && _base?.Name.Length>0 && !_sample ? Visibility.Visible : Visibility.Collapsed;
        Check.Content=_base?.Pool==null ? "Price item" : "Check market";
        AffixList.IsEnabled=!busy;
        Inspected.IsEnabled=LastInspection?.Invoke()!=null;
        CheckedItem.IsEnabled=LastCheck?.Invoke()!=null;
        RiskExample.IsEnabled=MagicExample.IsEnabled=Example.IsEnabled=Resume.IsEnabled=ImportBar.IsEnabled=Inputs.IsEnabled=Values.IsEnabled=!busy;
        NewItem.IsEnabled=Routes.IsEnabled=Comparison.IsEnabled=!busy;
        Repeat.IsEnabled=TryRoll.IsEnabled=!busy && Method.SelectedValue!=null;
    }

    private void Abort()
    {
        if (_work==null) return;
        _work.Cancel();
        _work=null;
        Status.Text="Cancelled. No currency spent.";
        if (_tree!=null && _forecast==null)
        {
            RefreshAdvice();
            UpdateForecast();
        }
        RefreshControls();
    }

    private async Task Run(Func<CancellationToken,Task> job)
    {
        if (_work!=null) return;
        using var cts=new CancellationTokenSource();
        _work=cts;
        RefreshControls();
        try { await job(cts.Token); }
        catch (OperationCanceledException) when(cts.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (_work==cts)
            {
                Status.Text=ex switch
                {
                    OperationCanceledException => "Request timed out. Try again.",
                    TradeQueryRejected rejected => rejected.Explanation,
                    _ => ex.Message
                };
                if (_tree!=null && _forecast==null)
                {
                    AdviceTitle.Text=ex is TradeQueryRejected ?
                        (Sell.Text.Length>0 ? "Trade rejected the upgrade search" : "Trade rejected the item search") :
                        "Couldn’t finish the comparison";
                    AdviceLabel.Text=ex is TradeQueryRejected { TooComplex:true } ?
                        "Too many filters. Untick a roll on the left and choose Check market." : Status.Text;
                }
            }
        }
        finally
        {
            if (_work==cts) { _work=null; RefreshControls(); }
        }
    }

    private void Cancel_Click(object sender,RoutedEventArgs e) => Abort();
    private void Scan_Click(object sender,RoutedEventArgs e) => ScanRequested?.Invoke();
    private async void Inspected_Click(object sender,RoutedEventArgs e) => await Import(LastInspection?.Invoke());
    private async void Checked_Click(object sender,RoutedEventArgs e) => await Import(LastCheck?.Invoke());
    private async void Paste_Click(object sender,RoutedEventArgs e)
    {
        try { await Import(Clipboard.GetText(),expectUpgrade:sender==PasteUpgrade); }
        catch (System.Runtime.InteropServices.ExternalException) { Status.Text="Clipboard busy. Copy the item and try again."; }
    }
    private void KeyPressed(object sender,System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key==Key.V && Keyboard.Modifiers==ModifierKeys.Control && e.OriginalSource is not TextBox)
        { e.Handled=true; Paste_Click(sender,e); }
        else if (e.Key==Key.Enter && e.OriginalSource is TextBox && Solve.IsVisible)
        { e.Handled=true; Solve_Click(sender,e); }
        else if (e.Key==Key.Z && Keyboard.Modifiers==ModifierKeys.Control && UndoRoll.IsVisible && UndoRoll.IsEnabled)
        { e.Handled=true; Undo_Click(sender,e); }
    }

    internal Task Import(string? raw,ForgeDraft? draft=null,bool expectUpgrade=false) => Run(async token=>
    {
        if (ItemSnapshot.Parse(raw) is not {} item || item.Rarity is not ("Rare" or "Magic" or "Normal" or "Unique"))
            throw new ArgumentException("Copy an English item with Ctrl+Alt+C, then try Paste item.");
        Status.Text="Reading modifier groups and roll weights…";
        var basis=new SaleBase(item.PriorityBase ?? "",null,"Unique items support sale comparisons only.");
        if (item.Rarity!="Unique")
        {
            try
            {
                if (_data==null || DateTimeOffset.UtcNow-_fetched>TimeSpan.FromHours(12))
                {
                    var downloaded=await Download(token);
                    token.ThrowIfCancellationRequested();
                    _data=downloaded;
                    _fetched=DateTimeOffset.UtcNow;
                }
                basis=await Task.Run(()=>ProfitCatalog.Read(item,_data),token);
            }
            catch (Exception ex) when (!token.IsCancellationRequested && ex is not OutOfMemoryException)
            {
                _data=null;
                basis=basis with {Note="Cannot load the roll pool. Import again to retry. "+ex.Message};
            }
        }
        token.ThrowIfCancellationRequested();
        if (basis.Pool is {} pool && pool.Targets.Length==0)
            basis=basis with {Pool=null,Note="No supported numeric targets on the available sides."};
        if (draft!=null && basis.Sandbox==null && draft.Steps.Length>0)
            throw new InvalidOperationException("Could not restore the sandbox. "+basis.Note);
        if (draft==null && ReviewUpgrade(item,basis,expectUpgrade)) return;
        Bind(item,basis,false,draft);
        if (_league.Length>0 && basis.Name.Length>0 && !_sample) await Research(token,reuse:draft==null);
    });

    private async void Example_Click(object sender,RoutedEventArgs e) => await ExampleCraft();

    private async void MagicExample_Click(object sender,RoutedEventArgs e) => await ExampleCraft(true);

    private async void RiskExample_Click(object sender,RoutedEventArgs e) => await ExampleCraft(risky:true);

    internal Task ExampleCraft(bool magic=false,bool risky=false) => Run(async token=>
    {
        // Deliberately small, auditable teaching example. It cannot reach the trade service.
        var life=new SaleFamily("life","+# to maximum Life",true,["life"],[new(1,2,10,19,9),new(60,1,140,159,1)]);
        var mana=new SaleFamily("mana","+# to maximum Mana",true,["mana"],[new(6,1,15,24,12)]);
        var cold=new SaleFamily("cold","+#% to Cold Resistance",false,["cold"],[new(14,2,11,15,7)]);
        var existing=new ForgeMod[] {new("acc",true,"+209 to Accuracy Rating",209,3),
            new("melee",false,"+2 to Level of all Melee Skills",2,2),new("str",false,"+29 to Strength",29,2)};
        var rarity=magic ? "Magic" : "Rare";
        SaleGrant[] grants=[];
        if (magic)
        {
            // Same amulet tier numbers as the catalogue. Keep example weights and prices isolated.
            life=life with {Tiers=[new(6,2,20,29,8),new(38,1,80,99,4),new(46,1,100,119,3)]};
            mana=mana with {Tiers=[new(16,1,25,34,11),new(46,1,80,89,7),new(54,1,90,104,6)]};
            grants=[new("Lesser Essence of the Body","life",6),new("Lesser Essence of the Mind","mana",16),
                new("Essence of the Body","life",38),new("Essence of the Mind","mana",46),
                new("Greater Essence of the Body","life",46),new("Greater Essence of the Mind","mana",54)];
        }
        var rules=new ForgeRules(new(rarity,magic ? [existing[2]] : existing),[life,mana,cold,
            new("acc","+# to Accuracy Rating",true,["acc"],[new(48,1,168,236,3)]),
            new("melee","+# to Level of all Melee Skills",false,["melee"],[new(41,1,2,2,2)]),
            new("str","+# to Strength",false,["str"],[new(66,1,28,30,2)])],grants,
            ForgeEquipment.For("1","Amulet",false,81,[
                new("body","#% increased Armour from Equipped Body Armour",true,["body"],[new(65,1,35,50,1)]),
                new("cdr","#% increased Cooldown Recovery Rate",false,["cdr"],[new(65,1,8,12,1)])],
                [new("vaal-dex","+# to Dexterity",false,["dex"],[new(1,1,10,15,1)])]));
        var pool=new SalePool("Azure Amulet",rarity,rules.Initial.Count(true),rules.Initial.Count(false),3,
            rules.OpenFamilies(),grants);
        Bind(null,new("Azure Amulet",pool,""){Sandbox=rules},true);
        // Illustrative prices, kept separate from real quotes and cache.
        void Illustrate(SaleFamily family,params decimal[] asks)
        {
            var sample=new SaleSample(new("Example","","",asks.Length,[],DateTimeOffset.UtcNow),asks);
            _asks.Add(new(family,family.Tiers.Last(),sample,"Example only"));
        }
        Illustrate(life,60,65,70,72,80);
        Illustrate(mana,11,12,14,16,19);
        Illustrate(cold,8,10,11,13,16);
        if (risky)
        {
            Sell.Text="50";
            Budget.Text="2";
            PriceHint.Text="Compare both routes, then try changing the budget. The example uses no trade requests.";
        }
        await Calculate(token);
    });

    private void Bind(ItemSnapshot? item,SaleBase basis,bool sample,ForgeDraft? draft=null)
    {
        var tree=basis.Sandbox is not {} rules ? null : draft==null ? new ForgeHistory(rules) : ForgeHistory.Restore(rules,draft);
        _binding=true;
        try
        {
            CloseReview();
            _confirmedSpend=draft?.ConfirmedSpend ?? 0;
            _item=item;
            _base=basis;
            _tree=tree;
            _choices=[];
            _suggested=null;
            _draftId=draft?.Id ?? Guid.NewGuid();
            _forecast=null;
            _scenario=null;
            _before=false;
            _sample=sample;
            ClearComparisons();
            AutoPick.IsChecked=draft?.AutoPick ?? (draft?.Target==null);
            if (draft?.Gamble==true) GambleRoute.IsChecked=true;
            else ConservativeRoute.IsChecked=true;
            MoreResearch.IsChecked=false;
            SearchOptions.Visibility=Show(!sample);
            MoreOptions.Visibility=Show(basis.Pool!=null);
            Comparisons.IsExpanded=SearchOptions.IsExpanded=Values.IsExpanded=false;
            Listings.Visibility=Show(!sample);
            Listings.IsExpanded=tree==null;
            InputScroll.ScrollToTop();
            RiskLimit.SelectedItem=(draft?.RiskPercent ?? 50)+"%";
            if (RiskLimit.SelectedIndex<0) RiskLimit.SelectedItem="50%";
            Intro.Visibility=Visibility.Collapsed;
            Workspace.Visibility=Visibility.Visible;
            Evidence.Children.Clear();
            Decision.Children.Clear();
            ItemName.Text=sample ? "Example amulet" : item!.Name;
            BaseName.Text=sample ? $"Azure Amulet   ·   {basis.Pool!.Rarity}   ·   iLvl 81" :
                $"{basis.Name}   ·   {item!.Rarity}   ·   iLvl {item.Level?.ToString() ?? "?"}";
            var pool=basis.Pool;
            Slots.Text=pool==null ? "Price comparison only" :
                $"{pool.Limit-pool.Prefixes} open prefix{(pool.Limit-pool.Prefixes==1?"":"es")}   ·   {pool.Limit-pool.Suffixes} open suffix{(pool.Limit-pool.Suffixes==1?"":"es")}";
            Recovery.Visibility=Show(tree==null);
            if (tree==null) LoadDrafts();
            Notice.Text=sample ? "Practice item   ·   Example prices" : pool==null ? basis.Note : "Check market to estimate this upgrade.";
            Values.Visibility=Materials.Visibility=TargetGroup.Visibility=Limits.Visibility=Rolls.Visibility=
                pool==null ? Visibility.Collapsed : Visibility.Visible;
            Scope.Visibility=ScopeLabel.Visibility=sample ? Visibility.Collapsed : Visibility.Visible;
            Target.ItemsSource=pool?.Targets;
            Target.SelectedIndex=pool!=null ? 0 : -1;
            if (draft?.Target is {} target && pool?.Targets.FirstOrDefault(t=>t.Id==target) is {} saved)
            {
                Target.SelectedItem=saved;
                if (Tier.Items.OfType<Threshold>().FirstOrDefault(t=>t.Row.Low==draft.Minimum) is {} threshold)
                    Tier.SelectedItem=threshold;
            }
            MinLevel.Text=item?.Level is int n ? Math.Max(1,n-10).ToString() : "1";
            MaxLevel.Text="100"; Sellers.Text="5";
            Rolls.IsExpanded=false;
            PoolRows.Children.Clear();
            PriceHint.Text=sample ? "Change prices and recalculate to see how the advice changes." :
                "Enter your own prices in Ex, then recalculate. Check market replaces them with asking prices.";
            Sell.Text=sample ? "10" : "";
            Hit.Text=sample ? "70" : "";
            Miss.Text=sample ? "2" : "0";
            Budget.Text=draft?.Budget ?? "";
            Depth.SelectedItem=3;
            foreach (var box in new[]{LostHit,VaalUnchanged,VaalReroll,VaalEnchant,VaalSocket}) box.Clear();
            ScenarioOptions.IsExpanded=false;
            Coverage.Text=sample ? "Illustrative pool. Try lowering On hit to 20 Ex, then recalculate." : Model;
            Limits.IsExpanded=false;
            _filters.Clear();
            Anchors.Children.Clear();
            if (item!=null)
                foreach (var f in item.Item.Filters.Where(f=>f.Group is "stat:explicit" or "stat:fractured" or "stat:desecrated" or "stat:crafted"))
                    AddAnchor(f);
            if (basis.Sandbox is {} model && item?.Rarity=="Rare")
            {
                // Fill up to two comparison slots with the strongest copied rolls.
                // The player can untick either before requesting a wider sample.
                int room=Math.Max(0,2-_filters.Count(f=>f.Check.IsChecked==true));
                foreach (var mod in model.Initial.Mods.Where(m=>!m.Crafted && m.Tier is 1 or 2)
                    .OrderBy(m=>m.Tier))
                {
                    if (room==0) break;
                    var match=_filters.FirstOrDefault(f=>f.Box!=null && f.Check.IsChecked!=true &&
                        f.Filter.RolledText==mod.Text);
                    if (match.Check==null) continue;
                    match.Check.IsChecked=true;
                    room--;
                }
            }
            RetainLabel.Visibility=_filters.Count==0 ? Visibility.Collapsed : Visibility.Visible;
            _prices.Clear();
            CostRows.Children.Clear();
            Materials.IsExpanded=false;
            if (pool!=null)
            {
                string currency=pool.Rarity switch {"Normal"=>"Orb of Transmutation","Magic"=>"Regal Orb",_=>"Exalted Orb"};
                Grade.ItemsSource=new[]{currency,"Greater "+currency,"Perfect "+currency};
                Grade.SelectedIndex=0;
                foreach (var key in ProfitPlanner.Materials(pool)) AddPrice(key);
            }
            if (basis.Sandbox is {} sandbox)
                foreach (var key in sandbox.Materials())
                    if (!_prices.ContainsKey(key)) AddPrice(key);
            Materials.Visibility=_prices.Count>0 ? Visibility.Visible : Visibility.Collapsed;
            SetCosts(null);
            ReportScroll.ScrollToTop();
            Status.Text=pool!=null ? "Check market to compare targets or enter your own prices in Advanced." :
                basis.Name.Length>0 ? "Check current asking prices for this item." : "A verified base is required for trade.";
        }
        finally { _binding=false; }
        StartBench();
    }

    private void AddAnchor(PriceFilter filter)
    {
        var row=new DockPanel {Margin=new(0,2,0,2)};
        var check=new CheckBox { VerticalAlignment=VerticalAlignment.Center,IsChecked=filter.Perfect ||
            filter.Field.Contains("to level of all",StringComparison.Ordinal) };
        AutomationProperties.SetName(check,filter.Label);
        DockPanel.SetDock(check,Dock.Left);
        row.Children.Add(check);
        TextBox? value=null;
        if (filter.Value is PriceRange {Min:{} min})
        {
            value=Field(filter.Label+" minimum",Format(min));
            var selected=value;
            value.TextChanged+=(_,_)=>{check.IsChecked=true; FilterChanged(selected,new());};
            DockPanel.SetDock(value,Dock.Right);
            row.Children.Add(value);
        }
        var label=Line(filter.Label);
        label.MouseLeftButtonUp+=(_,_)=>check.IsChecked=check.IsChecked!=true;
        check.Checked+=FilterChanged; check.Unchecked+=FilterChanged;
        row.Children.Add(label);
        Anchors.Children.Add(row);
        _filters.Add((filter,check,value));
    }

    private void AddPrice(string key)
    {
        var row=new DockPanel();
        var box=Field(key+" in Ex","");
        box.Width=80;
        box.TextChanged+=PriceChanged;
        DockPanel.SetDock(box,Dock.Right);
        row.Children.Add(box);
        row.Children.Add(Line(key));
        CostRows.Children.Add(row);
        _prices[key]=box;
    }

    private static TextBox Field(string name,string text)
    {
        var field=new TextBox {Width=66,Text=text,MaxLength=16,Tag="—",ToolTip=name};
        AutomationProperties.SetName(field,name);
        return field;
    }

    private static string Format(decimal amount)=>amount.ToString("0.########",CultureInfo.InvariantCulture);
    private static string DisplayCost(decimal amount)=>amount is >0 and <0.001m ? "<0.001" :
        amount.ToString(amount<1 ? "0.###" : "0.##",CultureInfo.InvariantCulture);
    private void SetCosts(ExchangeHour? rates)
    {
        foreach (var (key,box) in _prices)
        {
            decimal? value=_sample ? key switch
            {
                "Exalted Orb"=>1, "Greater Exalted Orb"=>2, "Perfect Exalted Orb"=>4,
                "Omen of Sinistral Exaltation"=>2, "Omen of Dextral Exaltation"=>3,
                "Omen of Greater Exaltation"=>3, "Chaos Orb"=>6, "Orb of Annulment"=>8,
                "Greater Essence of the Body"=>18, "Greater Essence of the Mind"=>14,
                "Essence of the Body"=>6, "Essence of the Mind"=>5,
                "Lesser Essence of the Body" or "Lesser Essence of the Mind"=>2,
                "Regal Orb"=>1, "Orb of Augmentation"=>0.2m,
                "Omen of Sinistral Coronation" or "Omen of Dextral Coronation"=>1,
                "Fracturing Orb"=>7, "Omen of Whittling"=>12,
                "Auric Gold"=>3, "Eternal Gold"=>8, "Vaal Orb"=>1,"Omen of Corruption"=>12,
                "Preserved Collarbone"=>2, "Ancient Collarbone"=>10,
                "Omen of Dextral Necromancy" or "Omen of Sinistral Necromancy"=>4,
                "Omen of Abyssal Echoes"=>6, "Omen of Light"=>8, _=>null
            } : Quote.Rate(rates,_league,key,"Exalted Orb");
            box.Text=value is >0 ? Format(value.Value) : "";
        }
        RateNote.Text=(_sample ? "Example rates." : rates==null ? "Enter costs or check market for rates." : rates.Stamp)+
            " Blank costs exclude that method. Check market replaces manual costs.";
        if (!_binding) RefreshMaterials();
    }

    private void Target_Changed(object sender,SelectionChangedEventArgs e)
    {
        Tier.ItemsSource=(Target.SelectedItem as SaleFamily)?.Tiers.OrderByDescending(t=>t.Low).Select(t=>new Threshold(t)).ToArray();
        Tier.SelectedIndex=0;
        if (!_binding && Rolls.IsExpanded) ShowRolls();
        FilterChanged(sender,e);
    }
    private void FilterChanged(object sender,RoutedEventArgs e)
    {
        if (_binding || _base==null) return;
        if (sender==Target || sender==Tier) AutoPick.IsChecked=false;
        ClearComparisons();
        Decision.Children.Clear();
        Evidence.Children.Clear();
        _forecast=null;
        _scenario=null;
        Trials.Children.Clear();
        SaveDraft();
        if (!_sample)
        {
            // Invalidating a quote is not a manual price override.
            _binding=true;
            try { Sell.Clear(); Hit.Clear(); }
            finally { _binding=false; }
        }
        RefreshAdvice();
        UpdateForecast();
        Status.Text=_sample ? "Recalculate with the new target." : "Filters changed. Check market again or enter your estimates.";
        if (_base.Pool!=null) Notice.Text=Status.Text;
    }
    private void PriceChanged(object sender,RoutedEventArgs e)
    {
        if (_binding || _base==null || _work!=null) return;
        if (sender==Hit || sender==Sell)
        {
            AutoPick.IsChecked=false;
            ClearComparisons();
        }
        else ClearComparisons(keepAsks:true);
        _forecast=null;
        _scenario=null;
        RefreshAdvice();
        UpdateForecast();
        Trials.Children.Clear();
        if (!_sample) Origin.Text="Virtual rolls only   ·   Check your price assumptions";
        if (sender==Budget || sender==RiskLimit) SaveDraft();
        Decision.Children.Clear();
        Status.Text="Values changed. Recalculate to compare the paths.";
        if (_base.Pool!=null) Notice.Text=Status.Text;
    }
}
