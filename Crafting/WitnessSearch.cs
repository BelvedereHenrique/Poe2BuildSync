namespace Poe2BuildSync.Crafting;

// Unit-cost reachability on a finite graph. A path represents possible outcomes, not a retry policy.
internal static class WitnessSearch
{
    internal static TStep[]? Shortest<TState, TKey, TStep>(TState start, Func<TState, TKey> key,
        Func<TState, bool> goal, Func<TState, IEnumerable<(TState State, TStep Step)>> expand)
        where TKey : notnull
    {
        if (goal(start)) return [];
        var root = key(start);
        var seen = new HashSet<TKey> { root };
        var parents = new Dictionary<TKey, (TKey Parent, TStep Step)>();
        var queue = new Queue<(TState State, TKey Key)>();
        queue.Enqueue((start, root));
        while (queue.TryDequeue(out var node))
        {
            foreach (var (next, step) in expand(node.State))
            {
                var id = key(next);
                if (!seen.Add(id)) continue;
                parents.Add(id, (node.Key, step));
                if (goal(next))
                {
                    var path = new Stack<TStep>();
                    while (parents.TryGetValue(id, out var edge))
                    {
                        path.Push(edge.Step);
                        id = edge.Parent;
                    }
                    return path.ToArray();
                }
                queue.Enqueue((next, id));
            }
        }
        return null;
    }
}
