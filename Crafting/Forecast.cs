namespace Poe2BuildSync.Crafting;

// Costs use millionths of the original budget unit, rounded up per action.
internal sealed record Outcome(decimal Probability, int Next, bool Lost = false);
internal sealed record Decision(string Name, long Cost, Outcome[] Outcomes);
internal sealed record Forecast(decimal Success, decimal Destroyed, decimal Exhausted, decimal Loss, decimal Spend);
internal sealed record Trials(int Count, double Success, double Low, double High, double Mean, double Margin,
    long Median, long P90, double Exhausted, double Loss, double Destroyed);

internal sealed class Policy(Dictionary<int,Decision[]> states)
{
    internal const int Won = -1, Destroyed = -2, Stopped = -3;
    internal const long Scale = 1_000_000;
    internal static long Cost(decimal value) => checked((long)decimal.Ceiling(value * Scale));
    private readonly Dictionary<(int,long,int),(Forecast Result, Decision? Choice)> memo = new();

    // A fixed strategy has one decision per state. Only fully specified distributions enter this graph.
    internal Forecast Solve(long budget, int horizon, int state = 0)
    {
        if (state < 0) return new(state == Won ? 1 : 0, state == Destroyed ? 1 : 0, 0, 0, 0);
        if (budget < 0 || horizon is < 0 or > 64) throw new ArgumentOutOfRangeException();
        if (horizon == 0) return new(0,0,1,0,0);
        var key = (state,budget,horizon);
        if (memo.TryGetValue(key, out var saved)) return saved.Result;
        if (memo.Count >= 50000) throw new InvalidOperationException("Forecast state limit reached.");
        Forecast best = new(0,0,1,0,0);
        Decision? choice = null;
        foreach (var action in states[state])
        {
            if (action.Cost < 0 || action.Outcomes.Any(o => o.Probability <= 0) ||
                action.Outcomes.Sum(o => o.Probability) != 1m)
                throw new InvalidDataException("Unverified distribution.");
            if (action.Cost > budget) continue;
            decimal win = 0, destruction = 0, spent = action.Cost, exhausted = 0, lost = 0;
            foreach (var o in action.Outcomes)
            {
                var next = Solve(budget-action.Cost, horizon-1, o.Next);
                win += o.Probability * next.Success;
                destruction += o.Probability * next.Destroyed;
                spent += o.Probability * next.Spend;
                exhausted += o.Probability * next.Exhausted;
                lost += o.Probability * (o.Lost ? 1 : next.Loss);
            }
            if (choice == null || win > best.Success || win == best.Success &&
                (lost < best.Loss || lost == best.Loss && spent < best.Spend))
            {
                best = new(win,destruction,exhausted,lost,spent);
                choice = action;
            }
        }
        memo[key] = (best,choice);
        return best;
    }

    internal Trials Sample(long budget, int horizon, int count, int seed, CancellationToken token = default)
    {
        if (count is < 2 or > 100000) throw new ArgumentOutOfRangeException(nameof(count));
        Solve(budget,horizon);
        var rng = new Random(seed);
        long[] totals = new long[count];
        int wins = 0, lost = 0, destroyed = 0, exhausted = 0;
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            int state = 0, left = horizon;
            bool loss = false;
            while (state >= 0 && left > 0 && memo[(state,budget-totals[i],left)].Choice is { } action)
            {
                totals[i] += action.Cost;
                var draw = rng.NextDouble();
                var selected = action.Outcomes[^1];
                foreach (var o in action.Outcomes)
                    if ((draw -= (double)o.Probability) < 0) { selected = o; break; }
                loss |= selected.Lost;
                state = selected.Next;
                left--;
            }
            if (loss) lost++;
            if (state == Won) wins++;
            else if (state == Destroyed) destroyed++;
            else if (state >= 0) exhausted++;
        }
        Array.Sort(totals);
        double n = count, p = wins/n, z = 1.959964, divisor = 1 + z*z/n;
        double center = (p+z*z/(2*n))/divisor;
        double radius = z*Math.Sqrt((p*(1-p)+z*z/(4*n))/n)/divisor;
        double mean = totals.Average(v => (double)v);
        double margin = z*Math.Sqrt(totals.Sum(v => Math.Pow(v-mean,2))/(n-1)/n);
        return new(count,p,Math.Max(0,center-radius),Math.Min(1,center+radius),mean,margin,
            totals[(count-1)/2],totals[(int)Math.Ceiling(n*.9)-1],exhausted/n,lost/n,destroyed/n);
    }

    internal static bool Certain(RouteStep step) => !step.Method.Reveals && step.Method.Draws == 1 &&
        (step.AnyRoll || step.Pool.Length == 1 && (step.AfterLoss == null || step.AfterLoss.Values.All(p => p.Length == 1)));

    internal static Policy? For(CraftRoute route, LabSettings settings, ExchangeHour? prices)
    {
        if (route.Steps.Any(s => !Certain(s)) || route.Fresh && settings.BaseCost == null) return null;
        Dictionary<int,Decision[]> graph = [];
        for (int i = 0; i < route.Steps.Length; i++)
        {
            var step = route.Steps[i];
            if (step.AnyRoll && i != route.Steps.Length-1) return null;
            var price = Quote.Price(step.Method.Materials.Select(m => new SpendLine(m,1)),prices,settings.League,settings.Unit);
            if (price.Total is not decimal cost || price.Known > 1000000000) return null;
            if (step.Method.Materials.Any(m => m != settings.Unit) && prices?.Current != true) return null;
            if (i == 0 && route.Fresh) cost += settings.BaseCost!.Value;
            graph[i] = [new(step.Method.Label,Cost(cost),[new(1,i+1 == route.Steps.Length ? Won : i+1)])];
        }
        return new(graph);
    }
}

internal sealed class Sandbox(BootCatalog catalog, CraftProject original)
{
    private readonly Stack<(CraftProject Project,string[] Used)> undo = new();
    public CraftProject Current { get; private set; } = original;
    public string[] Used { get; private set; } = [];
    internal Evidence[] FractureOptions()
    {
        var item = Current.Details.Current?.Item;
        if (item?.Rarity != "Rare" || item.Flags.Length > 0 || Current.Details.ReviewRequired != null ||
            Current.Target.Version != catalog.Version || Current.Details.LockLost(item) ||
            item.Rows.Any(r=>r.Fractured || r.Source is not ("Implicit" or "Prefix" or "Suffix"))) return [];
        var basis = catalog.Bases.SingleOrDefault(b=>b.Id == Current.Details.Current!.BaseId);
        if (basis == null || basis.Id != Current.Target.BaseId || item.Level != Current.Target.Level) return [];
        var rows = item.Rows.Where(r=>r.Source != "Implicit").ToArray();
        if (rows.Any(r=>r.Mod == null || r.Header == null ||
            InspectionReader.Candidates(catalog,r,basis,item.Level) is not [var matched] || matched.Id != r.Mod ||
            !matched.Natural && !r.Desecrated)) return [];
        if (catalog.Evaluate(Current.Target with { Mods=rows.Select(r=>r.Mod!).ToArray() },item).Status != PoolStatus.Eligible)
            return [];
        var eligible = rows.Where(r=>!r.Desecrated).ToArray();
        return eligible.Length >= 4 ? eligible : [];
    }

    internal void TryFracture(Evidence selected)
    {
        if (undo.Count >= 32 || !FractureOptions().Contains(selected))
            throw new InvalidOperationException("No reviewed fracture branch.");
        var obs = Current.Details.Current!;
        var fractured = selected with { Header=$"{{ Fractured {selected.Source} Modifier }}" };
        Evidence Mark(Evidence row) => row == selected ? fractured : row;
        undo.Push((Current,Used));
        Used = [..Used,"Fracturing Orb"];
        Current = Current with { Details = Current.Details with
        {
            Current = obs with { Item = obs.Item with { Rows=obs.Item.Rows.Select(Mark).ToArray(), Raw="Virtual" } },
            Locks = Current.Details.Locks?.Select(Mark).ToArray(),
            Strategy=null, LastOutcome=$"Virtual fracture · {selected.Text} is permanent"
        }};
    }

    public void Undo()
    {
        if (undo.TryPop(out var previous)) (Current,Used) = previous;
    }

    internal void Apply(CraftRoute route, Affix roll, Affix? gain, Affix[]? preceding = null)
    {
        if (route.Fresh || Current.Details.Current is not { } observation || undo.Count >= 32)
            throw new InvalidOperationException("Scan a starting item or reset the sandbox.");
        var planner = new RoutePlanner(catalog);
        var plan = planner.Plan(Current);
        var step = plan.Routes.Single(r => r.Name == route.Name).Steps[0];
        Affix[] draws = [..preceding ?? [], roll];
        if (draws.Length != step.Method.Draws ||
            draws.Where((a,i)=>!planner.NextDraw(observation.Item, step, draws[..i]).Contains(a)).Any() ||
            (step.AfterLoss == null ? gain != null : gain == null || !step.AfterLoss[roll.Id].Contains(gain)))
            throw new InvalidOperationException("This branch is unavailable.");
        var rows = observation.Item.Rows.ToList();
        foreach (var mod in draws)
        {
            if (step.Method.Removes) rows.RemoveAll(r => r.Mod == mod.Id);
            else
            {
                var added = Virtual(mod);
                if (step.Method.Reveals) added = added with { Header = $"{{ Desecrated {added.Source} Modifier }}" };
                rows.Add(added);
            }
        }
        if (gain != null)
        {
            var added = Virtual(gain);
            if (step.Method.MarkedId != null) added = added with { Header = $"{{ Fractured {added.Source} Modifier }}" };
            rows.Add(added);
        }
        var flags = observation.Item.Flags.Where(f=>f!="Desecrated" || rows.Any(r=>r.Desecrated)).ToArray();
        var item = observation.Item with { Rows = rows.ToArray(), Rarity = step.Method.To, Raw = "Virtual", Flags=flags };
        var delta = RoutePlanner.Compare(observation.Item,item,step,false,Current.Target.Mods);
        if (delta.Pause != null) throw new InvalidOperationException(delta.Pause);
        undo.Push((Current,Used));
        Used = [..Used,..step.Method.Materials];
        Current = Current with { Details = Current.Details with
        {
            Current = observation with { Item = item }, LastOutcome = delta.Outcome, Strategy = null
        }};
    }

    private static Evidence Virtual(Affix a)
    {
        var side = a.Side == "prefix" ? "Prefix" : "Suffix";
        return new(side,a.Text,$"{{ {side} Modifier (Tier: {a.Tier}) }}",a.Id);
    }
}
