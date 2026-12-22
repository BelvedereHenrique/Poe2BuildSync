namespace Poe2BuildSync.Crafting;

// Weight-free verdicts. They hold for every positive weighting of the same possible outcomes.
// Sure: some strategy finishes within a fixed number of actions whatever the outcomes.
// AlmostSure: some strategy finishes with probability 1 given unlimited attempts and no restart.
// Possible: at least one sequence of outcomes finishes. Unknown: the search did not finish.
internal enum Reach { Unknown, Unreachable, Possible, AlmostSure, Sure }
internal enum MoveSafety { Unknown, DeadEnd, Risky, NoChange, Safe, Guaranteed }

internal sealed record Branch<TState>(TState State, double? Chance = null);
internal sealed record Move<TState, TAction>(TAction Action, Branch<TState>[] Branches, double? Cost = null);

internal interface ICraftModel<TState, TAction> where TState : notnull
{
    bool Goal(TState state);
    IEnumerable<Move<TState, TAction>> Moves(TState state);
}

internal sealed class CraftGraph<TState, TAction> where TState : notnull
{
    // Chance is null unless every outcome has a known chance and they sum to one.
    internal sealed record Edge(TAction Action, int[] Next, double[]? Chance, double? Cost);

    private readonly List<TState> _states = [];
    private readonly List<Edge[]?> _edges = [];
    private readonly List<bool> _goal = [];
    private Reach[] _reach = [];
    private int[] _sure = [];
    private int[] _level = [];

    public IReadOnlyList<TState> States => _states;
    public bool Complete { get; private set; } = true;
    public int Count => _states.Count;
    public Reach Reach(int state) => _reach[state];
    public int SureSteps(int state) => _sure[state];
    public IReadOnlyList<Edge> Moves(int state) => _edges[state] ?? [];
    public bool Goal(int state) => _goal[state];

    private CraftGraph() { }

    // Unexpanded states remain Unknown. Every verdict is then a lower bound and never Unreachable.
    internal static CraftGraph<TState, TAction> Explore(ICraftModel<TState, TAction> model, TState start,
        int limit = 200_000, CancellationToken token = default) =>
        Explore(model, start, s => s, limit, token);

    internal static CraftGraph<TState, TAction> Explore<TKey>(ICraftModel<TState, TAction> model, TState start,
        Func<TState, TKey> key, int limit = 200_000, CancellationToken token = default) where TKey : notnull
    {
        var graph = new CraftGraph<TState, TAction>();
        var index = new Dictionary<TKey, int>();
        int Add(TState state)
        {
            var k = key(state);
            if (index.TryGetValue(k, out var id)) return id;
            id = graph._states.Count;
            index.Add(k, id);
            graph._states.Add(state);
            graph._edges.Add(null);
            graph._goal.Add(model.Goal(state));
            return id;
        }
        Add(start);
        for (int current = 0; current < graph._states.Count; current++)
        {
            token.ThrowIfCancellationRequested();
            if (graph._goal[current])
            {
                graph._edges[current] = [];
                continue;
            }
            if (graph._states.Count > limit)
            {
                graph.Complete = false;
                continue;
            }
            var edges = new List<Edge>();
            foreach (var move in model.Moves(graph._states[current]))
            {
                if (move.Branches.Length == 0) continue;
                var merged = new Dictionary<int, double>();
                bool known = true;
                foreach (var branch in move.Branches)
                {
                    var next = Add(branch.State);
                    known &= branch.Chance is > 0;
                    merged[next] = merged.GetValueOrDefault(next) + (branch.Chance ?? 0);
                }
                var keys = merged.Keys.Order().ToArray();
                var chance = keys.Select(k => merged[k]).ToArray();
                known &= Math.Abs(chance.Sum() - 1) < 1e-9;
                edges.Add(new(move.Action, keys, known ? chance : null, move.Cost));
            }
            graph._edges[current] = edges.ToArray();
        }
        graph.Analyze();
        return graph;
    }

    private bool Expanded(int state) => _edges[state] != null;

    private List<(int State, int Move)>[] Predecessors(Func<int, int, bool> allowed)
    {
        var pred = new List<(int, int)>[Count];
        for (int s = 0; s < Count; s++) pred[s] = [];
        for (int s = 0; s < Count; s++)
            for (int m = 0; m < Moves(s).Count; m++)
                if (allowed(s, m))
                    foreach (var t in Moves(s)[m].Next) pred[t].Add((s, m));
        return pred;
    }

    // States from which a goal is reachable with probability 1 using only allowed moves.
    // Greatest fixpoint: drop moves that can leave the region, then keep states that still reach a goal.
    internal bool[] AlmostSure(Func<int, int, bool> allowed, out int[] level)
    {
        var region = new bool[Count];
        for (int s = 0; s < Count; s++) region[s] = true;
        var pred = Predecessors(allowed);
        while (true)
        {
            level = Enumerable.Repeat(-1, Count).ToArray();
            var queue = new Queue<int>();
            for (int s = 0; s < Count; s++)
                if (_goal[s] && region[s]) { level[s] = 0; queue.Enqueue(s); }
            while (queue.TryDequeue(out var t))
                foreach (var (s, m) in pred[t])
                    if (level[s] < 0 && region[s] && Expanded(s) && Moves(s)[m].Next.All(n => region[n]))
                    {
                        level[s] = level[t] + 1;
                        queue.Enqueue(s);
                    }
            bool changed = false;
            for (int s = 0; s < Count; s++)
                if (region[s] && level[s] < 0) { region[s] = false; changed = true; }
            if (!changed) return region;
        }
    }

    private void Analyze()
    {
        // Possible: backward reachability through any outcome.
        var pred = Predecessors((_, _) => true);
        var possible = new bool[Count];
        var queue = new Queue<int>();
        for (int s = 0; s < Count; s++)
            if (_goal[s]) { possible[s] = true; queue.Enqueue(s); }
        while (queue.TryDequeue(out var t))
            foreach (var (s, _) in pred[t])
                if (!possible[s]) { possible[s] = true; queue.Enqueue(s); }

        // Sure: attractor by layers. A move qualifies once every distinct outcome is already sure.
        _sure = Enumerable.Repeat(-1, Count).ToArray();
        var waiting = new Dictionary<(int, int), int>();
        for (int s = 0; s < Count; s++)
            if (_goal[s]) { _sure[s] = 0; queue.Enqueue(s); }
        while (queue.TryDequeue(out var t))
            foreach (var (s, m) in pred[t])
            {
                if (_sure[s] >= 0) continue;
                var left = waiting.TryGetValue((s, m), out var w) ? w - 1 : Moves(s)[m].Next.Length - 1;
                waiting[(s, m)] = left;
                if (left == 0) { _sure[s] = _sure[t] + 1; queue.Enqueue(s); }
            }

        var almost = AlmostSure((_, _) => true, out _level);
        _reach = new Reach[Count];
        for (int s = 0; s < Count; s++)
            _reach[s] = _sure[s] >= 0 ? Crafting.Reach.Sure : almost[s] ? Crafting.Reach.AlmostSure :
                possible[s] ? Crafting.Reach.Possible : Complete ? Crafting.Reach.Unreachable : Crafting.Reach.Unknown;
    }

    internal MoveSafety Safety(int state, int move)
    {
        var next = Moves(state)[move].Next;
        if (next.All(n => n == state)) return MoveSafety.NoChange;
        if (next.All(n => _reach[n] == Crafting.Reach.Sure)) return MoveSafety.Guaranteed;
        if (next.All(n => _reach[n] >= Crafting.Reach.AlmostSure)) return MoveSafety.Safe;
        if (!Complete) return MoveSafety.Unknown;
        if (next.Any(n => _reach[n] >= Crafting.Reach.Possible)) return MoveSafety.Risky;
        return next.Any(n => _reach[n] == Crafting.Reach.Unknown) ? MoveSafety.Unknown : MoveSafety.DeadEnd;
    }

    // Following progressing moves reaches a goal with probability 1 within the almost-sure region.
    internal bool Progress(int state, int move) => _level[state] > 0 &&
        Moves(state)[move].Next.All(n => _level[n] >= 0) && Moves(state)[move].Next.Any(n => _level[n] < _level[state]);

    // Minimum expected cost to a goal. Only moves with known chances, a positive cost and permission
    // from the filter take part. States that cannot finish with probability 1 get null.
    // Howard policy iteration: start from a policy that is certain to finish, solve its expected cost
    // exactly as a linear system, switch every state to its best move and repeat until nothing changes.
    internal (double?[] Cost, int[] Choice, bool Converged) Optimize(Func<int, Edge, double?> cost,
        Func<int, Edge, bool>? allowed = null, CancellationToken token = default)
    {
        var costs = new double[Count][];
        for (int s = 0; s < Count; s++)
            costs[s] = Moves(s).Select(e => e.Chance != null && (allowed?.Invoke(s, e) ?? true) && cost(s, e) is > 0 and var c
                ? c : double.NaN).ToArray();
        var region = AlmostSure((s, m) => !double.IsNaN(costs[s][m]), out var level);
        var order = Enumerable.Range(0, Count).Where(s => region[s] && !_goal[s]).OrderBy(s => level[s]).ToArray();
        var choice = Enumerable.Repeat(-1, Count).ToArray();
        bool Inside(int s, int m) => !double.IsNaN(costs[s][m]) && _edges[s]![m].Next.All(n => region[n]);
        foreach (var s in order)
            choice[s] = Enumerable.Range(0, _edges[s]!.Length)
                .First(m => Inside(s, m) && _edges[s]![m].Next.Any(n => level[n] < level[s]));
        var value = new double[Count];
        bool converged = order.Length == 0;
        for (int round = 0; round < 500 && !converged; round++)
        {
            token.ThrowIfCancellationRequested();
            if (!Solve(order, choice, (s, m) => costs[s][m], value, token)) break;
            converged = true;
            foreach (var s in order)
            {
                var edges = _edges[s]!;
                double best = value[s];
                for (int m = 0; m < edges.Length; m++)
                {
                    if (m == choice[s] || !Inside(s, m)) continue;
                    var v = Backup(s, edges[m], costs[s][m], value);
                    if (v < best - 1e-10 * Math.Max(1, best)) { best = v; choice[s] = m; converged = false; }
                }
            }
        }
        return (value.Select((v, s) => region[s] ? (double?)v : null).ToArray(), choice, converged);
    }

    internal (double?[] Cost, int[] Choice, bool Converged) ExpectedCost() => Optimize((_, e) => e.Cost);

    // Expected value of one move with its self-loop solved in closed form.
    private static double Backup(int s, Edge e, double cost, double[] value)
    {
        double v = cost, stay = 0;
        for (int i = 0; i < e.Next.Length; i++)
            if (e.Next[i] == s) stay += e.Chance![i]; else v += e.Chance![i] * value[e.Next[i]];
        return stay >= 1 ? double.PositiveInfinity : v / (1 - stay);
    }

    // Solves value = amount + P?value for a fixed policy over the listed states. Goals count as zero.
    // BiCGSTAB handles the long retry loops that make plain sweeps crawl. Sweeps then confirm the fixed point.
    private bool Solve(int[] states, int[] choice, Func<int, int, double> amount, double[] value, CancellationToken token)
    {
        int n = states.Length;
        if (n == 0) return true;
        var local = new Dictionary<int, int>(n);
        for (int i = 0; i < n; i++) local[states[i]] = i;
        var start = new int[n + 1];
        var cols = new List<int>();
        var vals = new List<double>();
        var b = new double[n];
        for (int i = 0; i < n; i++)
        {
            int s = states[i];
            var e = _edges[s]![choice[s]];
            double stay = 0;
            for (int k = 0; k < e.Next.Length; k++) if (e.Next[k] == s) stay += e.Chance![k];
            if (stay >= 1) return false;
            for (int k = 0; k < e.Next.Length; k++)
            {
                if (e.Next[k] == s || _goal[e.Next[k]]) continue;
                if (!local.TryGetValue(e.Next[k], out var j)) return false;
                cols.Add(j);
                vals.Add(e.Chance![k] / (1 - stay));
            }
            b[i] = amount(s, choice[s]) / (1 - stay);
            start[i + 1] = cols.Count;
        }
        void Apply(double[] x, double[] y)
        {
            for (int i = 0; i < n; i++)
            {
                double sum = x[i];
                for (int k = start[i]; k < start[i + 1]; k++) sum -= vals[k] * x[cols[k]];
                y[i] = sum;
            }
        }
        static double Dot(double[] x, double[] y) { double d = 0; for (int i = 0; i < x.Length; i++) d += x[i] * y[i]; return d; }
        var xs = new double[n];
        for (int i = 0; i < n; i++) xs[i] = value[states[i]];
        double[] r = new double[n], shadow = new double[n], pv = new double[n], v = new double[n], sv = new double[n], t = new double[n];
        Apply(xs, r);
        for (int i = 0; i < n; i++) shadow[i] = r[i] = b[i] - r[i];
        double norm = Math.Sqrt(Dot(b, b)), rho = 1, alpha = 1, omega = 1;
        for (int iteration = 0; iteration < 20_000 && Math.Sqrt(Dot(r, r)) > 1e-13 * norm; iteration++)
        {
            token.ThrowIfCancellationRequested();
            double next = Dot(shadow, r);
            if (Math.Abs(next) < double.Epsilon * 1e10 || omega == 0) break;
            double beta = next / rho * (alpha / omega);
            for (int i = 0; i < n; i++) pv[i] = r[i] + beta * (pv[i] - omega * v[i]);
            Apply(pv, v);
            alpha = next / Dot(shadow, v);
            for (int i = 0; i < n; i++) sv[i] = r[i] - alpha * v[i];
            Apply(sv, t);
            double tt = Dot(t, t);
            omega = tt > 0 ? Dot(t, sv) / tt : 0;
            for (int i = 0; i < n; i++) { xs[i] += alpha * pv[i] + omega * sv[i]; r[i] = sv[i] - omega * t[i]; }
            rho = next;
            if (double.IsNaN(alpha) || double.IsNaN(omega)) { Array.Fill(xs, 0); break; }
        }
        // Gauss-Seidel confirmation. It also finishes the job if the Krylov solve stalled.
        for (int sweep = 0; sweep < 200_000; sweep++)
        {
            token.ThrowIfCancellationRequested();
            double change = 0;
            for (int i = 0; i < n; i++)
            {
                double sum = b[i];
                for (int k = start[i]; k < start[i + 1]; k++) sum += vals[k] * xs[cols[k]];
                change = Math.Max(change, Math.Abs(sum - xs[i]) / Math.Max(1e-9, Math.Abs(sum)));
                xs[i] = sum;
            }
            if (change <= 1e-11)
            {
                for (int i = 0; i < n; i++) value[states[i]] = xs[i];
                return true;
            }
        }
        return false;
    }

    // Expected total of a per-move quantity under a fixed policy. Null where the policy cannot finish.
    internal double? Evaluate(int[] choice, Func<int, Edge, double> amount, int start = 0, CancellationToken token = default)
    {
        if (_goal[start]) return 0;
        var reached = new List<int> { start };
        var seen = new HashSet<int> { start };
        for (int i = 0; i < reached.Count; i++)
        {
            var s = reached[i];
            if (choice[s] < 0 || _edges[s]![choice[s]].Chance == null) return null;
            foreach (var n in _edges[s]![choice[s]].Next) if (!_goal[n] && seen.Add(n)) reached.Add(n);
        }
        var value = new double[Count];
        return Solve(reached.ToArray(), choice, (s, m) => amount(s, _edges[s]![m]), value, token) ? value[start] : null;
    }

    // Budget-aware plan: for every state and remaining budget, the move that maximizes the chance of reaching
    // a goal before the money runs out. The budget is cut into equal levels. A cost that falls between levels
    // is charged as the lower or higher level at random in the right proportion, so spending stays unbiased.
    // Moves cheaper than one level therefore link states within a level. In-place sweeps settle those.
    // Stopping the sweeps early only understates the chance, so the plan stays a valid policy.
    // Trials reports its real odds with exact costs.
    internal sealed class BudgetPlan
    {
        private readonly CraftGraph<TState, TAction> _graph;
        private readonly double[][] _costs;
        private readonly float[][] _value;
        private readonly Dictionary<(int State, int Level), int[]> _rankings = [];
        internal int Truncated { get; private set; }
        internal double Unit { get; }
        internal double Budget { get; }

        internal BudgetPlan(CraftGraph<TState, TAction> graph, double[][] costs, double budget, int levels, int sweeps,
            CancellationToken token)
        {
            _graph = graph;
            _costs = costs;
            Budget = budget;
            int count = graph.Count;
            levels = Math.Max(20, Math.Min(levels, 24_000_000 / Math.Max(1, count)));
            Unit = budget > 0 ? budget / levels : 1;
            // Closest states to a goal first, so one sweep carries values along favorable paths.
            var distance = Enumerable.Repeat(-1, count).ToArray();
            var pred = graph.Predecessors((s, m) => !double.IsNaN(costs[s][m]));
            var queue = new Queue<int>();
            for (int s = 0; s < count; s++) if (graph._goal[s]) { distance[s] = 0; queue.Enqueue(s); }
            while (queue.TryDequeue(out var t))
                foreach (var (s, _) in pred[t])
                    if (distance[s] < 0) { distance[s] = distance[t] + 1; queue.Enqueue(s); }
            var order = Enumerable.Range(0, count).Where(s => distance[s] > 0).OrderBy(s => distance[s]).ToArray();
            _value = new float[levels + 1][];
            var paid = new float[count];
            for (int level = 0; level <= levels; level++)
            {
                token.ThrowIfCancellationRequested();
                var current = _value[level] = level == 0 ? new float[count] : (float[])_value[level - 1].Clone();
                if (level == 0) for (int s = 0; s < count; s++) if (graph._goal[s]) current[s] = 1;
                foreach (var s in order) paid[s] = Best(s, level, false);
                for (int sweep = 0; sweep < sweeps; sweep++)
                {
                    bool changed = false;
                    foreach (var s in order)
                    {
                        var best = Math.Max(paid[s], Best(s, level, true));
                        if (best > current[s] + 2e-5f) { current[s] = best; changed = true; }
                    }
                    if (!changed) break;
                }
            }
        }

        private double Quality(int s, int m, int level)
        {
            var e = _graph._edges[s]![m];
            double scaled = _costs[s][m] / Unit;
            int whole = (int)Math.Floor(scaled);
            if (!double.IsFinite(scaled) || scaled > level + 1 || whole > level) return -1;
            double part = scaled - whole, low = 0, high = 0, stay = 0;
            var upper = _value[level - whole];
            var lower = level - whole > 0 ? _value[level - whole - 1] : null;
            for (int i = 0; i < e.Next.Length; i++)
            {
                // A cheap move that leaves the item unchanged refers to its own value. Solve that in closed form.
                if (whole == 0 && e.Next[i] == s) stay += e.Chance![i]; else high += e.Chance![i] * upper[e.Next[i]];
                if (lower != null) low += e.Chance![i] * lower[e.Next[i]];
            }
            return ((1 - part) * high + part * low) / (1 - (1 - part) * stay);
        }

        private float Best(int s, int level, bool cheap)
        {
            double best = 0;
            var costs = _costs[s];
            for (int m = 0; m < costs.Length; m++)
                if (!double.IsNaN(costs[m]) && costs[m] < Unit == cheap) best = Math.Max(best, Quality(s, m, level));
            return (float)best;
        }

        private int Level(double budget) => Math.Clamp((int)Math.Floor(budget / Unit + 1e-9), 0, _value.Length - 1);
        internal double Chance(int state, double budget) => _value[Level(budget)][state];

        // The move to make with this much left, or -1 to stop.
        internal int Choose(int state, double budget) =>
            !double.IsFinite(budget) || budget <= 0 ? -1 : Affordable(state, (decimal)budget);

        // A level shares a ranking, never an affordability decision. The balance can
        // cross several prices within the same level, in either direction.
        private int Affordable(int state, decimal left)
        {
            if (_graph._goal[state] || left <= 0) return -1;
            var level = Level((double)left);
            lock (_rankings)
            {
                if (!_rankings.TryGetValue((state, level), out var ranked))
                {
                    ranked = Enumerable.Range(0, _costs[state].Length)
                        .Where(m => double.IsFinite(_costs[state][m]))
                        .Select(m => (Move: m, Value: Quality(state, m, level)))
                        .Where(p => p.Value > 0).OrderByDescending(p => p.Value)
                        .Select(p => p.Move).ToArray();
                    _rankings[(state, level)] = ranked;
                }
                foreach (var m in ranked)
                    if ((decimal)_costs[state][m] is > 0 and var cost && cost <= left) return m;
                return -1;
            }
        }

        // Seeded trials with exact costs. Returns the sorted spend of finished runs, total spend and actions.
        internal (double[] Finished, double Spend, double Actions) Trials(int trials, int seed, int start = 0,
            CancellationToken token = default)
        {
            var rng = new Random(seed);
            var finished = new List<double>();
            double spend = 0, actions = 0;
            Truncated = 0;
            for (int t = 0; t < trials; t++)
            {
                token.ThrowIfCancellationRequested();
                int s = start, steps = 0;
                decimal left = (decimal)Budget;
                while (!_graph._goal[s] && steps++ < 1_000_000 && Affordable(s, left) is >= 0 and var m)
                {
                    var e = _graph._edges[s]![m];
                    var debit = (decimal)_costs[s][m];
                    if (debit <= 0 || debit > left) throw new InvalidOperationException("Invalid budget debit.");
                    left -= debit;
                    actions++;
                    var draw = rng.NextDouble();
                    int pick = e.Next.Length - 1;
                    for (int i = 0; i < e.Next.Length; i++)
                        if ((draw -= e.Chance![i]) < 0) { pick = i; break; }
                    s = e.Next[pick];
                }
                var paid = (double)((decimal)Budget - left);
                spend += paid;
                if (_graph._goal[s]) finished.Add(paid);
                else if (steps > 1_000_000) Truncated++;
            }
            finished.Sort();
            return (finished.ToArray(), spend / trials, actions / trials);
        }
    }

    // Levels default to what the graph size allows within a few seconds. Coarser levels make the plan a rougher
    // approximation. Trials recheck actual affordability at every action.
    internal BudgetPlan Plan(Func<int, Edge, double?> cost, double budget, int levels = 0, int sweeps = 6,
        CancellationToken token = default)
    {
        var costs = new double[Count][];
        long edges = 0;
        for (int s = 0; s < Count; s++)
        {
            costs[s] = Moves(s).Select(e => e.Chance != null && cost(s, e) is > 0 and var c ? c : double.NaN).ToArray();
            edges += Moves(s).Sum(e => e.Next.Length);
        }
        if (levels <= 0) levels = (int)Math.Clamp(120_000_000 / Math.Max(1, edges), 24, 240);
        return new(this, costs, budget, levels, sweeps, token);
    }

    // Seeded trials of a fixed policy. Returns sorted totals of finished runs and the count that hit the step cap.
    internal (double[] Totals, int Unfinished) Simulate(int[] choice, Func<int, Edge, double> amount, int trials, int seed,
        int start = 0, int cap = 1_000_000, CancellationToken token = default)
    {
        var rng = new Random(seed);
        var totals = new List<double>(trials);
        int unfinished = 0;
        for (int t = 0; t < trials; t++)
        {
            token.ThrowIfCancellationRequested();
            int s = start, steps = 0;
            decimal total = 0;
            while (!_goal[s] && steps++ < cap && choice[s] >= 0)
            {
                var e = _edges[s]![choice[s]];
                total += (decimal)amount(s, e);
                var draw = rng.NextDouble();
                int pick = e.Next.Length - 1;
                for (int i = 0; i < e.Next.Length; i++)
                    if ((draw -= e.Chance![i]) < 0) { pick = i; break; }
                s = e.Next[pick];
            }
            if (_goal[s]) totals.Add((double)total); else unfinished++;
        }
        totals.Sort();
        return (totals.ToArray(), unfinished);
    }
}
