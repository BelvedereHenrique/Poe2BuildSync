using Poe2BuildSync.Crafting;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;

namespace Poe2BuildSync;

// The plan area of the Routes page: budget sentence, market check, one recommendation and its alternatives.
public partial class CraftingView
{
    private MarketCheck? _market;
    private ExchangeHour? _latest;
    private decimal? _left;
    private string? _marketNote, _updateNote;
    private bool _binding;
    private CancellationTokenSource? _marketRequest;
    private Action? _finish;

    internal bool Planning => _busy;
    internal void ShowMarket(MarketCheck check)
    {
        _market = check;
        _marketNote = null;
        DrawPlan();
    }

    // Explores every outcome off the UI thread. Results are ignored once the project or rules change.
    private void StartAnalysis(CraftProject project, CraftPlan plan)
    {
        if (ReferenceEquals(_analyzed,project) && _latest?.Current != false && _weights?.Usable(_catalog) != false) return;
        _analysisCancel?.Cancel();
        _analyzed = project;
        _analysis = null;
        _odds = null;
        _oddsError = null;
        _busy = false;
        _left = null;
        _latest = null;
        _weights = null;
        SolverNote.Text = "";
        SolverNote.ToolTip = null;
        var lab = Settings;
        try
        {
            _weights = _store.Weights(_catalog.Slot);
            if (_weights?.Usable(_catalog) != true) _weights = null;
            _latest = _store.Latest();
            if (lab.Budget is decimal limit && Quote.Confirmed(_store.History(_profile,project.Id),lab) is decimal paid)
                _left = Math.Max(0, limit - paid);
        }
        catch (Exception ex) when (IsStorageError(ex)) { Message.Text = $"Saved odds or prices unavailable. {ex.Message}"; }
        if (plan.Complete || plan.Base.Length == 0) return;
        var cancel = _analysisCancel = new CancellationTokenSource();
        var catalog = _catalog;
        var weights = lab.Budget != null && _left == null ? null : _weights;
        var prices = _latest?.Current == true && _latest.Markets.ContainsKey(lab.League) ? _latest : null;
        var pricedProject = project with { Details = project.Details with { Lab = lab } };
        var budget = _left;
        _busy = true;
        var work = Task.Run(() =>
        {
            CraftAnalysis? result = null;
            OddsReport? odds = null;
            string? error = null, oddsError = null;
            var planner = new RoutePlanner(catalog);
            try { result = planner.Analyze(project,cancel.Token); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { error = ex.Message; }
            try { odds = planner.Odds(pricedProject,weights,prices,budget,cancel.Token); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { oddsError = ex.Message; }
            return (result,odds,error,oddsError);
        });
        void Apply()
        {
            if (work.Status != TaskStatus.RanToCompletion || cancel.IsCancellationRequested ||
                !ReferenceEquals(_analyzed,project) || !ReferenceEquals(catalog,_catalog)) return;
            var (result,odds,error,oddsError) = work.Result;
            _analysis = result;
            _odds = odds;
            _oddsError = oddsError;
            _busy = false;
            SolverNote.Text = error != null ? $"Outcome check failed · {error}" :
                result == null ? "" : result.Current == Reach.Unreachable && plan.Routes.Any(r =>
                    !r.Fresh && r.Steps.Any(s => s.Method.Reveals || s.Method.MarkedId != null))
                    ? "The outcome check excludes Forgemarks and Abyss reveals. Review their risks below."
                    : "Within the methods checked · " + CraftAnalysis.Describe(result.Current,result.SureSteps);
            SolverNote.ToolTip = result?.Summary;
            // An exception here would vanish inside the dispatcher operation, so report it instead.
            try { if (RoutePage.Visibility == Visibility.Visible) DrawRoutes(); }
            catch (Exception ex) { Message.Text = $"Could not draw the plan. {ex.GetType().Name}: {ex.Message}"; }
        }
        _finish = () => { try { work.Wait(); } catch (AggregateException) { } Apply(); };
        work.ContinueWith(_ => Dispatcher.InvokeAsync(Apply),TaskScheduler.Default);
    }

    // Test hook: waits for the background analysis and applies it on the calling thread.
    internal void AwaitPlan() => _finish?.Invoke();

    private void BindBudget()
    {
        var lab = Settings;
        _binding = true;
        if (!BudgetBox.IsKeyboardFocused) BudgetBox.Text = lab.Budget?.ToString("0.######",CultureInfo.CurrentCulture) ?? "";
        BudgetCurrency.ItemsSource = ExchangeHour.Units;
        BudgetCurrency.SelectedItem = lab.Unit;
        _binding = false;
        BudgetHint.Text = lab.Budget == null ? "No spending limit. Enter an amount to plan around it."
            : _left == null ? "Confirm or price previous spending to resume budget advice."
            : _left != lab.Budget ? $"{Money(_left,lab.Unit)} left after confirmed spend." : "";
        BudgetHint.Visibility = When(BudgetHint.Text.Length > 0);
    }

    private void Budget_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        Budget_Changed(sender,e);
    }

    private void Budget_Changed(object sender, RoutedEventArgs e)
    {
        if (_binding || _project == null || RoutePage.Visibility != Visibility.Visible) return;
        var lab = _project.Details.Lab;
        decimal? amount;
        try { amount = Amount(BudgetBox.Text); }
        catch (InvalidDataException ex)
        {
            BudgetHint.Text = ex.Message;
            BudgetHint.Visibility = Visibility.Visible;
            return;
        }
        var changed = lab with { Budget = amount, Unit = BudgetCurrency.SelectedItem as string ?? lab.Unit };
        if (changed == lab) return;
        _compare = true;
        Save(_project with { Details = _project.Details with { Lab = changed } });
    }

    private async void FetchWeights_Click(object sender, RoutedEventArgs e)
    {
        FetchWeights.IsEnabled = false;
        OddsStatus.Text = "Downloading prices and odds…";
        var problems = new List<string>();
        var catalog = _catalog;
        try
        {
            var prices = _store.Latest();
            if (prices?.Current != true && _retry <= DateTimeOffset.UtcNow)
            {
                _retry = DateTimeOffset.UtcNow.AddSeconds(15);
                prices = await Task.Run(() => ExchangeHour.Download(catalog.Rules.MarketIds,CancellationToken.None));
                _store.Cache(prices);
            }
        }
        catch (Exception ex) when (IsStorageError(ex) || ex is HttpRequestException or OperationCanceledException or KeyNotFoundException or FormatException)
        {
            if (ex is ExchangeDelay pause) _retry = pause.Retry;
            problems.Add($"Prices · {ex.Message}");
        }
        try
        {
            if (_weights?.Usable(catalog) != true)
            {
                var weights = await Task.Run(() => RollWeights.Download(catalog,CancellationToken.None));
                _store.CacheWeights(weights, catalog.Slot);
                if (catalog != _catalog) { FetchWeights.IsEnabled = true; return; }
                _weights = weights;

            }
        }
        catch (Exception ex) when (IsStorageError(ex) || ex is HttpRequestException or OperationCanceledException or KeyNotFoundException)
        {
            problems.Add($"Odds · {ex.Message}");
        }
        _updateNote = problems.Count == 0 ? null : "Update failed · " + string.Join(" · ",problems);
        FetchWeights.IsEnabled = true;
        _analyzed = null;
        ShowTab();
    }

    private async void CheckMarket_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null || _league.Length == 0) return;
        var league = _league;
        var targets = _project.Target.Mods.Where(_catalog.Mods.ContainsKey).Select(id => _catalog.Mods[id]).ToArray();
        var session = Session;
        _marketRequest?.Cancel();
        using var request = new CancellationTokenSource();
        _marketRequest = request;
        bool IsCurrent() => _marketRequest == request && !request.IsCancellationRequested && session == Session && league == _league;
        _marketNote = MarketLine.Text = "Searching the trade site…";
        try
        {
            var check = await TradeMarket.Check(league, targets, request.Token, _catalog.Slot, retry =>
            {
                if (IsCurrent()) _marketNote = MarketLine.Text = $"Search queued · starts after {retry.ToLocalTime():HH:mm:ss}.";
            });
            if (IsCurrent())
            {
                _market = check;
                _marketNote = null;
            }
        }
        catch (Exception ex) when (ex is NotSupportedException or HttpRequestException or OperationCanceledException or IOException
            or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        {
            if (IsCurrent())
                _marketNote = ex is HttpRequestException ? $"The trade site did not answer · {ex.Message}" : ex.Message;
        }
        finally
        {
            if (_marketRequest == request) _marketRequest = null;
        }
        if (RoutePage.Visibility == Visibility.Visible) DrawPlan();
    }

    private void CancelMarketSearch()
    {
        if (_marketRequest == null) return;
        _marketRequest.Cancel();
        _marketRequest = null;
        _marketNote = null;
    }

    private void OpenTrade_Click(object sender, RoutedEventArgs e)
    {
        if (_market == null) return;
        try { TradeMarket.Open(_market.Link); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _marketNote = $"Could not open the browser · {ex.Message}";
            DrawPlan();
        }
    }

    private void DrawPlan()
    {
        if (_project is not { } project) return;
        BindBudget();
        Strategies.Children.Clear();
        LeadFollow.Children.Clear();
        var lab = Settings;
        var odds = _odds?.Priced == true && _latest?.Current != true ? null : _odds;
        var unit = lab.Unit;
        var hasItem = project.Details.Current != null;
        var coin = unit.Replace(" Orb","");
        string Coins(double value) => $"{CraftStrategy.Amount(value)} {coin}";

        var market = _market is { } m && m.League == lab.League && m.Targets == string.Join("|",project.Target.Mods) ? m : null;

        MarketLine.Text = _marketNote ?? (market == null ? "" : market.Total == 0 ? "No candidate listings returned."
            : "Candidates · " + string.Join(" · ",market.Listings.Select(l => $"{l.Amount:0.##} {l.CurrencyName.Replace(" Orb","")}")) + $" · {market.Total:N0} listed. Verify exact tier, base and rolls before buying.");
        OpenTrade.Visibility = When(market != null);
        CheckMarket.Content = market == null ? "Check the market" : "Check again";
        CheckMarket.IsEnabled = _league.Length > 0;
        MarketLeague.Text = _league.Length == 0 ? "Trade league unavailable" : _league;
        OddsStatus.Text = _updateNote ?? string.Join(" · ",new[]
        {
            _latest == null ? "No prices yet" : $"Prices {_latest.Stamp}{(_latest.Current ? "" : ", stale")}",
            _weights == null ? "no odds yet" : $"odds from {_weights.Source}, {_weights.Fetched:dd MMM}"
        });
        if (_weights == null) FetchWeights.Style = (Style)FindResource("PrimaryButton"); else FetchWeights.ClearValue(StyleProperty);

        var strategies = odds?.Strategies ?? [];
        var lead = strategies.FirstOrDefault();
        var limit = odds?.Budget;
        string Key(CraftStrategy s) => limit != null && s.WithinBudget is { } p ? $"{CraftStrategy.TrialPercent(p)} within budget"
            : odds!.Priced && s.Cost is { } c ? $"about {Coins(c)}" : $"about {CraftStrategy.Amount(s.Actions)} actions";
        string Facts(CraftStrategy s) => limit != null && s.WithinBudget is { } p
            ? $"{CraftStrategy.TrialPercent(p)} finished within budget" +
                (s.Budgeted && s.Median is { } typical ? $" · finished crafts typically spend {Coins(typical)}" : "")
            : odds!.Priced && s.Cost is { } c ? $"About {Coins(c)} on average" + (s.Median is { } half ? $" · half of crafts finish within {CraftStrategy.Amount(half)}" : "")
            : $"About {CraftStrategy.Amount(s.Actions)} actions on average";
        string Warnings(CraftStrategy s) => string.Join("\n",new[]
        {
            limit != null && s.WithinBudget < 0.5 && odds!.Even is { } even
                ? $"A long shot. About {Coins(even)} gives an even chance" + (odds.Likely is { } likely ? $", {Coins(likely)} finishes 9 times in 10." : ".") : null,
            s.Loss > 0 ? $"This step has a {CraftStrategy.Percent(s.Loss)} chance to remove a target you already have." : null,
            s.Restarts ? "This model allows restarting on a new base." : null
        }.OfType<string>());
        string Details(CraftStrategy s) => string.Join("\n",new[]
        {
            s.Why,
            odds!.Priced && s.Cost is { } c ? $"Average spend {Coins(c)} over {CraftStrategy.Amount(s.Actions)} actions." : null,
            s.P90 is { } p90 ? $"Unlucky case · 9 in 10 finish within {(odds.Priced ? Coins(p90) : CraftStrategy.Amount(p90) + " actions")}." : null,
            limit != null && s.WithinBudget is { } p ? $"{CraftStrategy.TrialPercent(1 - p)} ended without finishing." : null,
            s.Hit > 0 ? $"{CraftStrategy.Percent(s.Hit)} chance the next step adds a target." : null,
            s.Follow.Length > 0 ? "After the next step · " + string.Join(" · ",s.Follow.Select(f => $"{CraftStrategy.Percent(f.Chance)} {f.Then}")) : null
        }.OfType<string>());
        UIElement Follow(CraftStrategy s, bool primary)
        {
            var method = s.Next.Reveals ? s.Next with { Hint = null } : s.Next;
            var route = _choices.FirstOrDefault(r => !(r.Fresh && hasItem) && r.Steps[0].Method == method);
            if (route == null) return new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("MutedBrush"),
                Text = s.Next == OddsModel.Restart ? "Restart estimate only. Verify the base price and budget before starting another item."
                    : hasItem ? "Forecast only. No validated guided step is available. Do not spend on this estimate."
                    : "Scan your item to follow this step by step." };
            var button = RouteButton(route,"Follow this step");
            if (primary) button.Style = (Style)FindResource("PrimaryButton");
            return button;
        }
        void Alternative(CraftStrategy s, string prefix)
        {
            var body = new StackPanel { Margin = new Thickness(0,6,0,4) };
            void Line(string text,string brush) { if (text.Length > 0) body.Children.Add(new TextBlock { Text = text,
                Foreground = (Brush)FindResource(brush), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,6) }); }
            Line($"Forecast · {s.Next.Label}","TextBrush");
            Line(Facts(s),"TextBrush");
            Line(Warnings(s),"PendingBrush");
            Line(Details(s),"MutedBrush");
            body.Children.Add(Follow(s,false));
            Strategies.Children.Add(new Expander { Header = $"{prefix}{s.Name} · {Key(s)}", Content = body, Margin = new Thickness(0,4,0,0) });
        }

        var notes = (odds?.Notes ?? []).Append(OddsReport.Assumptions)
            .Append(odds == null ? "" : $"Evaluated {odds.States:N0} item states. {odds.Source}.").Where(n => n.Length > 0);
        bool noPlan = false;
        string title, action = "", facts, warning = "";
        if (lab.Budget != null && (_left == null || _left <= 0 || _latest?.Current != true || !_latest.Markets.ContainsKey(lab.League)))
        {
            title = "Budget advice paused";
            facts = _left == null ? "Confirm or price prior spending." : _left <= 0 ? "No budget remaining." :
                "Update prices for the trade league in Settings.";
            noPlan = true;
        }
        else if (_odds?.Priced == true && _latest?.Current != true)
        {
            title = "Prices expired";
            facts = "Update prices before comparing strategies.";
            noPlan = true;
        }
        else if (project.Target.Mods.Any(id => _catalog.Mods.TryGetValue(id, out var a) && a.Special == "Desecration" &&
            project.Details.Current?.Item.Rows.Any(r => r.Desecrated && r.Mod == id) != true))
        {
            title = "Conditional Abyss reveal";
            facts = !project.Details.AllowReveals
                ? "Open Crafting methods and enable Desecration with Abyss bones to check this route."
                : "Exclusive suffix odds are unknown. Check the route requirements before using a Rib.";
            noPlan = true;
        }
        else if (_weights?.Usable(_catalog) != true)
        {
            title = "Estimate your chances and cost";
            facts = "Roll odds are not in the game files. Update prices and odds to rank plans by chance and cost, counting every miss.";
            noPlan = true;
        }
        else if (_busy)
        {
            title = "Working out your best plan…";
            facts = "Checking modeled outcomes and method limits.";
        }
        else if (_oddsError != null)
        {
            title = "The plan could not be calculated";
            facts = _oddsError;
            noPlan = true;
        }
        else if (lead == null)
        {
            title = odds == null ? "No odds for this goal yet" : limit != null ? "No funded plan found" : "No complete forecast available";
            facts = odds == null ? "Reveals and paused items are not modeled. The routes below still apply."
                : "Allow more crafting methods, or enter a base price in Simulate so starting over is an option.";
            noPlan = true;
        }
        else
        {
            title = limit == null ? lead.Name : $"Estimate for {Coins(limit.Value)}";
            var guided = _choices.Any(r => !r.Fresh && r.Steps[0].Method == lead.Next);
            action = (guided ? "Next · " : "Preview · ") + lead.Next.Label;
            facts = Facts(lead);
            warning = string.Join("\n", new[]{Warnings(lead), hasItem ? "" : "Starting base assumed owned. Purchase price excluded.",
                "Community estimates · Check conditions before spending."}.Where(t => t.Length > 0));
            LeadFollow.Children.Add(Follow(lead,true));
            foreach (var s in strategies.Skip(1)) Alternative(s,"");
            notes = notes.Prepend("").Prepend(Details(lead));
            if (limit != null && !lead.Budgeted) notes = notes.Prepend($"This is the {lead.Name.ToLowerInvariant()} plan. The ranking compares sampled policies only.");
        }
        LeadTitle.Text = title;
        LeadAction.Text = action;
        LeadAction.Visibility = When(action.Length > 0);
        LeadFacts.Text = facts;
        LeadWarning.Text = warning;
        LeadWarning.Visibility = When(warning.Length > 0);
        LeadFollow.Visibility = When(LeadFollow.Children.Count > 0);
        LeadDetailText.Text = string.Join("\n",notes);
        LeadDetails.Visibility = When(odds != null && !_busy);
        if (noPlan) AllRoutes.IsExpanded = true;
    }
}
