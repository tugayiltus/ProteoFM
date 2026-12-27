using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal sealed class ControlPlanConfiguration : IEntityTypeConfiguration<ControlPlan>
{
    public void Configure(EntityTypeBuilder<ControlPlan> builder)
    {
        builder.ToTable("control_plans", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_control_plans_inspector", "num_nonnulls(inspector_id, outside_body) = 1");
            table.HasCheckConstraint("ck_control_plans_period", "every BETWEEN 1 AND 365 AND reminder_days BETWEEN 0 AND 365");
            table.HasCheckConstraint("ck_control_plans_notice", "is_active OR next_notice_at IS NULL");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Title).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Type).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.OutsideBody).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Standard).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Unit).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.NextNoticeAt).HasFilter("next_notice_at IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.NextDueOn });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.InspectorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ControlRecordConfiguration : IEntityTypeConfiguration<ControlRecord>
{
    public void Configure(EntityTypeBuilder<ControlRecord> builder)
    {
        builder.ToTable("control_records", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_control_records_inspector", "num_nonnulls(inspector_id, outside_body) = 1"));
        builder.Property(row => row.Outcome).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.OutsideBody).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Note).HasMaxLength(Lengths.Description);
        builder.HasIndex(row => new { row.TenantId, row.PlanId, row.PerformedOn });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ControlPlan>().WithMany().HasForeignKey(row => new { row.TenantId, row.PlanId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.InspectorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CertificateConfiguration : IEntityTypeConfiguration<Certificate>
{
    public void Configure(EntityTypeBuilder<Certificate> builder)
    {
        builder.ToTable("certificates", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.NextNoticeAt).HasFilter("next_notice_at IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CertificateVersionConfiguration : IEntityTypeConfiguration<CertificateVersion>
{
    public void Configure(EntityTypeBuilder<CertificateVersion> builder)
    {
        builder.ToTable("certificate_versions", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_certificate_versions_validity", "valid_from <= valid_until"));
        builder.Property(row => row.DocumentNumber).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Issuer).HasMaxLength(Lengths.Name);
        builder.HasIndex(row => new { row.TenantId, row.CertificateId, row.Number }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.FileId }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Certificate>().WithMany().HasForeignKey(row => new { row.TenantId, row.CertificateId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.FileId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CalibrationConfiguration : IEntityTypeConfiguration<Calibration>
{
    public void Configure(EntityTypeBuilder<Calibration> builder)
    {
        builder.ToTable("calibrations", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_calibrations_tolerance",
                "tolerance >= 0 AND is_within_tolerance = (abs(measured_value - reference_value) <= tolerance)");
            table.HasCheckConstraint("ck_calibrations_finding", "is_within_tolerance = (finding_id IS NULL)");
        });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Unit).HasMaxLength(Lengths.Code);
        builder.Property(row => row.ReferenceValue).HasPrecision(NewCalibration.Digits, NewCalibration.Decimals);
        builder.Property(row => row.Tolerance).HasPrecision(NewCalibration.Digits, NewCalibration.Decimals);
        builder.Property(row => row.MeasuredValue).HasPrecision(NewCalibration.Digits, NewCalibration.Decimals);
        builder.Property(row => row.Note).HasMaxLength(Lengths.Description);
        builder.HasIndex(row => new { row.TenantId, row.AssetId, row.MeasuredAt, row.Name, row.ReferenceValue }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.FindingId }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Finding>().WithMany().HasForeignKey(row => new { row.TenantId, row.FindingId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class LastControlConfiguration : IEntityTypeConfiguration<LastControl>
{
    public void Configure(EntityTypeBuilder<LastControl> builder)
    {
        builder.ToTable("last_controls", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_last_controls_cancelled", "(cancelled_at IS NULL) = (cancel_reason IS NULL)"));
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.Property(row => row.CancelReason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.FinishedAt });

        // One finish asks for one control, and one failed control is repeated once.
        builder.HasIndex(row => new { row.WorkOrderId, row.FinishedAt }, "ix_last_controls_one_of_finish").IsUnique()
            .HasFilter("previous_id IS NULL");
        builder.HasIndex(row => row.PreviousId, "ix_last_controls_one_repeat").IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PublishedProcedure>().WithMany().HasForeignKey(row => new { row.TenantId, row.ProcedureVersionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<LastControl>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.PreviousId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}
