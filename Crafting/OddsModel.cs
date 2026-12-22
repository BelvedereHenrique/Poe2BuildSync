namespace Poe2BuildSync.Crafting;

// Mechanics the odds model handles beyond the registered boot actions.
// Price returns the cost of one material, or null when it has no current price.
// Types maps an affix to its modifier types and enables the Homogenising omens.
// Known lists modifiers that can sit on a scanned item without being in the natural pool.
internal sealed record OddsExtras(int ItemLevel, Func<string, double?> Price, CraftMethod[] Forges, bool Fracture,
    CraftMethod[] Bones, bool Necromancy, bool Echoes, IReadOnlyDictionary<string, int[]>? Types = null, Affix[]? Known = null, bool Batch = true, Func<string,bool>? Enabled = null);

// Probability model for affix crafting. It is driven by data, not by equipment class: a pool of
// modifiers with groups, sides, levels and weights, plus the registered crafting methods.
//
// Assumptions, stated because the game does not publish them:
// - An added modifier is drawn from every currently legal modifier in proportion to its weight.
// - A removed or fractured modifier is drawn uniformly from the eligible modifiers.
// - Draws within one action happen in sequence and each sees the item left by the previous draw.
// - A desecration reveal offers three independent weighted draws from the legal pool of its side.
// Legality mirrors RoutePlanner.Outcomes. OddsTests checks that both produce the same outcomes.
//
// States keep, per modifier, only what future actions can observe: its interchangeable class, whether it is
// an exact target, a locked roll, a fracture or desecrated. Classes with identical weights, sides, floors and
// types that no target or grant touches are symmetric, so they share one kind and the state only counts them.
// Rare items never become magic again, so they use a coarser layout that ignores magic-only grants.
internal sealed class OddsModel : ICraftModel<ulong, CraftMethod>
{
    internal static readonly CraftMethod Restart = new("New base", "Any", "Normal");
    // Forgemark materials for armour and belts. The player marks modifiers. The Reforging Bench replaces each
    // with a random modifier on the same side, which is fractured. An item with a fracture cannot be marked.
    // Greater and Perfect Forgemarks only roll modifiers of level 35 and 50 or higher.
    internal static readonly CraftMethod ScarletHide = new("Scarlet Hide", "Rare", "Rare", Removes: true, Replaces: true);
    internal static readonly CraftMethod IncurableHide = ScarletHide with { Currency = "Incurable Hide", Floor = 35 };
    internal static readonly CraftMethod UndyingHide = ScarletHide with { Currency = "Undying Hide", Floor = 50 };
    internal const int ForgeLevel = 64;
    internal static readonly CraftMethod FracturingOrb = new("Fracturing Orb", "Rare", "Rare");
    // Abyss bones for armour. Gnawed needs item level 64 or lower. Ancient only offers modifiers of level 40 or higher.
    internal static readonly CraftMethod GnawedRib = new("Gnawed Rib", "Rare", "Rare", Reveals: true);
    internal static readonly CraftMethod PreservedRib = new("Preserved Rib", "Rare", "Rare", Reveals: true);
    internal static readonly CraftMethod AncientRib = new("Ancient Rib", "Rare", "Rare", Reveals: true, Floor: 40);
    // Exclusive abyssal modifiers appear from this item level. Their weights are unpublished.
    internal const int ExclusiveLevel = 65;
    internal static readonly CraftMethod HomogenisingExalt = BootActions.Exalt with { Omen = "Omen of Homogenising Exaltation" };
    internal static readonly CraftMethod HomogenisingRegal = BootActions.Regal with { Omen = "Omen of Homogenising Coronation" };

    private const int TargetFlag = 1, LockFlag = 2, FractureFlag = 4, DesecratedFlag = 8;
    // Marks the scanned item. An identical-looking item reached later has unknown modifier levels, so it is a
    // different state and Omen of Whittling is not offered there.
    // The high bits are outside the six packed tokens. A missed reveal retains
    // the fallback offer and the floor for one optional second look.
    private const ulong Scanned = 1UL << 62;
    private const ulong EchoPending = 1UL << 63;
    private const ulong Metadata = EchoPending | Scanned;
    internal static readonly CraftMethod Echo = new("Omen of Abyssal Echoes", "Rare", "Rare")
        { Hint = "reroll the missed reveal once" };
    private static readonly string[] Rarities = ["Normal", "Magic", "Rare"];

    private sealed record Table(double[] Other, bool[] HasOther, double[] Target, bool[] HasTarget, bool Weighted);
    private sealed record Grant(int Kind, bool Target);
    private sealed record Layout(int[] Side, int[] Members, ulong[] Conflicts, string[] Names, string[] Display, ulong[] Types,
        Dictionary<int, Table> Tables, Dictionary<CraftMethod, Grant[]?> Grants, Dictionary<string, int> KindOf)
    {
        // Permanent and desecrated rolls still block their groups and contribute types.
        internal int Seal(int token, int flag) => token | flag;
    }

    private readonly Layout _early, _rare;
    private readonly int[] _promote;
    private readonly HashSet<string> _targets;
    private readonly CraftMethod[] _methods;
    private readonly Func<CraftMethod, double?> _cost;
    private readonly double? _restart;
    private readonly OddsExtras? _extras;
    private readonly int _goal;
    private ulong? _root;
    private int[] _lowest = [];
    private readonly Dictionary<int, Affix?> _observed = [];

    internal ulong Fresh => 0;
    internal int Kinds => _rare.Side.Length;

    internal OddsModel(IReadOnlyCollection<Affix> pool, IReadOnlyDictionary<string, Affix> catalog, string[] targets,
        CraftMethod[] methods, IReadOnlyDictionary<string, int>? weights, Func<CraftMethod, double?> cost,
        double? restart, bool merge = true, OddsExtras? extras = null)
    {
        _targets = targets.ToHashSet();
        _goal = targets.Length;
        _methods = methods;
        _cost = cost;
        _restart = restart;
        _extras = extras;
        var inPool = pool.Select(a => a.Id).ToHashSet();

        // Resolve what each granting method can add before classes are fixed.
        var grantMods = new Dictionary<CraftMethod, Affix[]?>();
        foreach (var method in methods.Where(m => m.Grants != null))
        {
            if (method.Replaces && catalog.TryGetValue(method.Grants!, out var forced) && forced.Special != null)
                grantMods[method] = forced.Supported && forced.Special == method.Currency ? [forced] : null;
            else
                grantMods[method] = method.Grants!.Split('|').Where(inPool.Contains).Select(id => catalog[id]).ToArray();
        }
        var all = pool.Concat(grantMods.Values.SelectMany(g => g ?? [])).Concat(extras?.Known ?? [])
            .DistinctBy(a => a.Id).ToArray();
        // An exclusive modifier can share a group with an ordinary one without sharing its types.
        static string ClassKey(Affix a) => a.Side + "|" + string.Join("+", a.Groups.Order(StringComparer.Ordinal)) +
            (a.Natural ? "" : "|special");
        var classes = all.GroupBy(ClassKey).Select(g => g.ToArray()).ToArray();
        if (classes.Any(c => c.Count(a => _targets.Contains(a.Id)) > 1))
            throw new NotSupportedException("Two targets share a modifier group.");
        var floors = methods.Select(m => m.Floor).Concat(extras?.Forges.Select(m => m.Floor) ?? [])
            .Concat(extras?.Bones.Select(m => m.Floor) ?? []).Append(0).Distinct().ToArray();
        var top = pool.GroupBy(a => a.Family).ToDictionary(g => g.Key, g => g.Max(a => a.Level));
        bool Eligible(Affix a, int floor) => inPool.Contains(a.Id) && (a.Level >= floor || top[a.Family] < floor);
        // Types only split kinds when an enabled method reads them.
        bool typed = extras?.Types != null && methods.Any(m => m.Omen == HomogenisingExalt.Omen || m.Omen == HomogenisingRegal.Omen);
        ulong TypesOf(Affix[] c)
        {
            ulong mask = 0;
            if (typed && c.Select(a => extras!.Types!.GetValueOrDefault(a.Id)).FirstOrDefault(t => t != null) is { } types)
                foreach (var type in types.Where(t => t is >= 0 and < 64)) mask |= 1UL << type;
            return mask;
        }

        Layout Build(bool rareOnly)
        {
            var granted = grantMods.Where(g => !rareOnly || g.Key.From == "Rare").SelectMany(g => g.Value ?? [])
                .Select(ClassKey).ToHashSet();
            // A class is symmetric when only its own members block it and nothing singles it out.
            string Signature(Affix[] c)
            {
                var key = ClassKey(c[0]);
                bool alone = c[0].Groups.Length == 1 && classes.Count(o => o[0].Groups.Intersect(c[0].Groups).Any()) == 1;
                if (!merge || !alone || granted.Contains(key) || c.Any(a => _targets.Contains(a.Id))) return "class:" + key;
                return c[0].Side + ":" + TypesOf(c) + ":" + string.Join(";", floors.Select(f =>
                {
                    var mods = c.Where(a => Eligible(a, f)).ToArray();
                    return mods.Any(a => weights?.ContainsKey(a.Id) != true)
                        ? $"?{mods.Length}:{key}" : mods.Sum(a => (long)weights![a.Id]).ToString();
                }));
            }
            var kinds = classes.GroupBy(Signature).Select(g => g.ToArray()).ToArray();
            if (kinds.Length > 62) throw new NotSupportedException("Too many modifier classes.");
            static string Words(string family) => System.Text.RegularExpressions.Regex.Replace(family, "([a-z])([A-Z])", "$1 $2");
            var layout = new Layout(kinds.Select(k => k[0][0].Side == "prefix" ? 0 : 1).ToArray(),
                kinds.Select(k => k.Length).ToArray(), new ulong[kinds.Length],
                kinds.Select(k => k.Length == 1 ? ClassKey(k[0][0]) : $"{k.Length} similar {k[0][0].Side} groups").ToArray(),
                kinds.Select(k => string.Join(" / ", k.Select(c => Words(c[0].Family)))).ToArray(),
                kinds.Select(k => TypesOf(k[0])).ToArray(), [], [], []);
            for (int i = 0; i < kinds.Length; i++)
            {
                foreach (var mod in kinds[i].SelectMany(c => c)) layout.KindOf[mod.Id] = i;
                if (kinds[i].Length > 1) continue;
                for (int j = 0; j < kinds.Length; j++)
                    if (kinds[j].Length == 1 && kinds[j][0][0].Groups.Intersect(kinds[i][0][0].Groups).Any())
                        layout.Conflicts[i] |= 1UL << j;
            }
            foreach (var floor in floors)
            {
                var table = new Table(new double[kinds.Length], new bool[kinds.Length], new double[kinds.Length],
                    new bool[kinds.Length], true);
                bool weighted = weights != null;
                for (int i = 0; i < kinds.Length; i++)
                {
                    // Members of a merged kind have equal totals, so the first member represents each.
                    foreach (var mod in kinds[i][0].Where(a => Eligible(a, floor)))
                    {
                        int weight = 0;
                        if (weights?.TryGetValue(mod.Id, out weight) != true) weighted = false;
                        if (_targets.Contains(mod.Id)) { table.Target[i] += weight; table.HasTarget[i] = true; }
                        else { table.Other[i] += weight; table.HasOther[i] = true; }
                    }
                }
                layout.Tables[floor] = table with { Weighted = weighted };
            }
            foreach (var (method, mods) in grantMods)
                layout.Grants[method] = mods?.Select(a => new Grant(layout.KindOf[a.Id], _targets.Contains(a.Id))).ToArray();
            return layout;
        }
        _early = Build(false);
        _rare = Build(true);
        _promote = new int[_early.Side.Length];
        foreach (var (id, kind) in _early.KindOf) _promote[kind] = _rare.KindOf[id];
    }

    private Layout For(int rarity) => rarity == 2 ? _rare : _early;

    // Encodes an observed item. Throws NotSupportedException for states this model cannot represent.
    // The root item is the only state whose modifier levels are known, which Omen of Whittling needs.
    internal ulong Encode(string rarity, IEnumerable<Affix> mods, IReadOnlySet<string> locked, bool root = false)
    {
        var index = Array.IndexOf(Rarities, rarity);
        if (index < 0) throw new NotSupportedException("Unsupported rarity.");
        var tokens = new List<int>();
        var levels = new List<(int Token, int Level)>();
        if (root) _observed.Clear();
        foreach (var mod in mods)
        {
            if (!For(index).KindOf.TryGetValue(mod.Id, out var kind)) throw new NotSupportedException($"{mod.Text} has no odds model yet.");
            var token = Token(kind, (_targets.Contains(mod.Id) ? TargetFlag : 0) | (locked.Contains(mod.Id) ? LockFlag : 0) |
                (mod.Fractured ? FractureFlag : 0) | (mod.Desecrated ? DesecratedFlag : 0));
            tokens.Add(token);
            levels.Add((token, mod.Level));
            if (root && !_observed.TryAdd(token, mod)) _observed[token] = null;
        }
        if (tokens.Count > 6) throw new NotSupportedException("Unsupported item layout.");
        var state = Pack(index, tokens);
        if (root && levels.Count > 0)
        {
            state |= Scanned;
            _root = state;
            _lowest = levels.Where(l => l.Level == levels.Min(x => x.Level)).Select(l => l.Token).ToArray();
        }
        return state;
    }

    private static int Token(int kind, int flags) => (kind + 1) << 4 | flags;
    private static int KindOf(int token) => (token >> 4) - 1;

    private static ulong Pack(int rarity, List<int> tokens)
    {
        tokens.Sort();
        ulong state = (ulong)rarity;
        for (int i = 0; i < tokens.Count; i++) state |= (ulong)tokens[i] << (2 + 10 * i);
        return state;
    }

    private static List<int> Unpack(ulong state)
    {
        var tokens = new List<int>(6);
        for (state = (state & ~Metadata) >> 2; state != 0; state >>= 10) tokens.Add((int)(state & 1023));
        return tokens;
    }

    internal int Targets(ulong state) => Unpack(state).Count(t => (t & TargetFlag) != 0);
    public bool Goal(ulong state) => (state & 3) == 2 && Targets(state) == _goal;

    // True when every target present before is still present after.
    internal bool Keeps(ulong before, ulong after)
    {
        // Target classes are never merged, so their kinds translate one to one between layouts.
        int Rare(ulong state, int token) => (state & 3) == 2 ? KindOf(token) : _promote[KindOf(token)];
        var left = Unpack(after).Where(t => (t & TargetFlag) != 0).Select(t => Rare(after, t)).ToHashSet();
        return Unpack(before).All(t => (t & TargetFlag) == 0 || left.Contains(Rare(before, t)));
    }

    internal string Describe(ulong state) => Rarities[state & 3] + " · " + string.Join(", ", Unpack(state).Select(t =>
        ((t & TargetFlag) != 0 ? "target " : "") + ((t & FractureFlag) != 0 ? "fractured " : "") +
        ((t & DesecratedFlag) != 0 ? "desecrated " : "") + For((int)(state & 3)).Names[KindOf(t)]));

    // Legal additions with their weights. Mirrors RoutePlanner.Outcomes for a single draw.
    // A type mask keeps only kinds that share a modifier type with it.
    private static List<(int Token, double Weight)> Draw(Layout layout, List<int> tokens, int limit, Table table, int side,
        ulong? types = null)
    {
        Span<int> present = stackalloc int[layout.Side.Length];
        Span<int> used = stackalloc int[2];
        ulong blocked = 0;
        foreach (var token in tokens)
        {
            var kind = KindOf(token);
            present[kind]++;
            used[layout.Side[kind]]++;
            blocked |= layout.Conflicts[kind];
        }
        var result = new List<(int, double)>();
        for (int kind = 0; kind < layout.Side.Length; kind++)
        {
            if (side >= 0 && layout.Side[kind] != side || used[layout.Side[kind]] >= limit) continue;
            if (types is { } mask && (layout.Types[kind] & mask) == 0) continue;
            int free = layout.Members[kind] > 1 ? layout.Members[kind] - present[kind]
                : (blocked >> kind & 1) != 0 || present[kind] > 0 ? 0 : 1;
            if (free == 0) continue;
            if (table.HasTarget[kind]) result.Add((Token(kind, TargetFlag), table.Target[kind]));
            if (table.HasOther[kind]) result.Add((Token(kind, 0), free * table.Other[kind]));
        }
        return result;
    }

    // Granted modifiers always form their own class, so a free slot and group decide whether they fit.
    private static List<(int Token, double Weight)> DrawGrant(Layout layout, List<int> tokens, Grant[] grants) =>
        grants.Where(g => Slot(layout, tokens, g.Kind)).Select(g => (Token(g.Kind, g.Target ? TargetFlag : 0), 1.0)).ToList();

    private static bool Slot(Layout layout, List<int> tokens, int kind)
    {
        if (tokens.Count(t => layout.Side[KindOf(t)] == layout.Side[kind]) >= 3) return false;
        foreach (var token in tokens)
        {
            var other = KindOf(token);
            if (other == kind || (layout.Conflicts[other] >> kind & 1) != 0) return false;
        }
        return true;
    }

    private static List<int> With(List<int> tokens, int token) => [..tokens, token];
    private static List<int> Without(List<int> tokens, int index)
    {
        var copy = new List<int>(tokens);
        copy.RemoveAt(index);
        return copy;
    }

    private static List<int>? Removable(Layout layout, List<int> tokens, int side)
    {
        var result = new List<int>();
        for (int i = 0; i < tokens.Count; i++)
        {
            if ((tokens[i] & FractureFlag) != 0 || side >= 0 && layout.Side[KindOf(tokens[i])] != side) continue;
            if ((tokens[i] & LockFlag) != 0) return null;
            result.Add(i);
        }
        return result.Count == 0 ? null : result;
    }

    private static int SideOf(CraftMethod method) => method.Side switch { "prefix" => 0, "suffix" => 1, _ => -1 };
    private static ulong TypesOn(Layout layout, List<int> tokens)
    {
        ulong mask = 0;
        foreach (var token in tokens)
        {
            var types = layout.Types[KindOf(token)];
            if (types == 0) return 0; // An unknown type could change the entire draw pool.
            mask |= types;
        }
        return mask;
    }

    // Every outcome of one action with its chance. Null when the action is illegal or unmodeled here.
    // Whittle lists the positions of the lowest-level modifiers, known only for the scanned item.
    private static (List<(List<int> Tokens, double Chance)> Outcomes, bool Known)? Apply(Layout layout, List<int> tokens,
        CraftMethod method, List<int>? whittle)
    {
        if (method.Reveals) return null;
        if (method.Omen == "Omen of Light")
        {
            // Removes only the desecrated modifier, so the outcome is certain.
            var index = tokens.FindIndex(t => (t & DesecratedFlag) != 0);
            if (index < 0 || (tokens[index] & (LockFlag | FractureFlag)) != 0) return null;
            return ([(Without(tokens, index), 1)], true);
        }
        var current = new List<(List<int> Tokens, double Chance)> { (tokens, 1) };
        bool known = true;
        if (method.Replaces)
        {
            layout.Grants.TryGetValue(method, out var grants);
            if (method.Grants != null && (grants == null || DrawGrant(layout, tokens, grants).Count == 0)) return null;
            List<int>? losses;
            if (method.Omen == "Omen of Whittling")
            {
                // The lowest-level modifier goes. Ties are equally likely. Fractures and desecration block it.
                if (whittle == null || tokens.Any(t => (t & (FractureFlag | DesecratedFlag)) != 0) ||
                    whittle.Any(i => (tokens[i] & LockFlag) != 0)) return null;
                losses = whittle;
            }
            else losses = Removable(layout, tokens, SideOf(method));
            if (losses == null) return null;
            var table = layout.Tables[method.Floor];
            known = grants != null || table.Weighted;
            var result = new List<(List<int>, double)>();
            foreach (var loss in losses)
            {
                var reduced = Without(tokens, loss);
                var gains = grants != null ? DrawGrant(layout, reduced, grants) : Draw(layout, reduced, 3, table, -1);
                if (gains.Count == 0) return null;
                if (grants != null && gains.Count > 1) known = false;
                var total = gains.Sum(g => g.Weight);
                foreach (var (token, weight) in gains)
                    result.Add((With(reduced, token), (total > 0 ? weight / total : 0) / losses.Count));
            }
            return (result, known);
        }
        bool homogenising = method.Omen == HomogenisingExalt.Omen || method.Omen == HomogenisingRegal.Omen;
        for (int draw = 0; draw < method.Draws; draw++)
        {
            var next = new List<(List<int>, double)>();
            foreach (var (item, chance) in current)
            {
                if (method.Removes)
                {
                    if (Removable(layout, item, draw == 0 ? SideOf(method) : -1) is not { } losses) return null;
                    foreach (var loss in losses) next.Add((Without(item, loss), chance / losses.Count));
                    continue;
                }
                List<(int Token, double Weight)> gains;
                if (draw == 0 && method.Grants != null)
                {
                    if (!layout.Grants.TryGetValue(method, out var grants) || grants == null) return null;
                    int side = SideOf(method);
                    gains = DrawGrant(layout, item, grants).Where(g => side < 0 || layout.Side[KindOf(g.Token)] == side).ToList();
                    if (gains.Count > 1) known = false;
                }
                else
                {
                    var table = layout.Tables[draw == 0 ? method.Floor : 0];
                    known &= table.Weighted;
                    // The new modifier must share a type with one already on the item.
                    ulong? types = homogenising ? TypesOn(layout, item) : null;
                    if (types == 0) return null;
                    gains = Draw(layout, item, draw == 0 && method.To == "Magic" ? 1 : 3, table,
                        draw == 0 && method.Draws == 1 ? SideOf(method) : -1, types);
                }
                if (gains.Count == 0) return null;
                var total = gains.Sum(g => g.Weight);
                foreach (var (token, weight) in gains) next.Add((With(item, token), chance * (total > 0 ? weight / total : 0)));
            }
            current = next;
        }
        if (method.Draws == 4 && SideOf(method) is >= 0 and var required)
        {
            // The side omen's selection process is unverified, so only the possible results are kept.
            current = current.Where(o => o.Tokens.Count(t => layout.Side[KindOf(t)] == required) == 3).ToList();
            known = false;
            if (current.Count == 0) return null;
        }
        return (current, known);
    }

    public IEnumerable<Move<ulong, CraftMethod>> Moves(ulong state)
    {
        var rarity = (int)(state & 3);
        var tokens = Unpack(state);
        var layout = For(rarity);
        // Other moves accept the fallback. Only a reroll pays for the omen.
        if ((state & EchoPending) != 0 && _extras is { Echoes: true } extras)
        {
            var pending = tokens.Single(t => (t & DesecratedFlag) != 0);
            var prior = new List<int>(tokens);
            prior.Remove(pending);
            int side = layout.Side[KindOf(pending)];
            int floor = (state & Scanned) != 0 ? AncientRib.Floor : 0;
            if (Reveal(layout, prior, side, floor, Echo, extras.Price(Echo.Currency), false) is { } reroll)
                yield return reroll;
        }
        List<int>? whittle = null;
        if (state == _root && _lowest.Length > 0)
        {
            // Match each lowest-level modifier to its own position in the canonical order.
            whittle = [];
            foreach (var token in _lowest)
                whittle.Add(Enumerable.Range(0, tokens.Count).First(i => tokens[i] == token && !whittle.Contains(i)));
        }
        foreach (var method in _methods)
        {
            if (method.From != Rarities[rarity] || Apply(layout, tokens, method, whittle) is not { } result) continue;
            int next = Array.IndexOf(Rarities, method.To);
            bool promote = next == 2 && rarity != 2;
            yield return new(method, result.Outcomes.Select(o => new Branch<ulong>(
                Pack(next, promote ? o.Tokens.Select(t => Token(_promote[KindOf(t)], t & 15)).ToList() : o.Tokens),
                result.Known ? o.Chance : null)).ToArray(), _cost(method));
        }
        if (rarity == 2 && _extras != null)
            foreach (var move in Extras(layout, tokens, _extras, state == _root ? _observed : null)) yield return move;
        if (_restart is { } price && (state & ~Scanned) != Fresh && tokens.All(t => (t & LockFlag) == 0))
            yield return new(Restart, [new(Fresh, 1)], price);
    }

    private static Move<ulong, CraftMethod> RareMove(CraftMethod action, IEnumerable<(List<int> Tokens, double Chance)> outcomes,
        bool known, double? cost) =>
        new(action, outcomes.Select(o => new Branch<ulong>(Pack(2, o.Tokens), known ? o.Chance : null)).ToArray(), cost);

    // Fracturing, forging and desecration on a rare item.
    private static IEnumerable<Move<ulong, CraftMethod>> Extras(Layout layout, List<int> tokens, OddsExtras extras,
        Dictionary<int, Affix?>? observed)
    {
        bool fractured = tokens.Any(t => (t & FractureFlag) != 0);
        bool desecrated = tokens.Any(t => (t & DesecratedFlag) != 0);
        if (extras.Fracture && !fractured && tokens.Any(t => (t & TargetFlag) != 0))
        {
            // One random fracturable modifier is locked for good. Desecrated modifiers cannot be fractured.
            // Without a target on the item the orb could only lock something unwanted, so it is not offered.
            var eligible = Enumerable.Range(0, tokens.Count).Where(i => (tokens[i] & DesecratedFlag) == 0).ToArray();
            if (eligible.Length >= 4)
                yield return RareMove(FracturingOrb, eligible.Select(i =>
                {
                    var copy = new List<int>(tokens);
                    copy[i] = layout.Seal(copy[i], FractureFlag);
                    return (copy, 1.0 / eligible.Length);
                }), true, extras.Price(FracturingOrb.Currency));
        }
        if (!fractured)
        {
            // The player marks one or two modifiers that are not targets, locks or desecrated.
            var markable = Enumerable.Range(0, tokens.Count)
                .Where(i => (tokens[i] & (TargetFlag | LockFlag | DesecratedFlag)) == 0).ToArray();
            var choices = markable.Select(i => new[] { i })
                .Concat(markable.SelectMany(i => markable.Where(j => j > i).Select(j => new[] { i, j })))
                .DistinctBy(c => string.Join(",", c.Select(i => tokens[i]).Order())).ToArray();
            foreach (var forge in extras.Forges)
            foreach (var marks in choices)
            {
                if (marks.Length > 1 && !extras.Batch) continue;
                var table = layout.Tables[forge.Floor];
                var reduced = new List<int>(tokens);
                foreach (var i in marks.OrderByDescending(i => i)) reduced.RemoveAt(i);
                var current = new List<(List<int> Tokens, double Chance)> { (reduced, 1) };
                bool stuck = false;
                foreach (var mark in marks)
                {
                    var next = new List<(List<int>, double)>();
                    foreach (var (item, chance) in current)
                    {
                        var gains = Draw(layout, item, 3, table, layout.Side[KindOf(tokens[mark])]);
                        var total = gains.Sum(g => g.Weight);
                        stuck |= gains.Count == 0;
                        foreach (var (token, weight) in gains)
                            next.Add((With(item, layout.Seal(token, FractureFlag)), chance * (total > 0 ? weight / total : 0)));
                    }
                    current = next;
                }
                if (stuck || current.Count == 0) continue;
                var sides = marks.Select(i => layout.Side[KindOf(tokens[i])]).Distinct().ToArray();
                var exact = marks.Length == 1 ? observed?.GetValueOrDefault(tokens[marks[0]]) : null;
                yield return RareMove(forge with
                {
                    MarkedId = exact?.Id,
                    Mark = exact?.Label ?? string.Join(" and ", marks.Select(i => layout.Display[KindOf(tokens[i])])),
                    Side = sides.Length == 1 ? sides[0] == 0 ? "prefix" : "suffix" : null
                }, current, table.Weighted, extras.Price(forge.Currency) * marks.Length);
            }
        }
        if (fractured || desecrated || tokens.Count >= 6) yield break;
        int prefixes = tokens.Count(t => layout.Side[KindOf(t)] == 0), suffixes = tokens.Count - prefixes;
        foreach (var bone in extras.Bones)
        for (int side = 0; side < 2; side++)
        {
            // Exclusive abyssal modifiers are suffixes and take at least one option from item level 65.
            // Their weights are unpublished, so those reveals are left out.
            if ((side == 0 ? prefixes : suffixes) >= 3 || side == 1 && extras.ItemLevel >= ExclusiveLevel) continue;
            // With both sides open only a Necromancy omen decides where the modifier lands.
            string? omen = null;
            double? cost = extras.Price(bone.Currency);
            if ((side == 0 ? suffixes : prefixes) < 3)
            {
                if (!extras.Necromancy) continue;
                omen = side == 0 ? "Omen of Sinistral Necromancy" : "Omen of Dextral Necromancy";
                if (extras.Enabled?.Invoke(omen) == false) continue;
                cost += extras.Price(omen);
            }
            var action = bone with
            {
                Side = side == 0 ? "prefix" : "suffix", Omen = omen,
                Hint = "take the target at the Well of Souls"
            };
            if (Reveal(layout, tokens, side, bone.Floor, action, cost, extras.Echoes) is { } move)
                yield return move;
        }
    }

    private static Move<ulong, CraftMethod>? Reveal(Layout layout, List<int> tokens, int side, int floor,
        CraftMethod action, double? cost, bool allowEcho)
    {
        var table = layout.Tables[floor];
        var offers = Draw(layout, tokens, 3, table, side);
        var total = offers.Sum(o => o.Weight);
        var wanted = offers.Where(o => (o.Token & TargetFlag) != 0).Sum(o => o.Weight);
        if (wanted <= 0 || total <= 0) return null;
        var miss = Math.Pow(1 - wanted / total, 3);
        var branches = new List<Branch<ulong>>();
        foreach (var (token, weight) in offers)
        {
            bool hit = (token & TargetFlag) != 0;
            if (!hit && total <= wanted) continue;
            var chance = hit ? (1 - miss) * weight / wanted : miss * weight / (total - wanted);
            if (chance <= 0) continue;
            var state = Pack(2, With(tokens, layout.Seal(token, DesecratedFlag)));
            if (!hit && allowEcho) state |= EchoPending | (floor == AncientRib.Floor ? Scanned : 0);
            branches.Add(new(state, table.Weighted ? chance : null));
        }
        return new(action, branches.ToArray(), cost);
    }
}
