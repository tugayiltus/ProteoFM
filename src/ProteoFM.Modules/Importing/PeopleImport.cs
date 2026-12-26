using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Invitations;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Modules.Importing;

/// <summary>Invites people. It never creates an account or a membership and never links one.</summary>
internal sealed class PeopleImport(ProteoDbContext context, InvitationService invitations) : IImportRules
{
    public async Task<ImportPlan> CheckAsync(
        ActiveSession active, Facility site, IReadOnlyList<CheckedRow> rows, CancellationToken cancellationToken)
    {
        CheckedRow.RefuseRepeats(rows, ImportFields.Email, invitations.Normalize);
        foreach (var row in rows.Where(row => row.Status == ImportRowStatus.New))
        {
            if (InvitationService.FindEmailProblem(row[ImportFields.Email]) is { } problem)
            {
                row.Refuse(ImportFields.Email, problem);
            }
        }

        var emails = rows.Where(row => row.Status == ImportRowStatus.New)
            .Select(row => row[ImportFields.Email]!).ToArray();
        var normalized = emails.Select(invitations.Normalize).ToArray();
        var members = await invitations.FindMembersAsync(emails, cancellationToken);
        var pending = await context.Invitations
            .Where(row => row.Status == InvitationStatus.Pending && normalized.Contains(row.NormalizedEmail))
            .Select(row => row.NormalizedEmail).ToHashSetAsync(cancellationToken);

        var added = new List<(int Position, Guid Id, NewInvitation Input)>();
        foreach (var row in rows)
        {
            if (row.Status == ImportRowStatus.New)
            {
                var email = row[ImportFields.Email]!;
                var name = invitations.Normalize(email);
                if (members.Contains(name))
                {
                    row.Skip(ImportFields.Email, "invitation.already_member");
                    continue;
                }

                if (pending.Contains(name))
                {
                    row.Skip(ImportFields.Email, "invitation.pending");
                    continue;
                }
            }

            if (row[ImportFields.DisplayName]?.Length > Lengths.Name)
            {
                row.Refuse(ImportFields.DisplayName, "too_long");
            }

            if (ReadGrant(row, site) is { } grant && row.Status == ImportRowStatus.New)
            {
                added.Add((row.Position, Guid.CreateVersion7(), new NewInvitation(row[ImportFields.Email]!, [grant])));
            }
        }

        return new ImportPlan([ImportPlan.Source(site)], async token =>
        {
            await invitations.AddAsync(active, [.. added.Select(person => (person.Id, person.Input))], token);
            return added.ToDictionary(person => person.Position, person => person.Id);
        });
    }

    /// <summary>An administrator of the organization has no site, every other role has the site of the import.</summary>
    private static Grant? ReadGrant(CheckedRow row, Facility site)
    {
        var code = row[ImportFields.FacilityCode];
        if (row.ReadName<Role>(ImportFields.Role) is not { } role)
        {
            return null;
        }

        if (role == Role.OrgAdmin)
        {
            if (code is null)
            {
                return new Grant(role, null);
            }

            row.Refuse(ImportFields.FacilityCode, "member.grant_scope");
            return null;
        }

        if (code == site.Code)
        {
            return new Grant(role, site.Id);
        }

        row.Refuse(ImportFields.FacilityCode, code is null ? "required" : "import.other_facility");
        return null;
    }
}
