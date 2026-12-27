using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Translations;

/// <summary>
/// The right to a translation is the right to its source at this moment. Every call asks here before it looks at a stored
/// translation.
/// </summary>
public sealed class TranslationAccess(ProteoDbContext context, WorkOrderReader workOrders, InspectionReader inspections)
{
    /// <summary>The source of a notice is its work, and only the receiver of the notice comes to it this way.</summary>
    internal async Task<(TranslationKind Kind, Guid Id)?> FindSourceAsync(
        TranslationKind kind, Guid id, Guid userId, CancellationToken cancellationToken)
    {
        if (kind is not TranslationKind.Notice)
        {
            return (kind, id);
        }

        var work = await context.Notifications.Where(row => row.Id == id && row.UserId == userId)
            .Select(row => row.WorkOrderId).SingleOrDefaultAsync(cancellationToken);
        return work is { } found ? (TranslationKind.Work, found) : null;
    }

    internal async Task<bool> MaySeeAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, TranslationKind kind, Guid id,
        CancellationToken cancellationToken) => kind switch
        {
            TranslationKind.Work =>
                await workOrders.VisibleOrNone(grants, userId).AnyAsync(row => row.Id == id, cancellationToken)
                || (AccessRules.ScopeOf(grants, Permission.CreateRequests) is not null
                    && await context.RequestsOf(userId).AnyAsync(row => row.Id == id, cancellationToken)),
            TranslationKind.Report =>
                await workOrders.VisibleOrNone(grants, userId).AnyAsync(row => row.Id == id, cancellationToken),
            TranslationKind.Comment => await workOrders.VisibleOrNone(grants, userId).AnyAsync(
                row => context.Comments.Any(comment => comment.Id == id && comment.WorkOrderId == row.Id),
                cancellationToken),
            TranslationKind.Template => AccessRules.ScopeOf(grants, Permission.ManageWorkOrders) is not null,
            TranslationKind.Instruction => await MaySeeInstructionAsync(grants, userId, id, cancellationToken),
            _ => false,
        };

    /// <summary>As for the files of a procedure: who writes it, who plans work with it, and who has work or a form with it.</summary>
    private async Task<bool> MaySeeInstructionAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid id, CancellationToken cancellationToken) =>
        AccessRules.ScopeOf(grants, Permission.ManageCategories) is { IsWholeOrganization: true }
        || AccessRules.ScopeOf(grants, Permission.ManageWorkOrders) is not null
        || (AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) is not null
            && (await workOrders.Visible(grants, userId).AnyAsync(row => row.ProcedureVersionId == id, cancellationToken)
                || await inspections.Visible(grants, userId).AnyAsync(row => row.ProcedureVersionId == id, cancellationToken)));
}
