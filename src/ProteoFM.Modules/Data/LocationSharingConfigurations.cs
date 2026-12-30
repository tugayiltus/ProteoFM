using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.LocationSharing;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Data;

internal sealed class SharingPolicyConfiguration : IEntityTypeConfiguration<SharingPolicy>
{
    public void Configure(EntityTypeBuilder<SharingPolicy> builder)
    {
        builder.ToTable("sharing_policies", Schemas.Organization, table =>
        {
            // A decision has all terms, or none when it ends the collection.
            table.HasCheckConstraint(
                "ck_sharing_policies_terms", "num_nonnulls(purpose, audience, sampling_seconds, retention_hours) IN (0, 4)");
            table.HasCheckConstraint("ck_sharing_policies_number", "number > 0");
            table.HasCheckConstraint("ck_sharing_policies_sampling", "sampling_seconds BETWEEN 15 AND 900");
            table.HasCheckConstraint("ck_sharing_policies_retention", "retention_hours BETWEEN 1 AND 720");
        });
        builder.HasKey(row => new { row.TenantId, row.Number });
        builder.Property(row => row.Purpose).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Audience).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SharingSessionConfiguration : IEntityTypeConfiguration<SharingSession>
{
    public void Configure(EntityTypeBuilder<SharingSession> builder)
    {
        builder.ToTable("sharing_sessions", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_sharing_sessions_shift", "started_at < ends_at");
            table.HasCheckConstraint("ck_sharing_sessions_end", "num_nonnulls(ended_at, end_reason, keep_until) IN (0, 3)");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.EndReason).HasConversion<string>().HasMaxLength(Lengths.Code);

        // A person shares from one device at a time.
        builder.HasIndex(row => row.MembershipId, "ux_sharing_sessions_open").IsUnique().HasFilter("ended_at IS NULL");
        builder.HasIndex(row => new { row.TenantId, row.MembershipId, row.StartedAt });
        builder.HasIndex(row => new { row.TenantId, row.FacilityId }).HasFilter("ended_at IS NULL");
        builder.HasIndex(row => row.KeepUntil).HasFilter("keep_until IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Shift>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ShiftId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SharingPolicy>().WithMany().HasForeignKey(row => new { row.TenantId, row.PolicyNumber })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SharingPointConfiguration : IEntityTypeConfiguration<SharingPoint>
{
    public void Configure(EntityTypeBuilder<SharingPoint> builder)
    {
        builder.ToTable("sharing_points", Schemas.Organization, table =>
            table.HasCheckConstraint(
                "ck_sharing_points_position",
                "latitude BETWEEN -90 AND 90 AND longitude BETWEEN -180 AND 180 AND accuracy_meters > 0"));
        builder.HasKey(row => new { row.TenantId, row.SessionId, row.MeasuredAt });
        builder.HasIndex(row => row.KeepUntil);
        builder.HasOne<SharingSession>().WithMany().HasForeignKey(row => new { row.TenantId, row.SessionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SharingLookConfiguration : IEntityTypeConfiguration<SharingLook>
{
    public void Configure(EntityTypeBuilder<SharingLook> builder)
    {
        builder.ToTable("sharing_looks", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_sharing_looks_count", "count > 0"));
        builder.HasKey(row => new { row.TenantId, row.SessionId, row.ViewerId, row.SlotStart });
        builder.HasOne<SharingSession>().WithMany().HasForeignKey(row => new { row.TenantId, row.SessionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.ViewerId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
