using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Automation;

/// <param name="Id">The rule.</param>
/// <param name="Name">Its name in the draft.</param>
/// <param name="Definition">The draft.</param>
/// <param name="PublishedNumber">The newest version, or 0 before the first.</param>
/// <param name="IsActive">Whether the newest version runs.</param>
/// <param name="Version">Has to come back with a change.</param>
public sealed record AutomationRuleItem(
    Guid Id, string Name, RuleDefinition Definition, int PublishedNumber, bool IsActive, int Version);

/// <summary>A new draft.</summary>
public sealed record NewAutomationRule(
    [property: JsonRequired] string Name, [property: JsonRequired] RuleDefinition Definition);

/// <summary>Replaces the draft. The version that runs stays as it is.</summary>
public sealed record AutomationRuleChange(
    [property: JsonRequired] string Name, [property: JsonRequired] RuleDefinition Definition,
    [property: JsonRequired] int Version);

/// <summary>One publication.</summary>
/// <param name="PublishedByName">Null when the person is not a member any more.</param>
public sealed record AutomationVersionItem(
    Guid Id, int Number, string Name, RuleDefinition Definition, string? PublishedByName, DateTimeOffset PublishedAt);

/// <summary>Work that the caller may open.</summary>
public sealed record AutomationWork(Guid Id, string Number, string Title);

/// <summary>What a version did about one event.</summary>
/// <param name="Id">The run.</param>
/// <param name="Number">The version of the rule.</param>
/// <param name="WorkOrder">Null when the caller may not see it.</param>
/// <param name="Outcome">Whether the action was carried out.</param>
/// <param name="Code">Why it was refused.</param>
/// <param name="Made">The follow-up work, when there is one that the caller may see.</param>
/// <param name="CreatedAt">When it ran.</param>
public sealed record RuleRunItem(
    Guid Id, int Number, AutomationWork? WorkOrder, RuleOutcome Outcome, string? Code, AutomationWork? Made,
    DateTimeOffset CreatedAt);

/// <summary>The rule to try.</summary>
public sealed record RuleTrialRequest([property: JsonRequired] RuleDefinition Definition);

/// <summary>What the rule would do with work as it is now.</summary>
/// <param name="Checked">How much of the newest work was looked at.</param>
/// <param name="Fitting">How much of it fits the condition.</param>
/// <param name="Items">The newest of the fitting work.</param>
public sealed record RuleTrial(int Checked, int Fitting, IReadOnlyList<RuleTrialItem> Items);

/// <param name="WorkOrder">The work.</param>
/// <param name="Refusal">Why the action would be refused. Null when it would be carried out.</param>
public sealed record RuleTrialItem(AutomationWork WorkOrder, string? Refusal);

/// <summary>Keeps the rules of an organization, publishes them, tries them and shows what they did (ADR-0065).</summary>
public sealed class AutomationService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader reader, RuleEngine engine,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    internal const int MostRules = 100;
    internal const int LongestText = 2000;
    internal const int MostDays = 365;

    /// <summary>How much of the newest work a trial looks at, and how much of the fitting work it shows.</summary>
    internal const int TrialDepth = 200;
    internal const int TrialSize = 20;

    private const string Subject = "automation_rule";
    private const string VersionConflict = "version.conflict";
    private const string Required = "required";
    private const string NotSupported = "not_supported";
    private const string ActionField = "definition.action";

    public Task<IReadOnlyList<AutomationRuleItem>> ListAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync<IReadOnlyList<AutomationRuleItem>>(active, Permission.ManageOrgSettings, async token =>
        {
            var rows = await context.AutomationRules.AsNoTracking().OrderByText(row => row.Name, active.Language)
                .ThenBy(row => row.Id).ToListAsync(token);
            return [.. rows.Select(Describe)];
        }, cancellationToken);

    public Task<AutomationRuleItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ManageOrgSettings, async token => Describe(await FindAsync(id, token)), cancellationToken);

    public Task<AutomationRuleItem> CreateAsync(
        ActiveSession active, NewAutomationRule request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var definition = Validate(request.Name, request.Definition);
        return WriteAsync(active, key, collection, async token =>
        {
            if (await context.AutomationRules.CountAsync(token) >= MostRules)
            {
                throw new RejectedException(RejectionKind.Conflict, "automation.limit_reached");
            }

            await RequireKnownAsync(active, definition, token);
            var rule = new AutomationRule
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Name = request.Name.Trim(),
                Definition = RuleJson.Write(definition),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(rule);
            events.Audit("automation_rule.created", Subject, rule.Id, active.UserId);
            return rule;
        }, cancellationToken);
    }

    public Task<AutomationRuleItem> UpdateAsync(
        ActiveSession active, Guid id, AutomationRuleChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var definition = Validate(change.Name, change.Definition);
        return WriteAsync(active, key, collection, async token =>
        {
            var rule = await FindAsync(id, change.Version, token);
            await RequireKnownAsync(active, definition, token);
            rule.Name = change.Name.Trim();
            rule.Definition = RuleJson.Write(definition);
            rule.Version++;
            events.Audit("automation_rule.updated", Subject, id, active.UserId);
            return rule;
        }, cancellationToken);
    }

    /// <summary>
    /// Copies the draft into a new version, which runs from now on in the name of the caller. The version before it stops.
    /// </summary>
    public Task<AutomationRuleItem> PublishAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, collection, async token =>
        {
            var rule = await FindAsync(id, version, token);
            var definition = RuleJson.Read(rule.Definition);
            await RequireKnownAsync(active, definition, token);
            rule.PublishedNumber++;
            rule.IsActive = true;
            rule.Version++;
            context.Add(new AutomationVersion
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                RuleId = id,
                Number = rule.PublishedNumber,
                Name = rule.Name,
                Trigger = definition.Trigger,
                Definition = rule.Definition,
                PublishedBy = active.UserId,
                PublishedAt = clock.GetUtcNow(),
            });
            events.Audit(
                "automation_rule.published", Subject, id, active.UserId, new { number = rule.PublishedNumber });
            return rule;
        }, cancellationToken);
    }

    /// <summary>Stops the version that runs. What still waits in the outbox is refused.</summary>
    public Task<AutomationRuleItem> DisableAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, collection, async token =>
        {
            var rule = await FindAsync(id, version, token);
            if (!rule.IsActive)
            {
                throw new RejectedException(RejectionKind.Conflict, "automation.not_in_force");
            }

            rule.IsActive = false;
            rule.Version++;
            events.Audit("automation_rule.disabled", Subject, id, active.UserId);
            return rule;
        }, cancellationToken);
    }

    /// <summary>Asks the same questions as a run and writes nothing.</summary>
    public Task<RuleTrial> SimulateAsync(
        ActiveSession active, RuleTrialRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var definition = Validate(request.Definition);
        return access.ExecuteAsync(active, Permission.ManageOrgSettings, async token =>
        {
            await RequireKnownAsync(active, definition, token);
            var grants = await context.ReadGrantsAsync(active.UserId, token);
            var newest = await reader.VisibleOrNone(grants, active.UserId).AsNoTracking()
                .Where(row => row.SampleSetId == null).OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
                .Take(TrialDepth).ToListAsync(token);
            var fitting = newest.Where(work => RuleEngine.Fits(definition.Condition, work, work.Status)).ToList();
            List<RuleTrialItem> items = [];
            foreach (var work in fitting.Take(TrialSize))
            {
                items.Add(new(
                    Describe(work),
                    await engine.FindRefusalAsync(work, definition.Action, active.UserId, token)));
            }

            return new RuleTrial(newest.Count, fitting.Count, items);
        }, cancellationToken);
    }

    public Task<IReadOnlyList<AutomationVersionItem>> ListVersionsAsync(
        ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync<IReadOnlyList<AutomationVersionItem>>(active, Permission.ManageOrgSettings, async token =>
        {
            await FindAsync(id, token);
            var rows = await context.AutomationVersions.AsNoTracking().Where(row => row.RuleId == id)
                .OrderByDescending(row => row.Number)
                .Select(row => new
                {
                    Version = row,
                    PublishedBy = context.MemberProfiles.Where(profile => profile.UserId == row.PublishedBy)
                        .Select(profile => profile.DisplayName).FirstOrDefault(),
                })
                .ToListAsync(token);
            return
            [
                .. rows.Select(row => new AutomationVersionItem(
                    row.Version.Id, row.Version.Number, row.Version.Name, RuleJson.Read(row.Version.Definition),
                    row.PublishedBy, row.Version.PublishedAt)),
            ];
        }, cancellationToken);

    /// <summary>The runs of all versions, the latest first.</summary>
    public Task<Page<RuleRunItem>> ListRunsAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageOrgSettings, async token =>
        {
            await FindAsync(id, token);
            var numbers = await context.AutomationVersions.Where(row => row.RuleId == id)
                .ToDictionaryAsync(row => row.Id, row => row.Number, token);
            var ids = numbers.Keys.ToArray();
            var rows = context.RuleRuns.AsNoTracking().Where(row => ids.Contains(row.VersionId));
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var named = found.Select(row => (Guid?)row.WorkOrderId).Concat(found.Select(row => row.MadeWorkOrderId))
                .OfType<Guid>().Distinct().ToArray();
            var grants = await context.ReadGrantsAsync(active.UserId, token);
            var works = (await reader.VisibleOrNone(grants, active.UserId).AsNoTracking()
                .Where(row => named.Contains(row.Id)).ToListAsync(token)).ToDictionary(row => row.Id, Describe);
            return new Page<RuleRunItem>(
                [
                    .. found.Select(row => new RuleRunItem(
                        row.Id, numbers[row.VersionId], works.GetValueOrDefault(row.WorkOrderId), row.Outcome, row.Code,
                        row.MadeWorkOrderId is { } made ? works.GetValueOrDefault(made) : null, row.CreatedAt)),
                ],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    private static AutomationRuleItem Describe(AutomationRule row) =>
        new(row.Id, row.Name, RuleJson.Read(row.Definition), row.PublishedNumber, row.IsActive, row.Version);

    private static AutomationWork Describe(WorkOrder work) => new(work.Id, work.Number, work.Title);

    private static RuleDefinition Validate(string? name, RuleDefinition? definition)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, Lengths.Name);
        return Validate(definition, errors);
    }

    private static RuleDefinition Validate(RuleDefinition? definition, Dictionary<string, string[]>? errors = null)
    {
        errors ??= [];
        if (definition is not { Condition: { } condition, Action: { } action })
        {
            errors["definition"] = [Required];
            throw new RejectedException(RejectionKind.Invalid, "validation.failed") { Errors = errors };
        }

        Refuse(errors, "definition.trigger", !Enum.IsDefined(definition.Trigger));
        Refuse(errors, "definition.condition.priority", condition.Priority is { } priority && !Enum.IsDefined(priority));
        Refuse(errors, "definition.condition.status", condition.Status is { } status
            && (!Enum.IsDefined(status) || definition.Trigger != RuleTrigger.StatusChanged));
        CheckAction(errors, action);
        RejectedException.ThrowIfAny(errors);
        return definition with { Action = Cleaned(action) };
    }

    private static void CheckAction(Dictionary<string, string[]> errors, RuleAction action)
    {
        var isWhole = action switch
        {
            { Kind: RuleActionKind.Assign, Target: { } target, Recipients: null, FollowUp: null } => IsOne(target),
            { Kind: RuleActionKind.Notify, Target: null, Recipients: { Count: > 0 } recipients, FollowUp: null } =>
                recipients.All(Enum.IsDefined),
            { Kind: RuleActionKind.FollowUp, Target: null, Recipients: null, FollowUp: not null } => true,
            _ => false,
        };
        Refuse(errors, ActionField, !isWhole);
        if (!isWhole || action.FollowUp is not { } followUp)
        {
            return;
        }

        errors.CheckText($"{ActionField}.followUp.title", followUp.Title, Lengths.Name);
        errors.CheckText($"{ActionField}.followUp.description", followUp.Description, LongestText);
        Refuse(errors, $"{ActionField}.followUp.priority", !Enum.IsDefined(followUp.Priority));
        Refuse(errors, $"{ActionField}.followUp.dueInDays", followUp.DueInDays is < 0 or > MostDays);
        Refuse(errors, $"{ActionField}.followUp.target", followUp.Target is { } team && !IsOne(team));
    }

    private static bool IsOne(EscalationTarget target) => target.AssigneeId is null != target.TeamId is null;

    private static RuleAction Cleaned(RuleAction action) => action with
    {
        Recipients = action.Recipients is { } recipients ? [.. recipients.Distinct().Order()] : null,
        FollowUp = action.FollowUp is { } followUp
            ? followUp with { Title = followUp.Title.Trim(), Description = followUp.Description.Trim() }
            : null,
    };

    private static void Refuse(Dictionary<string, string[]> errors, string field, bool isWrong)
    {
        if (isWrong)
        {
            errors[field] = [NotSupported];
        }
    }

    /// <summary>
    /// Refuses what is unknown or out of use. Whether the action is allowed for a piece of work is asked again at each run.
    /// </summary>
    private async Task RequireKnownAsync(
        ActiveSession active, RuleDefinition definition, CancellationToken cancellationToken)
    {
        var condition = definition.Condition;
        if (condition.FacilityId is { } facility
            && !await context.Facilities.AnyAsync(row => row.Id == facility && row.IsActive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("definition.condition.facilityId");
        }

        if (condition.CategoryId is { } category
            && !await context.RequestCategories.AnyAsync(row => row.Id == category && row.IsActive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("definition.condition.categoryId");
        }

        if (condition.WorkTypeId is { } type && !await IsTypeInUseAsync(type, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("definition.condition.workTypeId");
        }

        if (definition.Action.FollowUp is { } followUp)
        {
            if (!await IsTypeInUseAsync(followUp.WorkTypeId, cancellationToken))
            {
                throw WorkOrderRefusals.WrongTarget($"{ActionField}.followUp.workTypeId");
            }

            await context.RequireWorkTypeAsync(active.UserId, followUp.WorkTypeId, cancellationToken);
        }

        if ((definition.Action.Target ?? definition.Action.FollowUp?.Target) is { } target
            && !await CanWorkAsync(target, condition.FacilityId, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget(ActionField);
        }
    }

    private Task<bool> IsTypeInUseAsync(Guid id, CancellationToken cancellationToken) =>
        context.WorkTypes.AnyAsync(row => row.Id == id && row.IsActive, cancellationToken);

    private Task<bool> CanWorkAsync(EscalationTarget target, Guid? facilityId, CancellationToken cancellationToken) =>
        target.TeamId is { } team
            ? context.Teams.AnyAsync(
                row => row.Id == team && row.IsActive && (facilityId == null || row.FacilityId == facilityId),
                cancellationToken)
            : context.Memberships.AnyAsync(
                row => row.Id == target.AssigneeId && row.IsActive && context.RoleAssignments.Any(grant =>
                    grant.MembershipId == row.Id && grant.Role == Role.Technician
                    && (facilityId == null || grant.FacilityId == null || grant.FacilityId == facilityId)),
                cancellationToken);

    private async Task<AutomationRule> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await context.AutomationRules.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    private async Task<AutomationRule> FindAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        var rule = await FindAsync(id, cancellationToken);
        return rule.Version == version ? rule : throw new RejectedException(RejectionKind.Conflict, VersionConflict);
    }

    private Task<AutomationRuleItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection,
        Func<CancellationToken, Task<AutomationRule>> change, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageOrgSettings, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var rule = await change(token);
            idempotency.Complete(key, $"{collection}/{rule.Id}");
            await context.SaveOrRejectAsync("automation.name_taken", token);
            return Describe(rule);
        }, cancellationToken);
}
