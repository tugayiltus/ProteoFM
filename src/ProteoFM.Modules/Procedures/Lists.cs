using System.Collections.Immutable;

namespace ProteoFM.Modules.Procedures;

/// <summary>Code can build a list that was never set, or that holds nothing at a place, although the types say otherwise.</summary>
internal static class Lists
{
    public static bool HasGap<T>(this ImmutableArray<T> list)
        where T : class => list.IsDefault || list.Any(item => item is null);

    public static T[] Present<T>(this ImmutableArray<T> list)
        where T : class => list.IsDefault ? [] : [.. list.Where(item => item is not null)];
}
