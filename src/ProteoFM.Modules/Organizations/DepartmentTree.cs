namespace ProteoFM.Modules.Organizations;

internal sealed record DepartmentNode(Guid Id, Guid? ParentId, string Name, bool IsActive);

/// <summary>All departments of one organization, sorted by name, to walk up and down.</summary>
internal sealed class DepartmentTree(IReadOnlyCollection<DepartmentNode> nodes)
{
    private readonly Dictionary<Guid, DepartmentNode> known = nodes.ToDictionary(node => node.Id);
    private readonly ILookup<Guid?, Guid> children = nodes.ToLookup(node => node.ParentId, node => node.Id);

    public DepartmentNode? Find(Guid id) => known.GetValueOrDefault(id);

    /// <summary>Returns all departments, each one directly followed by everything below it.</summary>
    public IEnumerable<Guid> InOrder()
    {
        var open = new Stack<Guid>(children[null].Reverse());
        while (open.TryPop(out var next))
        {
            yield return next;
            foreach (var child in children[next].Reverse())
            {
                open.Push(child);
            }
        }
    }

    /// <summary>Returns every department below, without the department itself.</summary>
    public HashSet<Guid> Below(Guid id)
    {
        var found = new HashSet<Guid>();
        var open = new Queue<Guid>(children[id]);
        while (open.TryDequeue(out var next))
        {
            if (found.Add(next))
            {
                foreach (var child in children[next])
                {
                    open.Enqueue(child);
                }
            }
        }

        return found;
    }

    /// <summary>Returns the names from the top down to the given department.</summary>
    public IReadOnlyList<string> PathOf(Guid? id)
    {
        var names = new List<string>();
        for (var node = id is { } first ? Find(first) : null;
            node is not null;
            node = node.ParentId is { } parent ? Find(parent) : null)
        {
            names.Insert(0, node.Name);
        }

        return names;
    }
}
