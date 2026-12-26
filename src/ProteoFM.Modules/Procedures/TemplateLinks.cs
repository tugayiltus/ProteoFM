using System.Collections.Immutable;

namespace ProteoFM.Modules.Procedures;

/// <summary>A failed step of one template opens work from another one.</summary>
public readonly record struct TemplateLink(Guid TemplateId, Guid OpensId);

public static class TemplateLinks
{
    /// <summary>
    /// Says whether a template can open itself again, directly or over others. When there was no circle before, it is enough
    /// to ask for the template whose links change.
    /// </summary>
    /// <param name="links">All links of the organization as they would be after the change.</param>
    /// <param name="templateId">The template whose links change.</param>
    /// <returns>The shortest circle, with the template at both ends. Empty when there is none.</returns>
    public static ImmutableArray<Guid> FindCircle(IEnumerable<TemplateLink> links, Guid templateId) =>
        Loops.Find(links.ToLookup(link => link.TemplateId, link => link.OpensId), templateId);
}
