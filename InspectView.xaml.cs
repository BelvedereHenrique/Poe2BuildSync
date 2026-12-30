using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Poe2BuildSync.Crafting;
using Poe2BuildSync.Services;
using Brush=System.Windows.Media.Brush;
using Brushes=System.Windows.Media.Brushes;
using Button=System.Windows.Controls.Button;
using UserControl=System.Windows.Controls.UserControl;
using HorizontalAlignment=System.Windows.HorizontalAlignment;

namespace Poe2BuildSync;

public partial class InspectView : UserControl
{
    private static readonly ItemIconService Icons=new();
    private InspectSession _session=new();
    private readonly Dictionary<string,bool> _directions=[];
    private string _key="F8";
    private CancellationTokenSource? _artwork;
    private ItemSnapshot? _displayed;
    private bool _loadIcons;
    internal event Action<ItemSnapshot>? PriceRequested,CompareRequested,ReviewRequested;
    internal event Action<ItemSnapshot>? ProfitRequested;
    internal Func<string?>? LastCheck;
    internal bool Pinned => _session.Pinned;
    internal bool HasItem => _session.Current!=null;

    public InspectView()
    {
        InitializeComponent();
        InitializePriorities();
        Scale.ItemsSource=new[]{"This tier","All tiers","At item level"};
        Scale.SelectedIndex=0;
        IsVisibleChanged+=(_,_) =>
        {
            if (IsVisible) Render();
            else _artwork?.Cancel();
        };
    }

    internal void Connect(InspectSession session,string key,bool loadIcons=true)
    {
        _session.Changed-=Render;
        _session.Priorities.Changed-=RefreshPriorities;
        _session=session;
        _session.Changed+=Render;
        _session.Priorities.Changed+=RefreshPriorities;
        _loadIcons=loadIcons;
        SetKey(key);
    }

    internal void Disconnect()
    {
        _session.Changed-=Render;
        _session.Priorities.Changed-=RefreshPriorities;
        _artwork?.Cancel();
    }

    internal void SetKey(string key)
    {
        _key=key;
        Instructions.Text=$"Hover an item in PoE2 and press {key}. On desktop, copy with Ctrl+Alt+C and choose Paste item for tiers and roll ranges.";
        Render();
    }

    private void Paste_Click(object sender,RoutedEventArgs e)
    {
        try { _session.Read(System.Windows.Clipboard.GetText()); }
        catch (System.Runtime.InteropServices.ExternalException) { _session.Read(null); }
    }

    private void Recent_Click(object sender,RoutedEventArgs e) => _session.Read(LastCheck?.Invoke());
    private void Same_Click(object sender,RoutedEventArgs e) => _session.Accept(true);
    private void Fresh_Click(object sender,RoutedEventArgs e) => _session.Accept(false);
    private void Keep_Click(object sender,RoutedEventArgs e) => _session.Keep();
    private void Pin_Click(object sender,RoutedEventArgs e) => _session.TogglePin();
    private void Review_Click(object sender,RoutedEventArgs e)
    {
        if (_session.Pending==null && _session.Current is { Potential.Armour:true } item)
            ReviewRequested?.Invoke(item);
    }
    private void Profit_Click(object sender,RoutedEventArgs e)
    {
        if (_session.Current is {} item) ProfitRequested?.Invoke(item);
    }
    private void Price_Click(object sender,RoutedEventArgs e)
    {
        if (_session.Current is {} item) PriceRequested?.Invoke(item);
    }
    private void Compare_Click(object sender,RoutedEventArgs e)
    {
        if (_session.Current is {} item) CompareRequested?.Invoke(item);
    }
    private void Scale_Changed(object sender,SelectionChangedEventArgs e)
    {
        if (_session.Current is {} item) RenderRows(item);
    }
    private Brush Ink(string name)=>(Brush)FindResource(name);
    private static Visibility When(bool value)=>value ? Visibility.Visible : Visibility.Collapsed;

    private void Render()
    {
        if (!IsVisible) return;
        var item=_session.Current;
        Recent.Visibility=When(LastCheck?.Invoke()!=null);
        Notice.Text=_session.Notice ?? "";
        Notice.Visibility=When(_session.Notice!=null);
        Empty.Visibility=When(item==null);
        Header.Visibility=Footer.Visibility=When(item!=null);
        Diff.Visibility=When(_session.Changes.Length>0);
        Changes.Text=string.Join("\n",_session.Changes);
        Pending.Visibility=When(_session.Pending!=null);
        Footer.IsEnabled=_session.Pending==null;
        if (_session.Pending is {} candidate && item!=null)
        {
            bool comparable=item.CanCompare(candidate);
            Question.Text=comparable ? $"Same item after crafting? Compare {candidate.Name} with the pinned copy." :
                $"{candidate.Name} differs in base, class or item level. Replace the pinned item?";
            Same.Visibility=When(comparable);
        }
        Pin.Content=Pinned ? "Unpin" : "Pin item";
        Hint.Text=Pinned ? $"Pinned   ·   Press {_key} over the item after crafting, or paste its new text." :
            $"Hover an item in PoE2 and press {_key}   ·   Ctrl+Alt+C copies advanced details.";
        if (!ReferenceEquals(_displayed,item))
        {
            _artwork?.Cancel();
            _displayed=item;
            Icon.Source=null;
            if (!Pinned || item==null || _session.Changes.Length==0)
            {
                _directions.Clear();
                UniquePanel.IsExpanded=BasisPanel.IsExpanded=ProjectionPanel.IsExpanded=false;
                Potential.IsExpanded=Pool.IsExpanded=false;
                Scroll.ScrollToTop();
                Scale.SelectedIndex=0;
            }
        }
        Rows.Children.Clear();
        RenderEquipment(item);
        UniquePanel.Visibility=Visibility.Collapsed;
        RenderPotential(item?.Potential);
        RenderPriorities(item);
        Stats.Visibility=ScaleRow.Visibility=Visibility.Collapsed;
        Evidence.Text="";
        if (item==null) return;
        Title.Text=item.Name;
        Identity.Text=string.Join("   ·   ",new[]{item.Base!=item.Name ? item.Base : null,item.ItemClass,item.Rarity,
            item.Level is {} level ? $"iLvl {level}" : null}.Where(s=>!string.IsNullOrEmpty(s)));
        States.Text=string.Join("  ·  ",item.Item.States);
        States.Visibility=When(item.Item.States.Length>0);
        Stats.Text=string.Join("     ",item.Stats);
        Stats.ToolTip="DPS uses displayed weapon damage and attack speed, excluding skill effects.";
        Stats.Visibility=When(item.Stats.Length>0);
        bool hasCatalog=item.Affixes.Any(a=>a.Catalog!=null);
        ScaleRow.Visibility=When(hasCatalog || item.Affixes.Any(a=>a.Rolls.Length>0));
        Scale.Visibility=When(hasCatalog);
        ScaleLabel.Text=hasCatalog ? "Roll range" : "Rolls within the copied tier";
        if (!hasCatalog) Scale.SelectedIndex=0;
        RenderRows(item);
        if (_loadIcons && Icon.Source==null) LoadImage(item);
    }

    private void RenderPotential(CraftPotential? potential)
    {
        Potential.Visibility=When(potential!=null);
        if (potential==null) return;
        var result=potential;
        Slots.Text=result.Summary;
        Slots.Foreground=Ink(result.Block==null ? "GoldBrush" : "MutedBrush");
        ReviewArmour.Visibility=When(result.Armour);
        ReviewArmour.IsEnabled=_session.Pending==null;
        var info=new List<string>();
        if (result.Block!=null)
            info.Add("Waymark cannot verify a safe addition for this copy.");
        else
        {
            info.Add($"Prefixes  {result.Prefixes}/{result.PrefixLimit}      Suffixes  {result.Suffixes}/{result.SuffixLimit}");
            foreach (var t in result.Limits)
            {
                var fixedRoll=t.Fractured ? "  ·  Fractured" : "";
                var next=t.NextLevel!=null ? $"  ·  T{t.NextTier} at iLvl {t.NextLevel}" : "";
                info.Add($"{t.Name}{fixedRoll}\nT{t.Tier} requires iLvl {t.Required}  ·  Best here T{t.Best}{next}");
            }
            if (result.Limits.Length>0)
                info.Add("Best here is the strongest tier for this base and level. Existing modifiers block their own group.");
            if (result.PoolNote!=null) info.Add(result.PoolNote);
        }
        Limits.Text=string.Join("\n\n",info);
        Pool.Visibility=When(result.Additions.Length>0);
        Pool.Header=$"Possible additions ({result.Additions.Length})";
        PoolText.Text=string.Join("\n\n",result.Additions.OrderBy(a=>a.Side).ThenBy(a=>a.Text)
            .GroupBy(a=>a.Side).Select(g=>(g.Key=="prefix" ? "Prefixes" : "Suffixes")+"\n"+
                string.Join("\n",g.Select(a=>a.Tier is {} t ? $"T{t}   {a.Text}" : a.Text))));
        DataNote.Text=result.Revision+"  ·  Local rules, live patch unverified."+
            (result.Additions.Length>0 ? " Each option is considered separately. No roll is guaranteed." : "");
    }

    private async void LoadImage(ItemSnapshot item)
    {
        _artwork?.Cancel();
        using var request=_artwork=new CancellationTokenSource();
        try
        {
            var art=await Icons.GetAsync(item.Base,item.Item.UniqueName,request.Token,item.Item.Magic);
            if (!request.IsCancellationRequested && ReferenceEquals(_displayed,item)) Icon.Source=art;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        finally { if (_artwork==request) _artwork=null; }
    }

    private void RenderRows(ItemSnapshot item)
    {
        RenderUnique(item);
        Rows.Children.Clear();
        foreach (var section in item.Affixes.GroupBy(a=>a.Section)
            .OrderBy(g=>g.Key switch { "Implicits"=>0,"Augments"=>1,_=>2 }))
        {
            Rows.Children.Add(new TextBlock { Text=section.Key, FontSize=13, FontWeight=FontWeights.SemiBold,
                Foreground=Ink("GoldBrush"), Margin=new Thickness(3,8,0,4) });
            foreach (var affix in section)
            {
                var row=Row(affix);
                MarkPriority(row,item,affix);
                Rows.Children.Add(row);
            }
        }
        string? revision=item.Affixes.FirstOrDefault(a=>a.Catalog!=null)?.Catalog?.Revision;
        Evidence.Text=item.Affixes.Length==0 ? "No modifier lines were found in this copy." :
            (revision!=null ? $"Armour data {revision}   ·   " : "") +
            (Scale.SelectedIndex>0 ? "Only verified armour families have a bar in this mode." :
            ScaleRow.Visibility==Visibility.Visible ? "Bars measure position within the roll range. Click a range to reverse its direction." :
            "Use an advanced copy for tiers and roll ranges where available.");
        if (revision==null && ScaleRow.Visibility==Visibility.Visible)
            Evidence.Text+=" No verified wider ranges for this item.";
    }

    private Border Row(InspectAffix a)
    {
        var stack=new StackPanel();
        var line=new DockPanel();
        var tier=a.Tier ?? a.Catalog?.Tier;
        var tierNote=a.Header ?? "No advanced modifier header in this copy.";
        if (a.Catalog is {} family) tierNote+=$"\nRequires item level {family.Required} · Armour data {family.Revision}";
        if (a.Side!=null || tier!=null)
        {
            var badge=new StackPanel { Orientation=System.Windows.Controls.Orientation.Horizontal, Width=48,
                VerticalAlignment=VerticalAlignment.Top,ToolTip=tierNote };
            badge.Children.Add(new TextBlock { Text=a.Side?[..1] ?? "", FontSize=12, Margin=new Thickness(0,2,4,0),
                Foreground=a.Side=="Prefix" ? Brushes.LightCoral : Brushes.LightSkyBlue });
            badge.Children.Add(new TextBlock { Text=tier is {} n ? $"T{n}" : "", FontSize=12,
                Margin=new Thickness(0,2,0,0),FontWeight=FontWeights.SemiBold,
                Foreground=tier switch {1=>Ink("GoldBrush"),2=>Ink("SuccessBrush"),3=>Brushes.LightSkyBlue,_=>Ink("MutedBrush")} });
            line.Children.Add(badge);
        }
        if (a.Source is not ("Implicit" or "Explicit" or "Rune"))
        {
            var source=new TextBlock { Text=a.Source,Foreground=Ink("MutedBrush"),FontSize=12,Margin=new Thickness(8,2,0,0) };
            DockPanel.SetDock(source,Dock.Right);
            line.Children.Add(source);
        }
        line.Children.Add(new TextBlock { Text=a.Text,TextWrapping=TextWrapping.Wrap, ToolTip=tierNote });
        stack.Children.Add(line);
        var rolls=Scale.SelectedIndex switch
        {
            1=>a.Catalog?.AllTiers ?? [], 2=>a.Catalog?.AtLevel ?? [],
            _=>a.Rolls.Length>0 ? a.Rolls : a.Catalog?.ThisTier ?? []
        };
        foreach (var roll in rolls) stack.Children.Add(RangeBar(a,roll,rolls.Length>1));
        string? tint=a.Source switch
        {
            "Implicit"=>"#312D44","Rune" or "Socketed"=>"#18373D","Fractured"=>"#403421",
            "Desecrated"=>"#253A25","Forgemarked"=>"#48291F","Crafted"=>"#233451",
            "Enchant"=>"#1D3446","Corrupted"=>"#442329","Sanctified"=>"#453929","Mutated"=>"#44253B",_=>null
        };
        return new Border { Background=tint==null ? Ink("PanelBrush") : (Brush)new System.Windows.Media.BrushConverter().ConvertFromString(tint)!,
            Child=stack,Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,0,0,2) };
    }

    private FrameworkElement RangeBar(InspectAffix affix,InspectRoll roll,bool multiple)
    {
        var direction=Direction(affix);
        bool inverse=direction==true;
        if (roll.Fraction(inverse) is not {} position)
            return new TextBlock { Text=roll.Conflict ? "Outside copied range" : $"Fixed at {roll.Value}",
                FontSize=12,Foreground=Ink(roll.Conflict ? "PendingBrush" : "MutedBrush") };
        var grid=new DockPanel { Margin=new Thickness(0,2,0,0) };
        var color=Ink(direction==null ? "MutedBrush" : position==1 ? "SuccessBrush" : "GoldBrush");
        string result=direction==null ? $"Position {position:0.#%}" :
            position==1 && Scale.SelectedIndex==0 && !inverse ? "Perfect roll" : $"{position:0.#%}";
        string number=multiple ? $"{roll.Value} in " : "";
        var label=new TextBlock { Text=$"{number}{roll.Low}–{roll.High}  {(direction==null?"":inverse?"↓":"↑")}   {result}",
            FontSize=12, Foreground=position==1 ? color : Ink("MutedBrush"),Margin=new Thickness(10,0,0,0) };
        DockPanel.SetDock(label,Dock.Right);
        grid.Children.Add(label);
        var bar=new Grid { Background=Ink("InputBrush"),Height=4,VerticalAlignment=VerticalAlignment.Center };
        bar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength((double)position,GridUnitType.Star)});
        bar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength((double)(1-position),GridUnitType.Star)});
        bar.Children.Add(new Border { Background=color });
        grid.Children.Add(bar);
        var action=new Button { Content=grid, HorizontalContentAlignment=HorizontalAlignment.Stretch,Cursor=System.Windows.Input.Cursors.Hand,
            Template=(ControlTemplate)FindResource("InspectRange"),ToolTip=DefaultDirection(affix)==null ?
                "Choose the better roll. Click to cycle through lower, higher, then undecided." :
                "Reverse this modifier’s roll direction. Click again to reset.",
            Margin=new Thickness(0),Padding=new Thickness(0) };
        System.Windows.Automation.AutomationProperties.SetName(action,label.Text+" · Reverse direction");
        action.Click+=(_,_) =>
        {
            if (!_directions.ContainsKey(affix.Family)) _directions[affix.Family]=!inverse;
            else if (DefaultDirection(affix)==null && inverse) _directions[affix.Family]=false;
            else _directions.Remove(affix.Family);
            if (_session.Current is {} item) RenderRows(item);
        };
        return action;
    }
}
