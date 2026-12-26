using System.Collections.Immutable;

namespace ProteoFM.Modules.Procedures;

/// <summary>Looks for ways that lead back to where they start.</summary>
internal static class Loops
{
    /// <returns>The shortest way from the start back to it, with the start at both ends. Empty when there is none.</returns>
    public static ImmutableArray<Guid> Find(ILookup<Guid, Guid> steps, Guid start)
    {
        var cameFrom = new Dictionary<Guid, Guid>();
        var open = new Queue<Guid>([start]);
        while (open.TryDequeue(out var current))
        {
            foreach (var next in steps[current])
            {
                if (next == start)
                {
                    return WayTo(current, start, cameFrom);
                }

                if (cameFrom.TryAdd(next, current))
                {
                    open.Enqueue(next);
                }
            }
        }

        return [];
    }

    private static ImmutableArray<Guid> WayTo(Guid last, Guid start, Dictionary<Guid, Guid> cameFrom)
    {
        var way = new List<Guid> { start };
        for (var current = last; current != start; current = cameFrom[current])
        {
            way.Add(current);
        }

        way.Add(start);
        way.Reverse();
        return [.. way];
    }
}
