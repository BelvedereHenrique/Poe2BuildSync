namespace Poe2BuildSync.Crafting;

// Only rank paths already validated by RoutePlanner. Material count is not market cost.
internal static class RouteChoices
{
    internal static CraftRoute[] Rank(IEnumerable<CraftRoute> routes, bool focus, Func<CraftRoute, MoveSafety>? safety = null) => routes
        .OrderBy(r => r.Steps.Any(s => s.Method.Removes))
        .ThenBy(r => r.Fresh)
        .ThenByDescending(r => safety?.Invoke(r) ?? MoveSafety.Unknown)
        .ThenByDescending(r => Policy.Certain(r.Steps[0]))
        .ThenBy(r => focus ? r.Steps[0].Pool.Length : 0)
        .ThenBy(r => r.Steps.Sum(s => s.Method.Materials.Length))
        .ThenBy(r => r.Steps[0].Pool.Length).ToArray();

    internal static string Group(CraftRoute route, bool hasItem)
    {
        var m = route.Steps[0].Method;
        if (route.Fresh && hasItem) return "Start fresh";
        if (m.MarkedId != null) return "Reforge one roll";
        if (route.Steps.Any(s=>s.Method.Removes)) return "Risk replacement";
        if (m.Reveals) return $"Reveal a {m.Side}";
        if (m.Grants != null) return "Use an essence";
        if (m.Side != null) return $"Focus on a {m.Side}";
        if (m.Floor > 0) return "Raise the floor";
        if (m.Draws > 1) return "Roll together";
        return hasItem ? "Keep my rolls" : "Start from normal";
    }

    internal static string Reason(CraftRoute route, bool hasItem)
    {
        var step = route.Steps[0];
        if (step.Method.MarkedId != null) return "The selected roll is lost. The replacement is random and permanent.";
        if (route.Steps.Any(s=>s.Method.Removes)) return "A modifier can be lost permanently.";
        if (route.Fresh && hasItem) return "Use a separate base. This item stays untouched.";
        if (step.Method.Reveals) return "The target may be absent from the choices.";
        if (Policy.Certain(step)) return "This step secures its modeled goal.";
        if (step.Method.Draws > 1) return "Multiple rolls share one action. Each changes the remaining pool.";
        if (step.Method.Side != null) return $"Limits the side to {step.Method.Side}. The tier can miss.";
        if (step.Method.Floor > 0) return "A higher level floor can narrow the pool.";
        return hasItem ? "Existing rolls stay. A miss can block the goal." : "Check the base and item level before spending.";
    }
}
