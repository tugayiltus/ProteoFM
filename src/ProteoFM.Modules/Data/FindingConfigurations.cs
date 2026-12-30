using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal sealed class FindingConfiguration : IEntityTypeConfiguration<Finding>
{
    public void Configure(EntityTypeBuilder<Finding> builder)
    {
        builder.ToTable("findings", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_findings_question",
                "(inspection_id IS NULL) = (field_id IS NULL) AND (inspection_id IS NOT NULL OR NOT is_critical_question) "
                + "AND (NOT is_critical_question OR severity = 'Critical')");
            table.HasCheckConstraint("ck_findings_owner", "state <> 'InCorrection' OR responsible_id IS NOT NULL");
            table.HasCheckConstraint("ck_findings_due", "(responsible_id IS NULL) = (due_at IS NULL) AND (due_at IS NULL) = (due_set_at IS NULL)");
            table.HasCheckConstraint("ck_findings_notice",
                "notices_sent >= 0 AND (next_notice_at IS NULL "
                + "OR (due_at IS NOT NULL AND state IN ('Open', 'InCorrection', 'Reopened')))");
            table.HasCheckConstraint("ck_findings_closed",
                "(state = 'Closed') = (closed_at IS NOT NULL) "
                + "AND (state NOT IN ('AwaitingVerification', 'Closed', 'Reopened') OR corrected_at IS NOT NULL)");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.Property(row => row.Title).HasMaxLength(ProcedureLimits.LongestLabel);
        builder.Property(row => row.Description).HasMaxLength(Lengths.Description);
        builder.Property(row => row.SerialNumber).HasMaxLength(Lengths.Name);
        builder.Property(row => row.NeedsService).HasDefaultValue(false);
        builder.Property(row => row.Severity).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.Property(row => row.EscalationLevels).IsJsonList().HasDefaultValueSql("'[]'::jsonb");
        builder.HasIndex(row => row.NextNoticeAt).HasFilter("next_notice_at IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.State });
        builder.HasIndex(row => new { row.TenantId, row.ResponsibleId });
        builder.HasIndex(row => new { row.TenantId, row.InspectionId, row.FieldId }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Inspection>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.InspectionId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.OriginWorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(row => new { row.TenantId, row.CorrectiveWorkOrderId }).IsUnique();
        builder.HasOne<WorkOrder>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.CorrectiveWorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.LocationId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);

        // Without the facility in the key, so that the finding stays where it was when the asset moves.
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.ResponsibleId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FindingCorrectionConfiguration : IEntityTypeConfiguration<FindingCorrection>
{
    public void Configure(EntityTypeBuilder<FindingCorrection> builder)
    {
        builder.ToTable("finding_corrections", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.FindingId, row.Id });
        builder.Property(row => row.RootCause).HasMaxLength(Lengths.Description);
        builder.Property(row => row.Correction).HasMaxLength(Lengths.Description);
        builder.Property(row => row.Prevention).HasMaxLength(Lengths.Description);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Finding>().WithMany().HasForeignKey(row => new { row.TenantId, row.FindingId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FindingVerificationConfiguration : IEntityTypeConfiguration<FindingVerification>
{
    public void Configure(EntityTypeBuilder<FindingVerification> builder)
    {
        builder.ToTable("finding_verifications", Schemas.Organization);
        builder.Property(row => row.Outcome).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.FindingId, row.CorrectionId, row.Outcome }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FindingCorrection>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FindingId, row.CorrectionId })
            .HasPrincipalKey(row => new { row.TenantId, row.FindingId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FindingRuleConfiguration : IEntityTypeConfiguration<FindingRule>
{
    public void Configure(EntityTypeBuilder<FindingRule> builder)
    {
        builder.ToTable("finding_rules", Schemas.Organization);
        builder.HasKey(row => row.TenantId);
        builder.Property(row => row.AutomaticWork).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WorkOrderDependencyConfiguration : IEntityTypeConfiguration<WorkOrderDependency>
{
    public void Configure(EntityTypeBuilder<WorkOrderDependency> builder)
    {
        builder.ToTable("work_order_dependencies", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_work_order_dependencies_other", "work_order_id <> main_work_order_id"));
        builder.HasKey(row => new { row.TenantId, row.WorkOrderId });
        builder.Property(row => row.IsOpened).HasDefaultValue(false);
        builder.Property(row => row.Diagnosis).HasMaxLength(Lengths.Description);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.MainWorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
