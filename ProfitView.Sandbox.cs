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
    private SalePlan? SelectedPlan => Method.SelectedValue is CraftMethod m ?
        Active(IsGamble)?.Report.Plans.FirstOrDefault(p=>p.Matches(m)) : null;
    private CraftMethod? _suggested;
    private static Visibility Show(bool condition)=>condition ? Visibility.Visible : Visibility.Collapsed;

    private void LoadDrafts()
    {
        Saved.Visibility=Visibility.Collapsed;
        ResumeLatest.Visibility=Visibility.Collapsed;
        if (_store==null) return;
        try
        {
            var drafts=_store.Drafts(_profile,_league);
            DraftPicker.ItemsSource=drafts;
            DraftPicker.SelectedIndex=0;
            Saved.Visibility=Show(drafts.Length>0);
            if (drafts.Length>0)
            {
                ResumeLatest.Content="Resume "+drafts[0].Name;
                ResumeLatest.Visibility=Visibility.Visible;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) {Status.Text="Cannot read drafts. "+ex.Message;}
    }

    private void SaveDraft()
    {
        if (_binding || _sample || _item==null || _store==null || _tree==null) return;
        try
        {
            _store.SaveDraft(_profile,_league,_item.Name,new(_draftId,_item.Raw,_tree.Steps.ToArray(),
                _tree.Cursor,Goal?.Id,Minimum,Budget.Text){Gamble=IsGamble,AutoPick=AutoPick.IsChecked==true,ConfirmedSpend=_confirmedSpend,RiskPercent=RiskPercent});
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
        CloseReview();
        _base=null;
        _tree=null;
        _item=null;
        _sample=false;
        ClearComparisons();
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
        CompareTargets.Visibility=Show(sandbox && _ranked.Length>0 && _asks.Count>0);
        SwitchMode.Content=sandbox ? "Advanced" : "Back to guide";
        if (!sandbox) { InputScroll.ScrollToTop(); ReportScroll.ScrollToTop(); }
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

    private void RenderBranch(ForgeStep? restoreChoice=null)
    {
        if (_tree==null || _base?.Sandbox is not {} rules) return;
        ResetBranchAdvice();
        _before=false;
        SaveDraft();
        DrawItem();
        var choices=rules.Choices(_tree.Item).ToArray();
        RefreshAdvice();
        ShowChoices(choices,restoreChoice==null ? null : choices.FirstOrDefault(restoreChoice.Matches));
        UndoRoll.IsEnabled=_tree.Cursor>=0;
        VirtualCost.Text=_tree.Cursor<0 ? "Starting item" :
            _tree.Spend is {} spent ? $"Virtual spend   ·   {Format(spent)} Ex" : "Virtual spend   ·   Missing price";
        if (_confirmedSpend>0) VirtualCost.Text+=$"   ·   Spent in game {DisplayCost(_confirmedSpend)} Ex";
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
        ReevaluateBranch();
    }

    private static string ShortName(string label)=>label.Split(" · ")[0].Split(" + ")[0].Replace("Orb of ","").Replace(" Orb","");

    private void Before_Click(object sender,RoutedEventArgs e)
    {
        _before=!_before;
        DrawItem();
    }

    private Brush TierInk(int? tier)=>tier switch
    {
        1=>Ink("GoldBrush"),2=>Ink("SuccessBrush"),3=>Brushes.LightSkyBlue,_=>Ink("MutedBrush")
    };

    private DockPanel AffixRow(ForgeMod mod,bool gained=false,bool lost=false)
    {
        var panel=new DockPanel();
        var rank=new TextBlock
        {
            Text=mod.Tier is int tier ? $"T{tier}" : "—",
            Width=32, FontSize=12, Margin=new(0,5,0,0), FontWeight=FontWeights.SemiBold,
            VerticalAlignment=VerticalAlignment.Top, TextWrapping=TextWrapping.NoWrap,
            Foreground=TierInk(mod.Tier),
            ToolTip=mod.Tier is int n ? $"Tier {n}   ·   T1 is the highest tier" : "Tier unavailable"
        };
        panel.Children.Add(rank);
        if (!lost && _tree is { Cursor:<0 } && !_sample)
        {
            foreach (var filter in _filters.Where(f=>mod.Text.Split('\n').Contains(f.Filter.RolledText)))
            {
                var match=new System.Windows.Controls.CheckBox
                {
                    VerticalAlignment=VerticalAlignment.Center, Margin=new(6,0,0,0),
                    ToolTip="Require this roll or better in trade listings. Adjust the minimum in Advanced."
                };
                AutomationProperties.SetName(match,"Match "+filter.Filter.Label);
                match.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,
                    new System.Windows.Data.Binding("IsChecked"){Source=filter.Check,Mode=System.Windows.Data.BindingMode.TwoWay});
                DockPanel.SetDock(match,Dock.Right);
                panel.Children.Add(match);
            }
        }
        var state=mod.Fractured ? (mod.Crafted ? "Fractured · Crafted" : "Fractured") :
            mod.Desecrated ? "Desecrated" : mod.MarkFloor!=null ? "Marked" : mod.Crafted ? "Crafted" : null;
        if (state!=null)
        {
            var tag=Line(state+"  ","GoldBrush",12);
            tag.Foreground=mod.Fractured ? Brushes.Wheat : mod.Desecrated ? Brushes.LightGreen :
                mod.MarkFloor!=null ? Brushes.LightSalmon : Brushes.LightSkyBlue;
            tag.VerticalAlignment=VerticalAlignment.Center;
            panel.Children.Add(tag);
        }
        var text=Line((gained ? "＋  " : lost ? "−  " : "")+mod.Text,
            gained ? "SuccessBrush" : lost ? "DangerBrush" : "TextBrush",lost ? 13 : 14);
        if (lost || mod.MarkFloor!=null) text.TextDecorations=TextDecorations.Strikethrough;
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
        if (item.Corruption is {} result) rows.Add(Line("Corrupted   ·   "+result,"DangerBrush"));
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
                bool gained=!_before && mod.MarkFloor==null && !_tree.Before.Mods.Any(x=>ReferenceEquals(x,mod));
                rows.Add(AffixRow(mod,gained:gained));
            }
            if (!_before)
                foreach (var lost in _tree.Before.Mods.Where(m=>m.Prefix==prefix &&
                    !item.Mods.Any(x=>ReferenceEquals(x,m) || x.MarkFloor!=null && x.Id==m.Id)))
                    rows.Add(AffixRow(lost,lost:true));
            int open=(item.Rarity=="Magic"?1:3)-item.Count(prefix);
            if (item.Well?.Side==(prefix ? "prefix" : "suffix"))
            {
                rows.Add(Line("◆   Unrevealed   ·   Choose at the Well","SuccessBrush",13));
                open--;
            }
            if (open>0) rows.Add(Line($"◇   {open} open","MutedBrush",13));
        }
    }

    private decimal? Cost(CraftMethod method)
    {
        if (method.Process is ForgeProcess.Reveal or ForgeProcess.Reforge) return 0;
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
        // The figures above the list appear and disappear as the card toggles.
        // Keep a second click at the same pointer position on the same row.
        double? top=Method.IsMouseOver ? Method.TranslatePoint(new(),BenchScroll).Y : null;
        Trials.Children.Clear();
        UpdateForecast();
        if (top is {} y)
        {
            BenchScroll.UpdateLayout();
            double shift=Method.TranslatePoint(new(),BenchScroll).Y-y;
            if (Math.Abs(shift)>.5) BenchScroll.ScrollToVerticalOffset(BenchScroll.VerticalOffset+shift);
        }
    }

    private void UpdateEffect()
    {
        var option=Method.SelectedItem as MaterialOption;
        TryRoll.IsEnabled=Repeat.IsEnabled=option!=null && _work==null;
        Repeat.Visibility=Show(SelectedPlan!=null || Goal!=null && option?.Action.Process==ForgeProcess.Standard &&
            _tree!=null && !_tree.Path().Any(i=>_tree.Steps[i].Item.Corruption!=null ||
                _tree.Steps[i].Item.Well!=null || _tree.Steps[i].Item.Mods.Any(x=>x.MarkFloor!=null)));
        RemoveOmen.Visibility=Show(WithoutOmen(option?.Action)!=null);
        TryRoll.Visibility=Show(_tree?.Item.Corruption==null);
        TryRoll.Content="Simulate roll";
        if (option==null)
        {
            ActionEffect.Foreground=Ink("MutedBrush");
            ActionEffect.Text=_tree?.Item.Corruption!=null ? "Use Undo to try a different outcome." :
                Method.Items.Count>0 ? "Select a currency to try it here. Your game item stays unchanged." : "No verified roll from this state.";
            return;
        }
        var method=option.Action;
        ActionEffect.Foreground=Ink(method.Removes ? "DangerBrush" : "MutedBrush");
        ActionEffect.Text=(method.Grants!=null ? $"{method.From} → {method.To}   ·   " : "")+option.Summary;
        TryRoll.Content=method.Process switch
        {
            ForgeProcess.Mark=>"Mark modifier",ForgeProcess.Reforge=>"Reforge all marked",
            ForgeProcess.Desecrate=>"Desecrate",ForgeProcess.Reveal=>"Take modifier",
            ForgeProcess.Echoes=>"Reroll choices",ForgeProcess.Light=>"Remove desecration",
            ForgeProcess.Standard or ForgeProcess.Vaal or ForgeProcess.Fracture=>"Simulate roll",_=>"Preview outcome"
        };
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

    private bool ShowSpecialStep(ForgeItem item)
    {
        if (item.Corruption is {} result)
        {
            Aim.Text="Corruption preview";
            Suggestion.Text="Corrupted   ·   "+result;
            Suggestion.Foreground=Ink("DangerBrush");
            Reason.Text="This ends the crafting branch. Other Vaal outcomes are possible.";
            return true;
        }
        if (Method.SelectedValue is not CraftMethod m || m.Process==ForgeProcess.Standard) return false;

        (Suggestion.Text,Reason.Text)=m.Process switch
        {
            ForgeProcess.Fracture=>("Fracture one modifier","The locked roll stays through removals. Desecrated rolls are excluded."),
            ForgeProcess.Mark=>("Choose a modifier to replace",
                "Mark one or more rolls. Reforging replaces each with a random, permanently fractured roll on the same side."),
            ForgeProcess.Reforge=>("Reforge or mark another roll","All marked modifiers will change together. You cannot mark again after fracturing."),
            ForgeProcess.Desecrate=>("Desecrate a "+(m.Side ?? "modifier"),
                (m.Removes ? "A random "+(m.Side ?? "modifier")+" will be lost. " : "")+
                "Choose a roll at the Well of Souls. The options are examples."),
            ForgeProcess.Reveal=>("Well of Souls   ·   Choose a "+m.Side,"Take one of these example rolls. The other choices will be discarded."),
            ForgeProcess.Echoes=>("Replace all choices","You can reroll these options once. The previous choices will be lost."),
            ForgeProcess.Light=>("Remove the desecrated roll","Omen of Light limits Annulment to the desecrated modifier."),
            ForgeProcess.Vaal=>("Random corruption","One roll ends the branch."),
            _=>("Preview a possible Vaal outcome","Estimates include every outcome. This preview forces one result.")
        };
        if (m.Removes || Category(m)==Corrupt) Suggestion.Foreground=Ink("DangerBrush");
        return true;
    }

    private void UpdateForecast()
    {
        if (_tree==null) return;
        UpdateEffect();
        var active=Active(IsGamble);
        var goal=active?.Scenario.Target ?? Goal;
        var minimum=active?.Scenario.Minimum ?? Minimum;
        string aim=active?.Report.Best==null ? "Upgrade checked" : "Aim for";
        if (active==null) aim="Upgrade";
        Aim.Text=active==null && !_sample && AutoPick.IsChecked==true ? "" :
            goal!=null ? aim+"   "+goal.Text.Replace("#",minimum?.ToString()) : "Explore a replacement";
        if (active?.Scenario.Alternatives.Length>0) Aim.Text=UpgradeSummary(active.Scenario);
        Aim.Visibility=Show(Aim.Text.Length>0);
        var original=_tree.Cursor<0;
        RollPreview.Visibility=Show(!original || Method.SelectedValue!=null);
        ValueChange.Visibility=Show(active!=null && original);
        if (active!=null)
            ValueChange.Text=SaleValues(active.Scenario);
        MatchHint.Visibility=Show(original && !_sample && _filters.Count>0);
        MatchHint.Text=MatchSummary()+"  Tick rolls to match them on trade.";
        Figures.Visibility=RiskBar.Visibility=Show(SelectedPlan!=null);
        if (SelectedPlan?.Outcome is {} preview)
        {
            AvgCost.Text=$"{preview.Spend:0.##} Ex";
            AvgGain.Text=Money(preview.Net)+" Ex";
            AvgGain.Foreground=Ink(preview.Net<0 ? "DangerBrush":"SuccessBrush");
            Risk.Text=Percent(preview.Loss);
            Risk.Foreground=RiskColor(preview.Loss);
            double loss=Math.Clamp(preview.Loss,0,1);
            RiskFill.Width=new GridLength(loss,GridUnitType.Star);
            RiskRest.Width=new GridLength(1-loss,GridUnitType.Star);
        }
        Suggestion.Foreground=Ink("TextBrush");
        Alternatives.Children.Clear();
        bool special=ShowSpecialStep(_tree.Item);
        OtherPaths.Visibility=Show(original);
        if (special && !original) return;
        if (!original)
        {
            bool hit=goal!=null && minimum is int min && _tree.Item.Hits(goal.Id,min);
            bool full=_tree.Item.Mods.Length==6;
            Suggestion.Text=hit ? (_tree.Item.Rarity=="Rare" ? "Target reached" : "Target rolled   ·   Make it rare") :
                full ? "All six slots filled" : "Review the new roll";
            if (hit) Suggestion.Foreground=Ink("SuccessBrush");
            Reason.Text="Virtual result. "+(full ? "Undo to keep the previous item, or try a replacement." :
                "Continue this branch or undo and try a different path.");
            if (active!=null && !hit)
            {
                string remaining=active.Scenario.Budget<10_000_000_000m ?
                    $"{DisplayCost(active.Scenario.Budget)} Ex left" : $"Up to {active.Report.Depth} paid step{(active.Report.Depth==1 ? "" : "s")}";
                Reason.Text=$"Estimated sale {DisplayCost(active.Scenario.Sell)} Ex   ·   {remaining}";
                if (SelectedPlan is {} plan)
                {
                    Suggestion.Text="Preview   ·   "+plan.Action;
                    Reason.Text+=$"   ·   {Percent(plan.Outcome.Hit)} hit";
                }
            }
            if (_tree.Item.Well!=null)
            {
                Suggestion.Text="Well of Souls";
                Reason.Text="Choose an offer below or reroll with Abyssal Echoes.";
            }
            else if (_tree.Item.Mods.Any(x=>x.MarkFloor!=null))
            {
                Suggestion.Text="Ready to reforge";
                Reason.Text="Choose the bench or mark another modifier.";
            }
            else if (hit && _tree.Item.Rarity=="Rare")
                Reason.Text="Stop here to keep this roll. Choose another currency only if you want to explore further.";
            else if (!hit && _suggested==null && _branchWork==null && _branch?.Stop==null && goal!=null && _base!.Sandbox!.Blocked(_tree.Item,goal))
            {
                Suggestion.Text="Target blocked";
                Suggestion.Foreground=Ink("PendingBrush");
                Reason.Text="A roll or a full side blocks this target. Try a removal, a replacement or Undo.";
            }
        }
        else if (SelectedPlan is {} first && _scenario is {} scenario && _forecast!=null)
        {
            var result=first.Outcome;
            Suggestion.Text="Preview   ·   "+first.Action;
            var hint=special ? Reason.Text : $"Resale on a miss {DisplayCost(scenario.Salvage)} Ex";
            string length=_forecast.Depth==1 ? "One step" : $"Up to {_forecast.Depth} steps";
            var next=first.Branches.Select(b=>b.Next).Distinct().ToArray();
            if (!special && next is [var step] && step is not ("Stop" or "Sell at target"))
                hint="Then "+step;
            string goalText=scenario.Alternatives.Length>0 ? "to hit a priced roll" : "to reach target";
            Reason.Text=$"{length}   ·   {Percent(result.Hit)} {goalText}   ·   "+hint;
        }
        else
        {
            var selected=Method.SelectedValue as CraftMethod;
            Suggestion.Text=selected==null ? "" : "Preview   ·   "+selected.Label;
            Reason.Text=selected==null ? "" :
                _forecast==null ? "Check market or set prices in Advanced." :
                Cost(selected)==null ? "Add the missing currency cost in Advanced." :
                Cost(selected)>_scenario?.Budget ? "Above the spending limit." : "No complete outcome estimate for this item.";
        }
        if (original && _forecast!=null)
        {
            var roi=_forecast.Plans.Where(p=>p.Outcome.Spend>0).MaxBy(p=>p.Outcome.Net/p.Outcome.Spend);
            foreach (var plan in _forecast.Plans)
            {
                var button=new Button{Content=plan.Action+"   ·   "+Money(plan.Outcome.Net)+" Ex"+
                    (plan==roi && plan.Outcome.Net>0 ? "   ·   Best ROI" : ""),Margin=new(0,0,0,4)};
                button.Click+=(_,_)=>SelectMaterial(plan.Start!);
                Alternatives.Children.Add(button);
            }
        }
        if (_forecast?.Missing is {Length:>0} missing)
            Alternatives.Children.Add(Line("Unpriced   ·   "+string.Join(", ",missing),"PendingBrush",13));
        Alternatives.Children.Add(Line(Model,"MutedBrush",13));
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
        if (_tree is not {Cursor:>=0} tree) return;
        var action=tree.Steps[tree.Cursor];
        tree.Undo();
        RenderBranch(action);
    }

    private async void Repeat_Click(object sender,RoutedEventArgs e) => await Run(RepeatPath);

    internal async Task RepeatPath(CancellationToken token)
    {
        if (_tree==null || _base?.Sandbox is not {} rules || Method.SelectedValue is not CraftMethod method ||
            Goal is not {} goal || Minimum is not int minimum) return;
        var path=_tree.Sequence().Append(method).ToArray();
        if (SelectedPlan==null && path.Any(m=>m.Process!=ForgeProcess.Standard)) return;
        var cursor=_tree.Cursor;
        var plan=SelectedPlan;
        var scenario=Active(IsGamble)?.Scenario;
        var trial=await Task.Run(()=>plan?.Start!=null && scenario!=null ?
            rules.RepeatPolicy(plan,scenario,1000,Random.Shared.Next(),token) :
            rules.Repeat(path,goal.Id,minimum,1000,Random.Shared.Next(),token),token);
        token.ThrowIfCancellationRequested();
        if (_tree.Cursor!=cursor || !ReferenceEquals(Method.SelectedValue,method) || Goal!=goal || Minimum!=minimum) return;
        Trials.Children.Clear();
        string result=plan!=null && scenario?.Alternatives.Length>0 ? "hit a priced upgrade" : "reached the rare target";
        Trials.Children.Add(Line($"{trial.Hits:N0} / {trial.Count:N0} {result}","SuccessBrush",15));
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
