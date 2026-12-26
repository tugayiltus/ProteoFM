using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Inspections;

/// <summary>What keeps an inspection from being handed in, although its questions are answered.</summary>
public enum InspectionGap
{
    /// <summary>Only a signature is missing.</summary>
    WaitingSignature,

    /// <summary>A photo or another file is missing, or the scan refused one. A signature can be missing too.</summary>
    MissingEvidence,
}

/// <param name="ProgramId">Only those of the rounds of this program.</param>
public sealed record InspectionQueueFilter(Guid? FacilityId = null, Guid? ProcedureId = null, Guid? ProgramId = null);

/// <summary>Finds the open inspections that lack a signature or evidence.</summary>
public sealed class InspectionQueues(
    ProteoDbContext context, OrganizationAccess access, InspectionReader reader, InspectionForms forms)
{
    /// <summary>Only the rules of a form tell what is missing, so each one is read. This many are read at most.</summary>
    internal const int MostForms = 500;

    /// <summary>The oldest first.</summary>
    public Task<Page<InspectionItem>> ReadAsync(
        ActiveSession active, InspectionGap gap, InspectionQueueFilter filter, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var rows = reader.Visible(grants, active.UserId).AsNoTracking()
                .Where(row => row.Status == InspectionStatus.Open && row.StartedAt != null);
            if (filter.FacilityId is { } facilityId)
            {
                rows = rows.Where(row => row.FacilityId == facilityId);
            }

            if (filter.ProcedureId is { } procedureId)
            {
                rows = rows.Where(row => context.PublishedProcedures.Any(
                    version => version.Id == row.ProcedureVersionId && version.ProcedureId == procedureId));
            }

            if (filter.ProgramId is { } programId)
            {
                var asked = context.InspectionsOfProgram(programId);
                rows = rows.Where(row => asked.Any(inspection => inspection.Id == row.Id));
            }

            var open = await rows.OrderBy(row => row.Id).Take(MostForms).ToListAsync(token);
            var filled = await forms.ReadAsync(open, token);
            var found = open.Where(row => GapOf(filled[row.Id]) == gap).ToList();
            return new Page<InspectionItem>(
                await reader.ToItemsAsync([.. found.Skip(page.Offset).Take(page.Size)], token), found.Count);
        }, cancellationToken);
    }

    /// <summary>Null while an ordinary question is open, and when nothing is missing.</summary>
    private static InspectionGap? GapOf(InspectionForm form)
    {
        var faults = InspectionHandIn.FaultsOf(form).ToList();
        if (faults.Any(entry => entry.Fault != AnswerFault.PhotoMissing && form.Find(entry.FieldId) is not MediaField))
        {
            return null;
        }

        if (form.FieldsWithRefusedEvidence.Count > 0
            || faults.Any(entry => form.Find(entry.FieldId) is not SignatureField))
        {
            return InspectionGap.MissingEvidence;
        }

        return faults.Count > 0 ? InspectionGap.WaitingSignature : null;
    }
}
