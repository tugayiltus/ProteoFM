using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Modules.Importing;

/// <summary>Imports buildings, floors and areas. A parent can stand further down in the file.</summary>
internal sealed class LocationImport(ProteoDbContext context, LocationService locations) : IImportRules
{
    public async Task<ImportPlan> CheckAsync(
        ActiveSession active, Facility site, IReadOnlyList<CheckedRow> rows, CancellationToken cancellationToken)
    {
        CheckedRow.RefuseRepeats(rows, ImportFields.Code, code => code);
        var codes = rows.SelectMany(row => new[] { row[ImportFields.Code], row[ImportFields.ParentCode] })
            .OfType<string>().Distinct().ToArray();
        var stored = await context.Locations.AsNoTracking()
            .Where(row => row.FacilityId == site.Id && codes.Contains(row.Code))
            .ToDictionaryAsync(row => row.Code, StringComparer.Ordinal, cancellationToken);
        var added = new Dictionary<string, Entry>(StringComparer.Ordinal);
        var entries = new List<Entry>();
        foreach (var row in rows.Where(row => row.Status == ImportRowStatus.New))
        {
            var code = row[ImportFields.Code];
            if (code is not null && stored.ContainsKey(code))
            {
                row.Skip(ImportFields.Code, "location.code_taken");
                continue;
            }

            var kind = row.ReadName<LocationKind>(ImportFields.Type);
            if (kind == LocationKind.Facility)
            {
                row.Refuse(ImportFields.Type, "not_supported");
            }

            var entry = new Entry(row, kind);
            // The type and the parent get errors of their own, so both are only filled in here.
            row.Refuse(LocationService.Check(entry.ToInput(LocationKind.Area, site.Id)));
            entries.Add(entry);
            if (code is not null)
            {
                added[code] = entry;
            }
        }

        var sources = new List<string> { ImportPlan.Source(site) };
        foreach (var entry in entries)
        {
            FindParent(entry, site, stored, added, sources);
        }

        var order = Sort(entries);
        foreach (var entry in entries.Except(order))
        {
            entry.Row.Refuse(ImportFields.ParentCode, "location.cycle");
        }

        return new ImportPlan(sources, async token =>
        {
            await locations.AddAsync(
                active, site.Id,
                [.. order.Select(entry => (entry.Id, entry.ToInput(entry.Kind!.Value, entry.Parent?.Id ?? entry.StoredParentId)))],
                token);
            return order.ToDictionary(entry => entry.Row.Position, entry => entry.Id);
        });
    }

    private static void FindParent(
        Entry entry, Facility site, Dictionary<string, Location> stored, Dictionary<string, Entry> added,
        List<string> sources)
    {
        var code = entry.Row[ImportFields.ParentCode];
        LocationKind? parentKind;
        var isActive = true;
        if (code is not null && added.TryGetValue(code, out var parent))
        {
            entry.Parent = parent;
            parentKind = parent.Kind;
        }
        else if (code is not null && stored.TryGetValue(code, out var location))
        {
            entry.StoredParentId = location.Id;
            parentKind = location.Kind;
            isActive = location.IsActive;
            sources.Add(ImportPlan.Source("location", location.Id, location.Version));
        }
        else if (code is null || code == site.Code)
        {
            entry.StoredParentId = site.Id;
            parentKind = LocationKind.Facility;
        }
        else
        {
            entry.Row.Refuse(ImportFields.ParentCode, "import.parent_missing");
            return;
        }

        if (parentKind is { } above && entry.Kind is { } kind and not LocationKind.Facility
            && LocationService.FindParentProblem(above, isActive, kind) is { } problem)
        {
            entry.Row.Refuse(ImportFields.ParentCode, problem);
        }
    }

    /// <returns>Parents before their children, without the entries that lead back to themselves.</returns>
    private static List<Entry> Sort(List<Entry> entries)
    {
        var children = entries.ToLookup(entry => entry.Parent);
        var order = children[null].ToList();
        for (var index = 0; index < order.Count; index++)
        {
            order.AddRange(children[order[index]]);
        }

        return order;
    }

    private sealed class Entry(CheckedRow row, LocationKind? kind)
    {
        public Guid Id { get; } = Guid.CreateVersion7();

        public CheckedRow Row { get; } = row;

        public LocationKind? Kind { get; } = kind;

        /// <summary>The parent in the file, or null when it is in the database.</summary>
        public Entry? Parent { get; set; }

        public Guid StoredParentId { get; set; }

        public NewLocation ToInput(LocationKind kind, Guid parentId) => new(
            kind, parentId, Row[ImportFields.Code] ?? string.Empty,
            Row[ImportFields.Name] ?? string.Empty, null);
    }
}
