using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Assistance;

/// <param name="Id">The transcript, file, finding or alarm. A text has none.</param>
/// <param name="Text">The words as they were when the suggestion was made.</param>
/// <param name="Version">The version of the source at that time.</param>
/// <param name="IsCurrent">False when the source says something else now. It can then only be rejected.</param>
public sealed record SuggestionSource(SuggestionKind Kind, Guid? Id, string Text, int Version, bool IsCurrent);

/// <param name="Label">What an identifier stands for. A type of work without a name of its own has its key here.</param>
/// <param name="Proposed">The last value that no person wrote.</param>
/// <param name="SourceField">The part of the source that it was taken from.</param>
/// <param name="Confidence">From 0 to 1. The value 1 means that nobody guessed.</param>
public sealed record SuggestionValue(
    string Name, string? Value, string? Label, string? Proposed, string SourceField, SuggestedBy By, double Confidence,
    bool IsChanged);

/// <param name="IsCited">True when the server says that its draft leans on this.</param>
public sealed record SuggestionGround(
    SuggestionGroundKind Kind, Guid Id, string Number, string Title, string Text, bool IsCited);

public sealed record SuggestionWork(Guid Id, string Number);

/// <param name="WorkOrder">The work of an approval.</param>
/// <param name="IsExistingWork">True when that work was there before.</param>
/// <param name="Changes">The names of the fields that a person changed.</param>
public sealed record SuggestionOutcome(
    bool IsApproved, SuggestionWork? WorkOrder, bool IsExistingWork, string? Reason, IReadOnlyList<string> Changes,
    string? DecidedByName, DateTimeOffset DecidedAt);

/// <param name="Draft">How far the server came that drafts work.</param>
/// <param name="Assets">The assets that the words can mean, the best one first.</param>
/// <param name="NeedsChoice">True when a person has to say which asset it is, or that it is none of them.</param>
/// <param name="Missing">The fields that need a value before the approval.</param>
/// <param name="Grounds">Procedures and earlier solutions of the asset, as far as the reader sees them.</param>
/// <param name="ConfirmedCause">The cause that a person wrote down for the finding. No suggestion can state one.</param>
public sealed record SuggestionItem(
    Guid Id, SuggestionState State, AssistanceState Draft, SuggestionSource Source, Guid FacilityId, string FacilityName,
    IReadOnlyList<SuggestionValue> Fields, bool IsAssetDecided, IReadOnlyList<AssetMatch> Assets, bool NeedsChoice,
    IReadOnlyList<string> Missing, IReadOnlyList<SuggestionGround> Grounds, string? ConfirmedCause,
    SuggestionOutcome? Decision, DateTimeOffset CreatedAt, int Version);

public sealed record SuggestionListItem(
    Guid Id, SuggestionState State, AssistanceState Draft, SuggestionKind Kind, Guid FacilityId, string FacilityName,
    string? Title, DateTimeOffset CreatedAt);

/// <summary>What would probably happen after the approval. It gives the work to nobody.</summary>
/// <param name="Asset">The asset that the work would name.</param>
/// <param name="Team">The team that handles the category in this site, or looks after the measurement.</param>
/// <param name="Person">Who could do it first.</param>
/// <param name="Refusal">Why there is no person and time, as an error code.</param>
public sealed record SuggestionPreview(
    AssetMatch? Asset, bool NeedsChoice, IReadOnlyList<string> Missing, NamedReference? Team, NamedReference? Department,
    NamedReference? Person, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, string? Refusal);

/// <summary>The fields with the asset that the words name, as long as no person decided about it.</summary>
/// <param name="IsOther">The picture shows something else than the asset that the report names.</param>
internal sealed record SuggestionView(
    IReadOnlyList<SuggestedField> Fields, AssetMatches Assets, bool IsAssetDecided, bool IsOther = false)
{
    public bool NeedsChoice => !IsAssetDecided && (IsOther || Assets.NeedsChoice);

    public IReadOnlyList<string> Missing =>
        [.. SuggestionFields.Required.Where(name => string.IsNullOrWhiteSpace(Fields.ValueOf(name)))];
}

public sealed class SuggestionReader(
    ProteoDbContext context, OrganizationAccess access, SuggestionAccess visibility, SuggestionSources sources,
    SuggestionGrounds grounds, AssetMatcher matcher, AssignmentAssistant assistant, TimeProvider clock)
{
    public Task<SuggestionItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (grants, token) =>
            await DescribeAsync(await FindAsync(grants, active.UserId, id, token), grants, active.UserId, token),
            cancellationToken);

    public Task<Page<SuggestionListItem>> ListAsync(
        ActiveSession active, SuggestionState? state, PageRequest page, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var rows = (await visibility.VisibleAsync(grants, active.UserId, token)).AsNoTracking()
                .Where(row => state == null || row.State == state);
            var total = await rows.CountAsync(token);
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var facilities = await NamesOfAsync(found.Select(row => row.FacilityId), token);
            return new Page<SuggestionListItem>(
                [
                    .. found.Select(row => new SuggestionListItem(
                        row.Id, row.State, row.Draft, row.Kind, row.FacilityId, facilities[row.FacilityId],
                        row.Fields.ValueOf(SuggestionFields.Title), row.CreatedAt)),
                ],
                total);
        }, cancellationToken);

    /// <summary>Who would do the work and when, by the rules of the planning (ADR-0052).</summary>
    public Task<SuggestionPreview> PreviewAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var row = await FindAsync(grants, active.UserId, id, token);
            var view = await ViewAsync(row, token);
            var asset = await AssetOfAsync(row, view, token);
            var teamId = await FindTeamAsync(row, token);
            // Sensitive work has a team and never a department, and other work has one of the two.
            var departmentId = teamId is null ? view.Fields.IdOf(SuggestionFields.Department) : null;
            var proposal = view.Fields.IdOf(SuggestionFields.WorkType) is { } typeId
                ? await assistant.ProposeAsync(WorkOf(active, row, view, typeId, teamId, departmentId), [], token)
                : null;
            var person = proposal?.MembershipId is { } membershipId
                ? await context.Memberships.Where(member => member.Id == membershipId)
                    .Join(
                        context.MemberProfiles, member => member.UserId, profile => profile.UserId,
                        (member, profile) => new NamedReference(member.Id, profile.DisplayName))
                    .SingleOrDefaultAsync(token)
                : null;
            return new SuggestionPreview(
                asset, view.NeedsChoice, view.Missing,
                await context.Teams.Where(team => team.Id == teamId)
                    .Select(team => new NamedReference(team.Id, team.Name)).SingleOrDefaultAsync(token),
                await context.Departments.Where(department => department.Id == departmentId)
                    .Select(department => new NamedReference(department.Id, department.Name)).SingleOrDefaultAsync(token),
                person, proposal?.Time?.StartsAt, proposal?.Time?.EndsAt, proposal?.Refusal);
        }, cancellationToken);

    /// <summary>The asset of the work. A person or the source can have chosen one that the words do not name.</summary>
    private async Task<AssetMatch?> AssetOfAsync(Suggestion row, SuggestionView view, CancellationToken cancellationToken)
    {
        if (view.Fields.FirstOrDefault(found => found.Name == SuggestionFields.Asset) is not { } field
            || !Guid.TryParse(field.Value, out var assetId))
        {
            return null;
        }

        return view.Assets.Found.FirstOrDefault(match => match.Id == assetId)
            ?? await matcher.ReadAsync(row.FacilityId, assetId, field.Confidence, cancellationToken);
    }

    /// <summary>The suggestion, when this person sees it.</summary>
    internal async Task<Suggestion> FindAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid id, CancellationToken cancellationToken) =>
        await (await visibility.VisibleAsync(grants, userId, cancellationToken)).AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    /// <summary>
    /// Looks for the asset again each time, because assets come and go. One clear hit is shown as the asset, and a person
    /// can still change it.
    /// </summary>
    internal async Task<SuggestionView> ViewAsync(Suggestion row, CancellationToken cancellationToken)
    {
        var label = row.Fields.FirstOrDefault(field => field.Name == SuggestionFields.AssetLabel);
        var assets = row.State == SuggestionState.Open
            ? await matcher.FindAsync(row.FacilityId, row.SourceText, label?.Value, label?.Confidence ?? 0, cancellationToken)
            : AssetMatches.None;
        if (row is { IsAssetDecided: false, State: SuggestionState.Open, Kind: SuggestionKind.Picture }
            && label?.Value is { } shown
            && (row.Fields.IdOf(SuggestionFields.Asset) ?? assets.Certain?.Id) is { } reported)
        {
            var fits = await matcher.FitsAsync(reported, shown, cancellationToken);
            if (!fits || row.Fields.IdOf(SuggestionFields.Asset) is not null)
            {
                return new SuggestionView(
                    row.Fields, fits ? assets : await matcher.WithAsync(assets, row.FacilityId, reported, cancellationToken),
                    IsAssetDecided: fits, IsOther: !fits);
            }
        }

        if (row.IsAssetDecided || assets.Certain is not { } certain)
        {
            return new SuggestionView(row.Fields, assets, row.IsAssetDecided);
        }

        return new SuggestionView(
            [
                .. row.Fields.Select(field => field.Name == SuggestionFields.Asset
                    ? SuggestedField.Of(SuggestionFields.Asset, certain.Id, field.SourceField, certain.Confidence)
                    : field),
            ],
            assets, IsAssetDecided: false);
    }

    internal async Task<SuggestionItem> DescribeAsync(
        Suggestion row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var view = await ViewAsync(row, cancellationToken);
        var labels = await ReadLabelsAsync(view.Fields, cancellationToken);
        var known = view.Fields.IdOf(SuggestionFields.Asset) is { } assetId
            ? await grounds.FindAsync(visibility.WorksOf(grants, userId), row.FacilityId, assetId, cancellationToken)
            : [];
        var isOpen = row.State == SuggestionState.Open;
        return new SuggestionItem(
            row.Id, row.State, row.Draft,
            new SuggestionSource(
                row.Kind, row.TranscriptId ?? row.FileId ?? row.FindingId ?? row.AlarmId, row.SourceText, row.SourceVersion,
                !isOpen || await sources.IsCurrentAsync(row, cancellationToken)),
            row.FacilityId, (await NamesOfAsync([row.FacilityId], cancellationToken))[row.FacilityId],
            [
                .. view.Fields.Select(field => new SuggestionValue(
                    field.Name, field.Value, LabelOf(field, labels), field.Proposed, field.SourceField, field.By,
                    field.Confidence, field.IsChanged)),
            ],
            view.IsAssetDecided, view.Assets.Found, view.NeedsChoice, isOpen ? view.Missing : [],
            [
                .. known.Select(ground => new SuggestionGround(
                    ground.Kind, ground.Id, ground.Number, ground.Title, ground.Text, row.CitedGrounds.Contains(ground.Id))),
            ],
            await context.FindingCorrections.Where(correction => correction.FindingId == row.FindingId)
                .Select(correction => correction.RootCause).SingleOrDefaultAsync(cancellationToken),
            isOpen ? null : await ReadOutcomeAsync(row, grants, userId, cancellationToken), row.CreatedAt, row.Version);
    }

    private async Task<SuggestionOutcome?> ReadOutcomeAsync(
        Suggestion row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var decision = await context.SuggestionDecisions.AsNoTracking()
            .SingleAsync(found => found.SuggestionId == row.Id, cancellationToken);
        return new SuggestionOutcome(
            decision.IsApproved,
            decision.WorkOrderId is { } workId
                ? await visibility.FindWorkAsync(grants, userId, workId, cancellationToken)
                : null,
            decision.IsExistingWork, decision.Reason, decision.Changes,
            await context.MemberProfiles.Where(profile => profile.UserId == decision.DecidedBy)
                .Select(profile => profile.DisplayName).SingleOrDefaultAsync(cancellationToken),
            decision.DecidedAt);
    }

    /// <summary>The names behind the identifiers of these fields.</summary>
    private async Task<Dictionary<Guid, string>> ReadLabelsAsync(
        IReadOnlyList<SuggestedField> fields, CancellationToken cancellationToken)
    {
        var typeId = fields.IdOf(SuggestionFields.WorkType);
        var categoryId = fields.IdOf(SuggestionFields.Category);
        var assetId = fields.IdOf(SuggestionFields.Asset);
        var locationId = fields.IdOf(SuggestionFields.Location);
        var departmentId = fields.IdOf(SuggestionFields.Department);
        string?[] names =
        [
            typeId is null
                ? null
                : await context.WorkTypes.Where(row => row.Id == typeId).Select(row => row.Name ?? row.Key)
                    .SingleOrDefaultAsync(cancellationToken),
            categoryId is null
                ? null
                : await context.RequestCategories.Where(row => row.Id == categoryId).Select(row => row.Name)
                    .SingleOrDefaultAsync(cancellationToken),
            assetId is null
                ? null
                : await context.Assets.Where(row => row.Id == assetId).Select(row => row.Name)
                    .SingleOrDefaultAsync(cancellationToken),
            locationId is null
                ? null
                : await context.LocationNodes.Where(row => row.Id == locationId).Select(row => row.Name)
                    .SingleOrDefaultAsync(cancellationToken),
            departmentId is null
                ? null
                : await context.Departments.Where(row => row.Id == departmentId).Select(row => row.Name)
                    .SingleOrDefaultAsync(cancellationToken),
        ];
        Guid?[] ids = [typeId, categoryId, assetId, locationId, departmentId];
        return ids.Zip(names).Where(pair => pair.First is not null && pair.Second is not null)
            .ToDictionary(pair => pair.First!.Value, pair => pair.Second!);
    }

    private static string? LabelOf(SuggestedField field, Dictionary<Guid, string> labels) =>
        Guid.TryParse(field.Value, out var id) ? labels.GetValueOrDefault(id) : null;

    private Task<Dictionary<Guid, string>> NamesOfAsync(IEnumerable<Guid> facilityIds, CancellationToken cancellationToken)
    {
        var ids = facilityIds.Distinct().ToArray();
        return context.LocationNodes.Where(node => ids.Contains(node.Id))
            .ToDictionaryAsync(node => node.Id, node => node.Name, cancellationToken);
    }

    private async Task<Guid?> FindTeamAsync(Suggestion row, CancellationToken cancellationToken)
    {
        var handling = await context.HandlingTeams()
            .Where(link => link.CategoryId == row.CategoryId && link.FacilityId == row.FacilityId)
            .Join(context.Teams, link => link.TeamId, team => team.Id, (_, team) => team)
            .OrderBy(team => team.Name).ThenBy(team => team.Id).Select(team => (Guid?)team.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return handling is null && row.AlarmId is { } alarmId
            ? await sources.FindTeamAsync(alarmId, cancellationToken)
            : handling;
    }

    /// <summary>Work that is never stored. The planning reads its place, type, teams and length.</summary>
    private WorkOrder WorkOf(
        ActiveSession active, Suggestion row, SuggestionView view, Guid typeId, Guid? teamId, Guid? departmentId) => new()
        {
            Id = row.Id,
            TenantId = row.TenantId,
            Year = 0,
            Sequence = 0,
            IsRequest = false,
            Status = WorkOrderStatus.Open,
            FacilityId = row.FacilityId,
            LocationId = view.Fields.IdOf(SuggestionFields.Location),
            CategoryId = row.CategoryId,
            WorkTypeId = typeId,
            Priority = WorkPriority.None,
            Title = "",
            Description = "",
            TeamId = teamId,
            DepartmentId = departmentId,
            EstimateMinutes = SuggestionFields.ReadNumber(view.Fields.ValueOf(SuggestionFields.Estimate)),
            CreatedBy = active.UserId,
            CreatedAt = clock.GetUtcNow(),
        };
}
