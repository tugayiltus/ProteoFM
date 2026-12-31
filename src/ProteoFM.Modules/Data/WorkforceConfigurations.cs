using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Data;

internal sealed class ShiftConfiguration : IEntityTypeConfiguration<Shift>
{
    public void Configure(EntityTypeBuilder<Shift> builder)
    {
        builder.ToTable("shifts", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_shifts_start_minute", "start_minute BETWEEN 0 AND 1439");
            table.HasCheckConstraint("ck_shifts_end_minute", "end_minute BETWEEN 0 AND 1439");
            table.HasCheckConstraint(
                "ck_shifts_weekdays", "cardinality(weekdays) > 0 AND weekdays <@ ARRAY[1, 2, 3, 4, 5, 6, 7]");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.Name }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ShiftMemberConfiguration : IEntityTypeConfiguration<ShiftMember>
{
    public void Configure(EntityTypeBuilder<ShiftMember> builder)
    {
        builder.ToTable("shift_members", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.ShiftId, row.MembershipId });
        builder.HasIndex(row => new { row.TenantId, row.MembershipId });
        builder.HasOne<Shift>().WithMany().HasForeignKey(row => new { row.TenantId, row.ShiftId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AbsenceConfiguration : IEntityTypeConfiguration<Absence>
{
    public void Configure(EntityTypeBuilder<Absence> builder)
    {
        builder.ToTable("absences", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_absences_period", "starts_at < ends_at"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.HasIndex(row => new { row.TenantId, row.MembershipId, row.EndsAt });
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SkillConfiguration : IEntityTypeConfiguration<Skill>
{
    public void Configure(EntityTypeBuilder<Skill> builder)
    {
        builder.ToTable("skills", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Name }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WorkforceProfileConfiguration : IEntityTypeConfiguration<WorkforceProfile>
{
    public void Configure(EntityTypeBuilder<WorkforceProfile> builder)
    {
        builder.ToTable("workforce_profiles", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.MembershipId });
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class QualificationConfiguration : IEntityTypeConfiguration<Qualification>
{
    public void Configure(EntityTypeBuilder<Qualification> builder)
    {
        builder.ToTable("qualifications", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_qualifications_validity", "valid_from <= valid_until"));
        builder.HasIndex(row => new { row.TenantId, row.MembershipId, row.SkillId });
        builder.HasIndex(row => new { row.TenantId, row.FileId }).IsUnique();
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Skill>().WithMany().HasForeignKey(row => new { row.TenantId, row.SkillId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.FileId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ServiceZoneConfiguration : IEntityTypeConfiguration<ServiceZone>
{
    public void Configure(EntityTypeBuilder<ServiceZone> builder)
    {
        builder.ToTable("service_zones", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Name }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ServiceZonePlaceConfiguration : IEntityTypeConfiguration<ServiceZonePlace>
{
    public void Configure(EntityTypeBuilder<ServiceZonePlace> builder)
    {
        builder.ToTable("service_zone_places", Schemas.Organization);
        // The whole site is one place, so it also stands only once in a zone.
        builder.HasIndex(row => new { row.TenantId, row.ServiceZoneId, row.FacilityId, row.LocationId }).IsUnique()
            .AreNullsDistinct(false);
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.LocationId });
        builder.HasOne<ServiceZone>().WithMany().HasForeignKey(row => new { row.TenantId, row.ServiceZoneId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.LocationId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ServiceZoneMemberConfiguration : IEntityTypeConfiguration<ServiceZoneMember>
{
    public void Configure(EntityTypeBuilder<ServiceZoneMember> builder)
    {
        builder.ToTable("service_zone_members", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.ServiceZoneId, row.MembershipId });
        builder.HasIndex(row => new { row.TenantId, row.MembershipId });
        builder.HasOne<ServiceZone>().WithMany().HasForeignKey(row => new { row.TenantId, row.ServiceZoneId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class LeaveRequestConfiguration : IEntityTypeConfiguration<LeaveRequest>
{
    public void Configure(EntityTypeBuilder<LeaveRequest> builder)
    {
        builder.ToTable("leave_requests", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_leave_requests_days", "first_day <= last_day");
            table.HasCheckConstraint(
                "ck_leave_requests_absence", "(status = 'Approved') = (absence_id IS NOT NULL)");
        });
        builder.Property(row => row.Status).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.HasIndex(row => new { row.TenantId, row.MembershipId, row.FirstDay });
        builder.HasIndex(row => new { row.TenantId, row.AbsenceId }).IsUnique();
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Absence>().WithMany().HasForeignKey(row => new { row.TenantId, row.AbsenceId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>The migration adds what the model cannot say: two bookings of one person that count never overlap.</summary>
internal sealed class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> builder)
    {
        builder.ToTable("bookings", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_bookings_period", "starts_at < ends_at"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId }).IsUnique().HasFilter("released_at IS NULL");
        builder.HasIndex(row => new { row.TenantId, row.MembershipId, row.EndsAt }).HasFilter("released_at IS NULL");
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Shift>().WithMany().HasForeignKey(row => new { row.TenantId, row.ShiftId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ShiftHandoverConfiguration : IEntityTypeConfiguration<ShiftHandover>
{
    public void Configure(EntityTypeBuilder<ShiftHandover> builder)
    {
        builder.ToTable("shift_handovers", Schemas.Organization);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Note).HasMaxLength(Lengths.Comment);
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId, row.CreatedAt });
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Booking>().WithMany().HasForeignKey(row => new { row.TenantId, row.FromBookingId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Booking>().WithMany().HasForeignKey(row => new { row.TenantId, row.ToBookingId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.FromMembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.ToMembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AssignmentPolicyConfiguration : IEntityTypeConfiguration<AssignmentPolicy>
{
    public void Configure(EntityTypeBuilder<AssignmentPolicy> builder)
    {
        builder.ToTable("assignment_policies", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.FacilityId });
        builder.Property(row => row.Mode).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.NextRunAt).HasFilter("mode = 'Automatic'");
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AssignmentCheckConfiguration : IEntityTypeConfiguration<AssignmentCheck>
{
    public void Configure(EntityTypeBuilder<AssignmentCheck> builder)
    {
        builder.ToTable("assignment_checks", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.WorkOrderId });
        builder.Property(row => row.Code).HasMaxLength(Lengths.Code);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WorkSupportRequestConfiguration : IEntityTypeConfiguration<WorkSupportRequest>
{
    public void Configure(EntityTypeBuilder<WorkSupportRequest> builder)
    {
        builder.ToTable("work_support_requests", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_work_support_requests_decision",
                "(state IN ('Approved', 'Refused')) = (decided_at IS NOT NULL) "
                + "AND (decided_at IS NULL) = (decided_by IS NULL)");
            table.HasCheckConstraint(
                "ck_work_support_requests_next",
                "(to_membership_id IS NOT NULL) = (kind = 'Handover' AND state = 'Approved')");
        });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Attempted).HasMaxLength(Lengths.Comment);
        builder.Property(row => row.Need).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.DecisionNote).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId, row.CreatedAt });
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId }).IsUnique().HasFilter("state = 'Waiting'");
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.ToMembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class OutsidePersonConfiguration : IEntityTypeConfiguration<OutsidePerson>
{
    public void Configure(EntityTypeBuilder<OutsidePerson> builder)
    {
        builder.ToTable("outside_people", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id, row.MembershipId });
        builder.Property(row => row.SourceSystem).HasMaxLength(Lengths.Code);
        builder.Property(row => row.OutsideId).HasMaxLength(Lengths.Key);
        builder.HasIndex(row => new { row.TenantId, row.SourceSystem, row.OutsideId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.SourceSystem, row.MembershipId }).IsUnique();
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal static class OutsideEntryConfiguration
{
    /// <summary>The conditions that both kinds of entries share.</summary>
    public static void IsOutsideEntry<TEntry>(this EntityTypeBuilder<TEntry> builder, string table, Action<TableBuilder<TEntry>> own)
        where TEntry : OutsideEntry
    {
        builder.ToTable(table, Schemas.Organization, checks =>
        {
            checks.HasCheckConstraint($"ck_{table}_conflict", "(review = 'None') = (conflict IS NULL)");
            checks.HasCheckConstraint(
                $"ck_{table}_decision",
                "(review IN ('Accepted', 'Ignored')) = (decided_at IS NOT NULL) AND (decided_at IS NULL) = (decided_by IS NULL)");
            own(checks);
        });
        builder.Property(row => row.SourceSystem).HasMaxLength(Lengths.Code);
        builder.Property(row => row.RecordKey).HasMaxLength(Lengths.Key);
        builder.Property(row => row.Review).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Conflict).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.SourceSystem, row.RecordKey }).IsUnique();

        // The entry belongs to the person that the outside number means, and to nobody else.
        builder.HasOne<OutsidePerson>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.OutsidePersonId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id, row.MembershipId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class OutsideAvailabilityConfiguration : IEntityTypeConfiguration<OutsideAvailability>
{
    public void Configure(EntityTypeBuilder<OutsideAvailability> builder)
    {
        builder.IsOutsideEntry("outside_availabilities", table =>
            table.HasCheckConstraint("ck_outside_availabilities_period", "starts_at < ends_at"));
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasIndex(row => new { row.TenantId, row.MembershipId, row.EndsAt });
    }
}

internal sealed class OutsideCertificateConfiguration : IEntityTypeConfiguration<OutsideCertificate>
{
    public void Configure(EntityTypeBuilder<OutsideCertificate> builder)
    {
        builder.IsOutsideEntry("outside_certificates", table =>
            table.HasCheckConstraint("ck_outside_certificates_days", "valid_until IS NULL OR valid_from <= valid_until"));
        builder.HasIndex(row => new { row.TenantId, row.MembershipId, row.SkillId });
        builder.HasOne<Skill>().WithMany().HasForeignKey(row => new { row.TenantId, row.SkillId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
