using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>Keeps how a person wants to see dates. Only that person reads and changes it.</summary>
public sealed class UserPreferenceService(ProteoDbContext context, OrganizationAccess access)
{
    public Task<UserPreferences> ReadAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(
            active,
            async (_, token) => await context.UserPreferences.Where(row => row.UserId == active.UserId)
                .Select(row => new UserPreferences(row.DateFormat, row.WeekStart)).SingleOrDefaultAsync(token)
                ?? UserPreferences.Default,
            cancellationToken);
    }

    /// <summary>Saves the complete choice. The last of two changes at the same time counts.</summary>
    public Task<UserPreferences> UpdateAsync(
        ActiveSession active, UserPreferences preferences, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(preferences);
        if (!Enum.IsDefined(preferences.DateFormat))
        {
            throw FieldChecks.NotSupported("dateFormat");
        }

        if (!Enum.IsDefined(preferences.WeekStart))
        {
            throw FieldChecks.NotSupported("weekStart");
        }

        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO org.user_preferences (tenant_id, user_id, date_format, week_start)
                VALUES ({active.TenantId}, {active.UserId}, {preferences.DateFormat.ToString()},
                    {preferences.WeekStart.ToString()})
                ON CONFLICT (tenant_id, user_id) DO UPDATE SET date_format = excluded.date_format,
                    week_start = excluded.week_start
                """, token);
            return preferences;
        }, cancellationToken);
    }
}
