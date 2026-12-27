using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal sealed class FieldRuleSetConfiguration : IEntityTypeConfiguration<FieldRuleSet>
{
    public void Configure(EntityTypeBuilder<FieldRuleSet> builder)
    {
        builder.ToTable("field_rule_sets", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.WorkTypeId });
        builder.Property(row => row.Draft).HasColumnType("jsonb");
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkType>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkTypeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FieldRuleVersionConfiguration : IEntityTypeConfiguration<FieldRuleVersion>
{
    public void Configure(EntityTypeBuilder<FieldRuleVersion> builder)
    {
        builder.ToTable("field_rule_versions", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_field_rule_versions_number", "number >= 1"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Definition).HasColumnType("jsonb");
        builder.HasIndex(row => new { row.TenantId, row.WorkTypeId, row.Number }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkType>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkTypeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FieldProofConfiguration : IEntityTypeConfiguration<FieldProof>
{
    public void Configure(EntityTypeBuilder<FieldProof> builder)
    {
        builder.ToTable("field_proofs", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_field_proofs_value", "(value IS NULL) = (unit IS NULL)");
            table.HasCheckConstraint("ck_field_proofs_source", "(kind = 'LivePicture') = (source IS NOT NULL)");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.WorkOrderId, row.ConditionId, row.Id });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Unit).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Source).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Value).HasPrecision(FieldProof.Precision, FieldProof.Scale);
        builder.HasIndex(row => new { row.TenantId, row.FileId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FieldRuleVersion>().WithMany().HasForeignKey(row => new { row.TenantId, row.FieldRuleVersionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.FileId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PlaceCenterConfiguration : IEntityTypeConfiguration<PlaceCenter>
{
    public void Configure(EntityTypeBuilder<PlaceCenter> builder)
    {
        builder.ToTable("place_centers", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_place_centers_target", "(facility_id IS NULL) <> (asset_id IS NULL)");
            table.HasCheckConstraint(
                "ck_place_centers_position", "latitude BETWEEN -90 AND 90 AND longitude BETWEEN -180 AND 180");
        });
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.AssetId }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PlaceCheckConfiguration : IEntityTypeConfiguration<PlaceCheck>
{
    public void Configure(EntityTypeBuilder<PlaceCheck> builder)
    {
        builder.ToTable("place_checks", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_place_checks_measurement",
                "(measured_at IS NULL) = (accuracy_meters IS NULL) AND (measured_at IS NULL) = (distance_meters IS NULL)");
            table.HasCheckConstraint(
                "ck_place_checks_review",
                "(reviewed_by IS NULL) = (is_accepted IS NULL) AND (reviewed_by IS NULL) = (reviewed_at IS NULL) "
                + "AND (reviewed_by IS NULL) = (review_reason IS NULL) "
                + "AND (reviewed_by IS NULL OR (outcome = 'Uncertain' AND reviewed_by <> checked_by))");
        });
        builder.Property(row => row.Outcome).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.ReviewReason).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId, row.ConditionId, row.CheckedAt });
        builder.HasIndex(row => new { row.TenantId, row.CheckedBy });
        builder.HasIndex(row => row.KeepUntil).HasFilter("measured_at IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FieldRuleVersion>().WithMany().HasForeignKey(row => new { row.TenantId, row.FieldRuleVersionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FieldRuleReleaseConfiguration : IEntityTypeConfiguration<FieldRuleRelease>
{
    public void Configure(EntityTypeBuilder<FieldRuleRelease> builder)
    {
        builder.ToTable("field_rule_releases", Schemas.Organization);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new
        {
            row.TenantId,
            row.WorkOrderId,
            row.FieldRuleVersionId,
            row.ConditionId,
            row.GrantedBy,
        }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FieldRuleVersion>().WithMany().HasForeignKey(row => new { row.TenantId, row.FieldRuleVersionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ThresholdFollowUpConfiguration : IEntityTypeConfiguration<ThresholdFollowUp>
{
    public void Configure(EntityTypeBuilder<ThresholdFollowUp> builder)
    {
        builder.ToTable("threshold_follow_ups", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_threshold_follow_ups_finding", "(finding_id IS NULL) = (facility_id IS NULL)"));
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId, row.ConditionId }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FieldProof>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.WorkOrderId, row.ConditionId, row.ProofId })
            .HasPrincipalKey(row => new { row.TenantId, row.WorkOrderId, row.ConditionId, row.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // Both name the facility, so that the finding belongs to the place of the work.
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.FindingId }).IsUnique();
        builder.HasOne<Finding>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.FindingId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}
