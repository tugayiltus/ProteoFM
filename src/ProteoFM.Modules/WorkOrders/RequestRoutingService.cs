using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>The rules that can be changed.</summary>
/// <param name="Rules">The rules, in the order in which they were saved.</param>
/// <param name="PublishedNumber">The number of the newest version. Empty while nothing is published.</param>
/// <param name="Version">Has to come back with a change. Zero while nothing was saved.</param>
public sealed record RequestRoutingDraft(IReadOnlyList<RoutingRule> Rules, int? PublishedNumber, int Version);

/// <summary>New rules in place of the ones of the draft.</summary>
/// <param name="Rules">All rules.</param>
/// <param name="Version">The version of the draft that was read.</param>
public sealed record RequestRoutingChange(
    [property: JsonRequired] IReadOnlyList<RoutingRule> Rules, [property: JsonRequired] int Version);

/// <summary>One publication in the list.</summary>
/// <param name="Id">The version.</param>
/// <param name="Number">Counts up from one.</param>
/// <param name="PublishedAt">Since when it counts.</param>
public sealed record PublishedRoutingItem(Guid Id, int Number, DateTimeOffset PublishedAt);

/// <summary>The rules of one publication.</summary>
/// <param name="Id">The version.</param>
/// <param name="Number">Counts up from one.</param>
/// <param name="PublishedAt">Since when it counts.</param>
/// <param name="Rules">The rules.</param>
public sealed record PublishedRouting(Guid Id, int Number, DateTimeOffset PublishedAt, IReadOnlyList<RoutingRule> Rules);

/// <summary>A request as it could be sent.</summary>
/// <param name="FacilityId">The facility.</param>
/// <param name="CategoryId">The category.</param>
/// <param name="Number">The publication that decides. Empty: the draft.</param>
/// <param name="DefinitionId">The service. Its newest form counts.</param>
/// <param name="AssetId">The asset.</param>
/// <param name="DepartmentIds">The departments of the person who asks.</param>
/// <param name="Answers">The answers so far. A missing one does not matter here.</param>
public sealed record RoutingSample(
    [property: JsonRequired] Guid FacilityId, [property: JsonRequired] Guid CategoryId, int? Number = null,
    Guid? DefinitionId = null, Guid? AssetId = null, IReadOnlyList<Guid>? DepartmentIds = null,
    IReadOnlyList<RequestAnswer>? Answers = null);

/// <summary>What would happen with the sample.</summary>
/// <param name="Rule">The rule that decides. Empty: the request waits for the planners.</param>
public sealed record RoutingPreview(RoutingRule? Rule);

/// <summary>Keeps the draft of the routing rules and publishes it.</summary>
public sealed class RequestRoutingService(
    ProteoDbContext context, OrganizationAccess access, AssignmentRules assignments, WorkOrderAccess people,
    RequestForms forms, PlaceRules places, IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    private const string Subject = "request_routing";
    private const string VersionConflict = "version.conflict";
    private const string Contradiction = "request_routing.contradiction";
    private const string NotSupported = "not_supported";
    private const int MostRules = 200;
    private const int MostAnswers = 5;
    private const int MostApprovers = 5;
    private const int MostDepartments = 500;
    private const int HighestOrder = 10_000;
    private const int LongestDecision = 366 * 24 * 60;

    public Task<RequestRoutingDraft> GetDraftAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ManageCategories,
            async token => await DescribeAsync(await FindAsync(token), token), cancellationToken);

    public Task<RequestRoutingDraft> SaveDraftAsync(
        ActiveSession active, RequestRoutingChange change, WriteKey? key, string address,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Check(change.Rules);
        return WriteAsync(active, key, address, async token =>
        {
            var row = await FindAsync(token);
            if ((row?.Version ?? 0) != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, VersionConflict);
            }

            var draft = RoutingJson.Write(change.Rules);
            if (row is null)
            {
                row = new RequestRouting
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = active.TenantId,
                    Draft = draft,
                    UpdatedAt = clock.GetUtcNow(),
                };
                context.Add(row);
            }
            else
            {
                row.Draft = draft;
                row.UpdatedAt = clock.GetUtcNow();
                row.Version++;
            }

            events.Audit("request_routing.changed", Subject, row.Id, active.UserId);
            return row;
        }, cancellationToken);
    }

    /// <summary>Makes the next version from the draft. Requests that were sent before keep the version they got.</summary>
    public Task<RequestRoutingDraft> PublishAsync(
        ActiveSession active, int version, WriteKey? key, string address, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, address, async token =>
        {
            var row = await FindAsync(token) ?? throw NotFound();
            if (row.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, VersionConflict);
            }

            var rules = RoutingJson.Read(row.Draft);
            var fields = await FindFieldsAsync(rules, token);
            await RequireKnownAsync(rules, fields, token);

            // The next version of a form can let a person choose several options of the same field, and the rules stay.
            var choices = fields.Values.SelectMany(form => form).OfType<ChoiceField>().Select(field => field.Id).ToHashSet();
            if (RoutingDecision.FindContradiction(rules, choices) is var (first, second))
            {
                throw new RejectedException(RejectionKind.Conflict, Contradiction)
                {
                    Errors = new Dictionary<string, string[]>
                    {
                        [NameOf(first)] = [Contradiction],
                        [NameOf(second)] = [Contradiction],
                    },
                };
            }

            var number = (await context.RequestRoutingRuleVersions.MaxAsync(one => (int?)one.Number, token) ?? 0) + 1;
            context.Add(new RequestRoutingRuleVersion
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Number = number,
                Rules = row.Draft,
                PublishedAt = clock.GetUtcNow(),
            });

            // Ends the wait of a second person who publishes or changes the same draft.
            row.Version++;
            events.Audit("request_routing.published", Subject, row.Id, active.UserId, new { Number = number });
            return row;
        }, cancellationToken);
    }

    /// <summary>Tells which rule a sample picks. It checks the sample like a request, and it stores nothing.</summary>
    public Task<RoutingPreview> PreviewAsync(
        ActiveSession active, RoutingSample sample, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sample);
        RequestAnswers.CheckCount(sample.Answers);
        if (sample.DepartmentIds is { Count: > MostDepartments })
        {
            throw FieldChecks.NotSupported("departmentIds");
        }

        return access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            if (!await context.RequestCategories.AnyAsync(row => row.Id == sample.CategoryId && row.IsActive, token))
            {
                throw WorkOrderRefusals.WrongTarget("categoryId");
            }

            await places.FindAsync(sample.FacilityId, locationId: null, sample.AssetId, token);
            var rules = sample.Number is { } number
                ? (await FindVersionAsync(number, token)).Rules
                : (await FindAsync(token))?.Draft;
            var facts = new RoutingFacts(
                sample.FacilityId, sample.CategoryId, sample.DefinitionId, sample.AssetId, sample.DepartmentIds ?? [],
                await FindAnswersAsync(sample, token));
            return new RoutingPreview(rules is null ? null : RoutingDecision.Pick(RoutingJson.Read(rules), facts));
        }, cancellationToken);
    }

    public Task<Page<PublishedRoutingItem>> ListVersionsAsync(
        ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            var rows = context.RequestRoutingRuleVersions;
            var found = await rows.OrderByDescending(row => row.Number).Skip(page.Offset).Take(page.Size)
                .Select(row => new PublishedRoutingItem(row.Id, row.Number, row.PublishedAt)).ToListAsync(token);
            return new Page<PublishedRoutingItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<PublishedRouting> GetVersionAsync(ActiveSession active, int number, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            var row = await FindVersionAsync(number, token);
            return new PublishedRouting(row.Id, row.Number, row.PublishedAt, RoutingJson.Read(row.Rules));
        }, cancellationToken);

    /// <summary>What can be told without the database. The draft may still name things that are gone.</summary>
    private static void Check(IReadOnlyList<RoutingRule> rules)
    {
        if (rules is null || rules.Count > MostRules || rules.Any(rule => rule is not { Conditions: not null }
                || rule.Result?.Target is null || rule.Id == Guid.Empty
                || (rule.Conditions.Answers ?? []).Any(answer => answer is null)
                || (rule.Result.Approvers ?? []).Any(approver => approver is null))
            || rules.DistinctBy(rule => rule.Id).Count() != rules.Count)
        {
            throw FieldChecks.NotSupported("rules");
        }

        var errors = new Dictionary<string, string[]>();
        foreach (var rule in rules)
        {
            var name = NameOf(rule);
            errors.CheckText($"{name}.name", rule.Name, Lengths.Name);
            Refuse(errors, $"{name}.order", rule.Order is < 0 or > HighestOrder);

            // An answer means nothing without the form that has the field.
            var answers = rule.Conditions.Answers ?? [];
            Refuse(errors, $"{name}.answers", answers.Count > MostAnswers
                || (answers.Count > 0 && rule.Conditions.DefinitionId is null)
                || answers.Any(answer => answer.OptionId is null == answer.Yes is null)
                || answers.DistinctBy(answer => answer.FieldId).Count() != answers.Count);

            var approvers = rule.Result.Approvers ?? [];
            Refuse(errors, $"{name}.approvers", approvers.Count > MostApprovers
                || approvers.Any(approver => approver.AllowedMinutes is < 1 or > LongestDecision)
                || approvers.DistinctBy(approver => approver.ApproverId).Count() != approvers.Count);
            Refuse(errors, $"{name}.estimateMinutes",
                rule.Result.EstimateMinutes is < 1 or > WorkOrderService.LongestEstimate);
            Refuse(errors, $"{name}.target", rule.Result.Target is { TeamId: not null, DepartmentId: not null });
        }

        RejectedException.ThrowIfAny(errors);
    }

    private static void Refuse(Dictionary<string, string[]> errors, string field, bool isWrong)
    {
        if (isWrong)
        {
            errors[field] = [NotSupported];
        }
    }

    private static string NameOf(RoutingRule rule) => $"rules.{rule.Id}";

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    /// <summary>The answers that a request could carry: they fit the form, and their fields are visible.</summary>
    private async Task<IReadOnlyList<RequestAnswer>> FindAnswersAsync(RoutingSample sample, CancellationToken cancellationToken)
    {
        var answers = sample.Answers ?? [];
        if (sample.DefinitionId is not { } id)
        {
            return answers.Count == 0 ? [] : throw FieldChecks.NotSupported("answers");
        }

        var version = await forms.NewestOf(context.RequestDefinitions.Where(
                row => row.Id == id && row.IsActive && row.CategoryId == sample.CategoryId))
            .SingleOrDefaultAsync(cancellationToken) ?? throw WorkOrderRefusals.WrongTarget("definitionId");
        var form = RequestForms.ReadForm(version.Definition);

        // A sample has no file, so one that fits stands in for it.
        var converted = RequestAnswers.Convert(
            form, answers, (field, fileId) => new FileAnswer(field.Id, fileId, field.ContentTypes[0], 1));
        var visible = ProcedureEvaluator.Evaluate(form, converted).Fields.Where(state => state.IsVisible)
            .Select(state => state.FieldId).ToHashSet();
        return [.. answers.Where(answer => visible.Contains(answer.FieldId))];
    }

    /// <summary>The fields of the newest version of each service that a rule names. A service that is gone is missing.</summary>
    private async Task<Dictionary<Guid, IReadOnlyList<ProcedureField>>> FindFieldsAsync(
        IReadOnlyList<RoutingRule> rules, CancellationToken cancellationToken)
    {
        var ids = rules.Select(rule => rule.Conditions.DefinitionId).OfType<Guid>().Distinct().ToList();
        var versions = await forms.NewestOf(context.RequestDefinitions.Where(row => ids.Contains(row.Id) && row.IsActive))
            .ToListAsync(cancellationToken);
        return versions.ToDictionary(
            row => row.DefinitionId,
            row => (IReadOnlyList<ProcedureField>)[.. RequestAnswers.FieldsOf(ProcedureJson.Read(row.Definition))]);
    }

    /// <summary>Refuses a rule that names something that is unknown, out of use or without the right.</summary>
    private async Task RequireKnownAsync(
        IReadOnlyList<RoutingRule> rules, Dictionary<Guid, IReadOnlyList<ProcedureField>> fields,
        CancellationToken cancellationToken)
    {
        var facilities = await context.Facilities.Where(row => row.IsActive).Select(row => row.Id)
            .ToHashSetAsync(cancellationToken);
        var categories = await context.RequestCategories.Where(row => row.IsActive).Select(row => row.Id)
            .ToHashSetAsync(cancellationToken);
        var departments = await context.Departments.Where(row => row.IsActive).Select(row => row.Id)
            .ToHashSetAsync(cancellationToken);
        var assetIds = rules.Select(rule => rule.Conditions.AssetId).OfType<Guid>().Distinct().ToList();
        var assets = await context.Assets.Where(row => assetIds.Contains(row.Id) && row.IsActive)
            .ToDictionaryAsync(row => row.Id, row => row.FacilityId, cancellationToken);
        var services = fields.Keys.ToList();
        var categoryOf = await context.RequestDefinitions.Where(row => services.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.CategoryId, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        foreach (var rule in rules)
        {
            var name = NameOf(rule);
            var wanted = rule.Conditions;
            Refuse(errors, $"{name}.facilityId", wanted.FacilityId is { } facility && !facilities.Contains(facility));
            Refuse(errors, $"{name}.categoryId", wanted.CategoryId is { } category && !categories.Contains(category));
            Refuse(errors, $"{name}.departmentId",
                wanted.DepartmentId is { } department && !departments.Contains(department));
            Refuse(errors, $"{name}.definitionId",
                wanted.DefinitionId is { } definition && !fields.ContainsKey(definition));
            Refuse(errors, $"{name}.assetId", wanted.AssetId is { } asset
                && (!assets.TryGetValue(asset, out var home) || (wanted.FacilityId ?? home) != home));
            Refuse(errors, $"{name}.answers", wanted.DefinitionId is { } form && fields.TryGetValue(form, out var known)
                && !(wanted.Answers ?? []).All(answer => IsPossible(known, answer)));

            var place = wanted.FacilityId
                ?? (wanted.AssetId is { } named && assets.TryGetValue(named, out var found) ? found : null);
            var kind = wanted.CategoryId
                ?? (wanted.DefinitionId is { } service && categoryOf.TryGetValue(service, out var own) ? own : null);
            await CheckPeopleAsync(errors, rule, place, kind, cancellationToken);
        }

        RejectedException.ThrowIfAny(errors);
    }

    private static bool IsPossible(IReadOnlyList<ProcedureField> fields, RoutingAnswer answer) =>
        fields.FirstOrDefault(field => field.Id == answer.FieldId) switch
        {
            ChoiceField choice => choice.Options.Any(option => option.Id == answer.OptionId),
            YesNoField or CheckboxField => answer.Yes is not null,
            _ => false,
        };

    /// <summary>
    /// A rule with a facility is checked against the people and queues of it. For a rule without one the last approval
    /// checks the target, because only the request tells the facility. An approver has to be able to decide somewhere,
    /// and to see requests at all.
    /// </summary>
    private async Task CheckPeopleAsync(
        Dictionary<string, string[]> errors, RoutingRule rule, Guid? facilityId, Guid? categoryId,
        CancellationToken cancellationToken)
    {
        var target = rule.Result.Target;
        var approvers = (rule.Result.Approvers ?? []).Select(approver => approver.ApproverId).ToList();
        var kind = new WorkKind(
            await context.WorkTypes.Where(type => type.Key == WorkType.ServiceRequest).Select(type => type.Id)
                .SingleAsync(cancellationToken),
            categoryId);
        IQueryable<Membership> deciders;
        if (facilityId is { } place)
        {
            deciders = people.DecidersOf(place, kind);
            try
            {
                await assignments.RequireAsync(target, place, new(null, categoryId), cancellationToken);
            }
            catch (RejectedException)
            {
                // Collected, so that one answer names the faults of all rules.
                Refuse(errors, $"{NameOf(rule)}.target", isWrong: true);
            }
        }
        else
        {
            deciders = people.DecidersAnywhere(kind);
            Refuse(errors, $"{NameOf(rule)}.target",
                (target.AssigneeId is { } person && !await context.Memberships.AnyAsync(
                    row => row.Id == person && row.IsActive && row.VendorId == null, cancellationToken))
                || (target.TeamId is { } team && !await context.Teams.AnyAsync(
                    row => row.Id == team && row.IsActive, cancellationToken))
                || (target.DepartmentId is { } department && !await context.Departments.AnyAsync(
                    row => row.Id == department && row.IsActive, cancellationToken)));
        }

        Refuse(errors, $"{NameOf(rule)}.approvers", approvers.Count > 0
            && await deciders.CountAsync(member => approvers.Contains(member.Id), cancellationToken) != approvers.Count);
    }

    private Task<RequestRoutingDraft> WriteAsync(
        ActiveSession active, WriteKey? key, string address, Func<CancellationToken, Task<RequestRouting>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var row = await change(token);
            idempotency.Complete(key, address);
            await context.SaveOrRejectAsync(VersionConflict, token);
            return await DescribeAsync(row, token);
        }, cancellationToken);

    private Task<RequestRouting?> FindAsync(CancellationToken cancellationToken) =>
        context.RequestRoutings.SingleOrDefaultAsync(cancellationToken);

    private async Task<RequestRoutingRuleVersion> FindVersionAsync(int number, CancellationToken cancellationToken) =>
        await context.RequestRoutingRuleVersions.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Number == number, cancellationToken) ?? throw NotFound();

    private async Task<RequestRoutingDraft> DescribeAsync(RequestRouting? row, CancellationToken cancellationToken) => new(
        row is null ? [] : RoutingJson.Read(row.Draft),
        await context.RequestRoutingRuleVersions.MaxAsync(one => (int?)one.Number, cancellationToken), row?.Version ?? 0);
}
