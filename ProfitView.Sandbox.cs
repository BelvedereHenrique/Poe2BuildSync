using Poe2BuildSync.Crafting;
using Poe2BuildSync.Services;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Button=System.Windows.Controls.Button;
using Color=System.Windows.Media.Color;
using Brush=System.Windows.Media.Brush;
using Brushes=System.Windows.Media.Brushes;

namespace Poe2BuildSync;

public partial class ProfitView
{
    private readonly ItemIconService _icons=new();
    private ForgeHistory? _tree;
    private SaleReport? _forecast;
    private SaleScenario? _scenario;
    private Guid _draftId;
    private bool _before;
    private string? _draftError;
    private SaleFamily? Goal => Target.SelectedItem as SaleFamily;
    private int? Minimum => (Tier.SelectedItem as Threshold)?.Row.Low;
    private SalePlan? SelectedPlan => _tree?.Cursor<0 && Method.SelectedValue is CraftMethod m ?
        _forecast?.Plans.FirstOrDefault(p=>p.Action==m.Label) : null;
    private SalePlan? FirstRollPlan => _tree is {Cursor:>=0} tree && tree.Steps[tree.Cursor].Parent<0 ?
        _forecast?.Plans.FirstOrDefault(p=>p.Action==tree.Steps[tree.Cursor].Action) : null;
    private static Visibility Show(bool condition)=>condition ? Visibility.Visible : Visibility.Collapsed;

    private void LoadDrafts()
    {
        Saved.Visibility=Visibility.Collapsed;
        if (_store==null) return;
        try
        {
            var drafts=_store.Drafts(_profile,_league);
            DraftPicker.ItemsSource=drafts;
            DraftPicker.SelectedIndex=0;
            Saved.Visibility=Show(drafts.Length>0);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) {Status.Text="Cannot read drafts. "+ex.Message;}
    }

    private void SaveDraft()
    {
        if (_binding || _sample || _item==null || _store==null || _tree==null) return;
        try
        {
            _store.SaveDraft(_profile,_league,_item.Name,new(_draftId,_item.Raw,_tree.Steps.ToArray(),
                _tree.Cursor,Goal?.Id,Minimum,Budget.Text));
            _draftError=null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _draftError="Not saved. "+ex.Message;
            Status.Text=_draftError;
        }
    }

    private async void Resume_Click(object sender,RoutedEventArgs e)
    {
        if (DraftPicker.SelectedItem is not ForgeEntry entry) return;
        try
        {
            if (_store?.LoadDraft(_profile,_league,entry.Id) is {} draft) await Import(draft.Raw,draft);
            else LoadDrafts();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) {Status.Text="Could not resume. "+ex.Message;}
    }

    private void NewItem_Click(object sender,RoutedEventArgs e)
    {
        _base=null;
        _tree=null;
        _item=null;
        _sample=false;
        _forecast=null;
        _scenario=null;
        Workspace.Visibility=Bench.Visibility=NewItem.Visibility=SwitchMode.Visibility=Visibility.Collapsed;
        Intro.Visibility=ImportBar.Visibility=Visibility.Visible;
        Status.Text="Copy an item in PoE2 with Ctrl+Alt+C, then paste it here.";
        LoadDrafts();
        RefreshControls();
    }

    private void Mode_Click(object sender,RoutedEventArgs e) => Mode(Workspace.Visibility==Visibility.Visible);

    internal void Mode(bool sandbox)
    {
        sandbox &= _tree!=null;
        Workspace.Visibility=Show(!sandbox);
        Bench.Visibility=Show(sandbox);
        SwitchMode.Content=sandbox ? "Advanced" : "Sandbox";
        if (sandbox) {RefreshMaterials();UpdateForecast();}
        RefreshControls();
    }

    private void StartBench()
    {
        NewItem.Visibility=Visibility.Visible;
        SwitchMode.Visibility=Show(_tree!=null);
        ImportBar.Visibility=Visibility.Collapsed;
        Mode(_tree!=null);
        if (_tree==null) return;
        OtherPaths.IsExpanded=false;
        _draftError=null;
        Origin.Text=_sample ? "Example only   ·   Illustrative prices and odds" : "Virtual rolls only   ·   Your item stays unchanged";
        Gem.Visibility=Show(_sample);
        Fallback.Visibility=Show(!_sample);
        BaseArt.Source=null;
        if (!_sample) _=LoadBaseArt(_draftId,_base!.Name);
        RenderBranch();
    }

    private async Task LoadBaseArt(Guid id,string name)
    {
        var art=await _icons.GetAsync(name,null,CancellationToken.None);
        if (_draftId!=id || art==null) return;
        Fallback.Visibility=Visibility.Collapsed;
        BaseArt.Source=art;
    }

    private void RenderBranch()
    {
        if (_tree==null || _base?.Sandbox is not {} rules) return;
        _before=false;
        SaveDraft();
        DrawItem();
        var choices=rules.Choices(_tree.Item).ToArray();
        var preferred=_tree.Cursor<0 ? _forecast?.Plans.FirstOrDefault()?.Action : FirstRollPlan?.FollowUp(_tree.Item)?.Label;
        var choice=choices.FirstOrDefault(c=>c.Label==preferred) ?? choices.FirstOrDefault();
        if (_tree.Cursor>=0 && Goal is {} goal && Minimum is int minimum && preferred==null)
        {
            if (_tree.Item.Hits(goal.Id,minimum) && _tree.Item.Rarity=="Rare")
                choice=null;
            else if (rules.Blocked(_tree.Item,goal) && _tree.Item.Rarity=="Rare")
                choice=choices.FirstOrDefault(c=>c.Currency=="Chaos Orb" && c.Side==(goal.Prefix ? "prefix" : "suffix"));
        }
        ShowChoices(choices,choice);
        UndoRoll.IsEnabled=_tree.Cursor>=0;
        VirtualCost.Text=_tree.Cursor<0 ? "Starting item" :
            _tree.Spend is {} spent ? $"Virtual spend   ·   {Format(spent)} Ex" : "Virtual spend   ·   Missing price";
        Timeline.Children.Clear();
        var path=_tree.Path().Reverse().ToArray();
        void Link(int index,string label)
        {
            var tip=index<0 ? "Starting item" : _tree.Steps[index].Action;
            var button=new Button {Content=label,ToolTip=tip,Margin=new(0,0,4,5),Padding=new(8,4,8,4)};
            if (_tree.Cursor==index) button.Foreground=Ink("GoldBrush");
            AutomationProperties.SetName(button,tip);
            button.Click+=(_,_)=>{_tree.Go(index);RenderBranch();};
            Timeline.Children.Add(button);
        }
        if (_tree.Count>0)
        {
            Link(-1,"Start");
            foreach (var i in path) Link(i,$"→ {i+1}  {ShortName(_tree.Steps[i].Action)}");
            var parents=_tree.Steps.Select(s=>s.Parent).ToHashSet();
            for (int i=0;i<_tree.Count;i++)
                if (!parents.Contains(i) && !path.Contains(i)) Link(i,$"↗ {i+1}  {ShortName(_tree.Steps[i].Action)}");
        }
        HistoryHint.Text=_draftError ?? (_tree.Count>0 ? "Choose a step to branch from it. ↗ restores another path." :
            _sample ? "Roll to see what changes." : "Draft saved on this device.");
        UpdateForecast();
    }

    private static string ShortName(string label)=>label.Split(" + ")[0].Replace("Orb of ","").Replace(" Orb","");

    private void Before_Click(object sender,RoutedEventArgs e)
    {
        _before=!_before;
        DrawItem();
    }

    private DockPanel AffixRow(ForgeMod mod,bool gained=false,bool lost=false)
    {
        var panel=new DockPanel();
        var rank=new TextBlock
        {
            Text=mod.Tier is int tier ? $"T{tier}" : "—",
            Width=32, FontSize=12, Margin=new(0,5,0,0), FontWeight=FontWeights.SemiBold,
            VerticalAlignment=VerticalAlignment.Top, TextWrapping=TextWrapping.NoWrap,
            Foreground=mod.Tier switch {1=>Ink("GoldBrush"),2=>Ink("SuccessBrush"),3=>Brushes.LightSkyBlue,_=>Ink("MutedBrush")},
            ToolTip=mod.Tier is int n ? $"Tier {n}   ·   T1 is the highest tier" : "Tier unavailable"
        };
        panel.Children.Add(rank);
        var text=Line((gained ? "＋  " : lost ? "−  " : "")+mod.Text,
            gained ? "SuccessBrush" : lost ? "DangerBrush" : "TextBrush",lost ? 13 : 14);
        if (lost) text.TextDecorations=TextDecorations.Strikethrough;
        if (gained) panel.Background=new SolidColorBrush(Color.FromRgb(31,53,43));
        panel.Children.Add(text);
        return panel;
    }

    private void DrawItem()
    {
        if (_tree==null) return;
        var item=_before ? _tree.Before : _tree.Item;
        Before.Visibility=Show(_tree.Cursor>=0);
        Before.Content=_before ? "See after" : "See before";
        PreviewName.Text=_tree.Cursor<0 ? "Original item" :
            (_before ? "Before   ·   " : "After   ·   ")+_tree.Steps[_tree.Cursor].Action;
        ForgeName.Text=_item?.Name ?? "Azure Pendant";
        ForgeBase.Text=$"{_base!.Name}   ·   {item.Rarity}   ·   iLvl {(_sample ? "81" : _item!.Level?.ToString())}";
        var rows=AffixList.Children;
        rows.Clear();
        foreach (var text in _item?.Affixes.Where(a=>a.Section!="Modifiers").Select(a=>a.Text) ??
            ["30% increased Mana Regeneration Rate"])
        {
            var implicitLine=Line(text,"MutedBrush",13);
            implicitLine.Foreground=new SolidColorBrush(Color.FromRgb(192,190,255));
            rows.Add(implicitLine);
        }
        foreach (var prefix in new[]{true,false})
        {
            var color=new SolidColorBrush(prefix ? Color.FromRgb(255,172,146) : Color.FromRgb(147,201,255));
            var label=Line((prefix ? "Prefixes" : "Suffixes")+$"    {item.Count(prefix)} / {(item.Rarity=="Magic"?1:3)}","MutedBrush",13);
            label.Foreground=color;
            label.Margin=new(0,9,0,4);
            rows.Add(label);
            foreach (var mod in item.Mods.Where(m=>m.Prefix==prefix))
            {
                bool gained=!_before && !_tree.Before.Mods.Any(x=>ReferenceEquals(x,mod));
                rows.Add(AffixRow(mod,gained:gained));
            }
            if (!_before)
                foreach (var lost in _tree.Before.Mods.Where(m=>m.Prefix==prefix && !item.Mods.Any(x=>ReferenceEquals(x,m))))
                    rows.Add(AffixRow(lost,lost:true));
            int open=(item.Rarity=="Magic"?1:3)-item.Count(prefix);
            if (open>0) rows.Add(Line($"◇   {open} open","MutedBrush",13));
        }
    }

    private decimal? Cost(CraftMethod method)
    {
        decimal price=0;
        foreach (var material in method.Materials)
        {
            if (!_prices.TryGetValue(material,out var box) ||
                !decimal.TryParse(box.Text.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var amount)
                || amount is <=0 or >1_000_000_000) return null;
            price+=amount;
        }
        return price;
    }

    private void Method_Changed(object sender,SelectionChangedEventArgs e)
    {
        if (_changingChoices) return;
        Trials.Children.Clear();
        UpdateForecast();
    }

    private void UpdateEffect()
    {
        var method=Method.SelectedValue as CraftMethod;
        TryRoll.IsEnabled=Repeat.IsEnabled=method!=null && _work==null;
        Repeat.Visibility=Show(Goal!=null);
        if (method==null)
        {
            ActionEffect.Foreground=Ink("MutedBrush");
            ActionEffect.Text=Method.Items.Count>0 ? "Choose a currency to keep experimenting." : "No verified roll from this state.";
            return;
        }
        string side=method.Side==null ? "modifier" : method.Side;
        string effect=method.Replaces ? $"Loses a random {side}, then adds a new modifier." :
            method.Removes ? (method.Draws==2 ? "Removes two random modifiers." : $"Removes a random {side}.") :
            method.Grants!=null ? "Upgrades to rare with an essence modifier." :
            method.Draws>1 ? $"Adds {method.Draws} modifiers in one step." :
            $"Adds a {side}"+(method.From==method.To ? "." : $" and makes the item {method.To.ToLowerInvariant()}.");
        ActionEffect.Foreground=Ink(method.Removes ? "DangerBrush" : "MutedBrush");
        ActionEffect.Text=Method.SelectedItem is MaterialOption {Grant:{} grant} ? "Magic → Rare   ·   "+grant :
            (Cost(method) is {} price ? Format(price)+" Ex" : "Price unknown")+"   ·   "+effect;
        Repeat.Content=SelectedPlan!=null ? "Test plan × 1,000" : "Test sequence × 1,000";
        Repeat.ToolTip=SelectedPlan!=null ? "Try the selected start and its recommended follow-up, stopping when appropriate." :
            "Repeat the selected path plus this currency from the original item. Blocked attempts count as misses.";
    }

    private Brush RiskColor(double risk)=>risk switch
    {
        <.25=>Ink("SuccessBrush"),
        <.5=>new SolidColorBrush(Color.FromRgb(248,221,111)),
        <=.75=>Ink("PendingBrush"),
        _=>Ink("DangerBrush")
    };

    private void UpdateForecast()
    {
        if (_tree==null) return;
        UpdateEffect();
        var goal=Goal;
        Aim.Text=goal!=null ? "Target   ·   "+goal.Text.Replace("#",Minimum?.ToString()) : "Explore a replacement";
        var unpriced=SelectedPlan==null;
        var original=_tree.Cursor<0;
        Figures.Visibility=RiskBar.Visibility=Show(original && !unpriced);
        Suggestion.Foreground=Ink("TextBrush");
        Alternatives.Children.Clear();
        if (!original)
        {
            bool hit=goal!=null && Minimum is int min && _tree.Item.Hits(goal.Id,min);
            bool full=_tree.Item.Mods.Length==6;
            Suggestion.Text=hit ? (_tree.Item.Rarity=="Rare" ? "Target reached" : "Target rolled   ·   Make it rare") :
                full ? "All six slots filled" : "Review the new roll";
            if (hit) Suggestion.Foreground=Ink("SuccessBrush");
            Reason.Text="Virtual result. "+(full ? "Undo to keep the previous item, or try a replacement." :
                "Continue this branch or undo and try a different path.");
            if (FirstRollPlan is {} plan)
            {
                var next=plan.FollowUp(_tree.Item);
                if (next!=null)
                {
                    Suggestion.Text="Next   ·   "+next.Label;
                    Reason.Text="The target is still reachable within this plan.";
                }
                else if (!hit)
                {
                    Suggestion.Text="Stop this plan";
                    Reason.Text="No priced follow-up improves this result. You can still try a different branch.";
                }
            }
            if (hit && _tree.Item.Rarity=="Rare")
                Reason.Text="Stop here to keep this roll. Choose another currency only if you want to explore further.";
            else if (!hit && goal!=null && _base!.Sandbox!.Blocked(_tree.Item,goal))
            {
                Suggestion.Text="Target blocked";
                Suggestion.Foreground=Ink("PendingBrush");
                Reason.Text="A roll or a full side blocks this target. Undo, or explore a removal or replacement. Profit is unknown.";
            }
            Alternatives.Children.Add(Line("The market forecast applies to the starting item. Choose Start to see it again.","MutedBrush"));
        }
        else if (SelectedPlan is {} first && _scenario is {} scenario && _forecast!=null)
        {
            var result=first.Outcome;
            Suggestion.Text=first==_forecast.Best ? first.Action : _forecast.Best==null ? "Sell now" : "Preview   ·   "+first.Action;
            Reason.Text=(_forecast.Best==null ? "The selected plan adds no profit on average. " : "")+
                $"{Percent(result.Hit)} target chance   ·   {Format(scenario.Sell)} Ex now, {Format(scenario.Hit)} on hit, {Format(scenario.Salvage)} on miss.";
            AvgCost.Text=$"{result.Spend:0.##} Ex";
            AvgGain.Text=Money(result.Net)+" Ex";
            AvgGain.Foreground=Ink(result.Net<0 ? "DangerBrush":"SuccessBrush");
            Risk.Text=Percent(result.Loss);
            Risk.Foreground=RiskColor(result.Loss);
            double loss=Math.Clamp(result.Loss,0,1);
            RiskFill.Width=new GridLength(loss,GridUnitType.Star);
            RiskRest.Width=new GridLength(1-loss,GridUnitType.Star);
        }
        else
        {
            Suggestion.Text="Profit and loss risk unknown";
            Reason.Text=goal==null ? "You can still try a change below. Replacement prices are unverified." :
                "Choose Advanced to adjust the target, prices or optional budget.";
        }
        if (original && _forecast!=null)
        {
            var roi=_forecast.Plans.MaxBy(p=>p.Outcome.Net/p.Outcome.Spend);
            foreach (var plan in _forecast.Plans)
            {
                var button=new Button{Content=plan.Action+"   ·   "+Money(plan.Outcome.Net)+" Ex"+
                    (plan==roi && plan.Outcome.Net>0 ? "   ·   Best ROI" : ""),Margin=new(0,0,0,4)};
                button.Click+=(_,_)=>SelectMaterial(plan.Action);
                Alternatives.Children.Add(button);
            }
        }
        if (original)
        {
            var missing=_choices.Where(m=>Cost(m)==null).Select(m=>m.Label).ToArray();
            if (missing.Length>0) Alternatives.Children.Add(Line("Unpriced   ·   "+string.Join(", ",missing),"PendingBrush",13));
        }
        Alternatives.Children.Add(Line("Removal and replacement can lose valuable rolls. Their resale impact is unknown.","PendingBrush",13));
        Alternatives.Children.Add(Line("Outside this simulation   ·   Reveals, fractures, forgemarks, corruption, special grants, finishing and unverified omen combinations.","MutedBrush",13));
    }

    private void TryRoll_Click(object sender,RoutedEventArgs e)
    {
        if (_tree==null || Method.SelectedValue is not CraftMethod method) return;
        try
        {
            _tree.Roll(method,Random.Shared.Next(),Cost(method));
            RenderBranch();
        }
        catch (InvalidOperationException ex) {Status.Text=ex.Message;}
    }

    private void Undo_Click(object sender,RoutedEventArgs e)
    {
        _tree?.Undo();
        RenderBranch();
    }

    private async void Repeat_Click(object sender,RoutedEventArgs e) => await Run(RepeatPath);

    internal async Task RepeatPath(CancellationToken token)
    {
        if (_tree==null || _base?.Sandbox is not {} rules || Method.SelectedValue is not CraftMethod method ||
            Goal is not {} goal || Minimum is not int minimum) return;
        var path=_tree.Sequence().Append(method).ToArray();
        var cursor=_tree.Cursor;
        var plan=SelectedPlan;
        var trial=await Task.Run(()=>rules.Repeat(path,goal.Id,minimum,1000,Random.Shared.Next(),token,plan?.FollowUp),token);
        token.ThrowIfCancellationRequested();
        if (_tree.Cursor!=cursor || !ReferenceEquals(Method.SelectedValue,method) || Goal!=goal || Minimum!=minimum) return;
        Trials.Children.Clear();
        Trials.Children.Add(Line($"{trial.Hits:N0} / {trial.Count:N0} reached the rare target","SuccessBrush",15));
        var bar=new Grid {Height=7,Margin=new(0,4,0,5),Background=Ink("LineBrush")};
        int column=0;
        foreach (var (n,brush) in new[]{(trial.Hits,"SuccessBrush"),(trial.Count-trial.Hits-trial.Blocked,"LineBrush"),(trial.Blocked,"PendingBrush")})
        {
            bar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(n,GridUnitType.Star)});
            var stripe=new Border {Background=Ink(brush)};
            Grid.SetColumn(stripe,column++);
            bar.Children.Add(stripe);
        }
        Trials.Children.Add(bar);
        var description=plan!=null ? "Plan with recommended follow-ups" : "From the original   ·   "+string.Join(" → ",path.Select(x=>ShortName(x.Label)));
        Trials.Children.Add(Line($"{description}   ·   {trial.Blocked} blocked","MutedBrush",13));
        Trials.BringIntoView();
    }
}
