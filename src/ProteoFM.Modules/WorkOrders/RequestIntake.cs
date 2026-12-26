using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>
/// The one way in which a request comes into being, for a person with an account and for a guest. Who may ask, and for what,
/// is decided before.
/// </summary>
public sealed class RequestIntake(
    ProteoDbContext context, PlaceRules places, WorkOrderNumbers numbers, EventRecorder events, SlaClock slaClock,
    RequestForms forms, RequestRouter router, FieldRuleGate fieldRules, TimeProvider clock)
{
    /// <summary>Checks what can be checked without the database.</summary>
    /// <exception cref="RejectedException">A text is empty or too long, or there are too many answers.</exception>
    internal static void Check(string? title, string? description, IReadOnlyList<RequestAnswer>? answers)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("title", title, Lengths.Name);
        errors.CheckText("description", description, Lengths.Description);
        RejectedException.ThrowIfAny(errors);
        RequestAnswers.CheckCount(answers);
    }

    /// <summary>Checks the request against the catalog, and stores it with its form, its route and its times.</summary>
    /// <param name="sender">Who asks.</param>
    /// <param name="request">What the person sent, after <see cref="Check"/>.</param>
    /// <param name="addMore">Adds what has to be stored in the same moment.</param>
    /// <param name="cancellationToken">Ends the work.</param>
    internal async Task<WorkOrder> CreateAsync(
        Sender sender, NewRequest request, Action<WorkOrder> addMore, CancellationToken cancellationToken)
    {
        await context.ShareCategoryAsync(request.CategoryId, cancellationToken);
        var category = await context.RequestCategories.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == request.CategoryId && row.IsActive, cancellationToken)
            ?? throw WorkOrderRefusals.WrongTarget("categoryId");
        if (category.IsSensitive && !await context.HandlingTeams().AnyAsync(
            link => link.CategoryId == category.Id && link.FacilityId == request.FacilityId, cancellationToken))
        {
            // Nobody in this facility could read it.
            throw WorkOrderRefusals.WrongTarget("categoryId");
        }

        var form = await forms.CheckAsync(sender.PersonId, request, cancellationToken);
        var place = await places.FindAsync(request.FacilityId, request.LocationId, request.AssetId, cancellationToken);
        var route = await router.DecideAsync(sender.PersonId, request, form, cancellationToken);
        var type = await context.WorkTypes.Where(row => row.Key == WorkType.ServiceRequest)
            .Select(row => row.Id).SingleAsync(cancellationToken);
        var id = Guid.CreateVersion7();

        // A guest has no account that could prove something. The conditions of the later steps hold for the work all the same.
        var fieldRuleVersionId = sender.AccountId is { } userId
            ? await fieldRules.CreateAsync(
                new(id, sender.TenantId, request.FacilityId, request.AssetId, type, userId, request.Proof), cancellationToken)
            : await context.NewestFieldRulesAsync(type, cancellationToken);

        // Last, because everybody else who needs a number waits from here on.
        var (year, sequence) = await numbers.TakeAsync(sender.TenantId, cancellationToken);
        var created = new WorkOrder
        {
            Id = id,
            TenantId = sender.TenantId,
            Year = year,
            Sequence = sequence,
            IsRequest = true,
            Status = WorkOrderStatus.PendingApproval,
            FacilityId = request.FacilityId,
            LocationId = place,
            AssetId = request.AssetId,
            CategoryId = category.Id,
            WorkTypeId = type,
            FieldRuleVersionId = fieldRuleVersionId,
            Priority = category.Priority,
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            CreatedBy = sender.PersonId,
            CreatedAt = clock.GetUtcNow(),
        };
        context.Add(created);
        if (form is not null)
        {
            forms.Add(created, form);
        }

        if (route is not null)
        {
            await router.AddAsync(created, route, sender.AccountId, cancellationToken);
        }

        await slaClock.StartAsync(created, isReopened: false, cancellationToken);
        events.Audit("request.created", WorkOrder.Subject, created.Id, sender.AccountId);
        addMore(created);
        await context.SaveChangesAsync(cancellationToken);
        if (form is not null)
        {
            await forms.TieFilesAsync(created, form, cancellationToken);
        }

        return created;
    }

    /// <summary>Who asks for something.</summary>
    /// <param name="TenantId">The organization.</param>
    /// <param name="PersonId">The account, or what stands for a guest.</param>
    /// <param name="AccountId">The account, or null for a guest.</param>
    internal sealed record Sender(Guid TenantId, Guid PersonId, Guid? AccountId);
}
