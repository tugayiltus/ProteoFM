using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.EnvironmentDuties;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal sealed class InspectionConfiguration : IEntityTypeConfiguration<Inspection>
{
    public void Configure(EntityTypeBuilder<Inspection> builder)
    {
        builder.ToTable("inspections", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_inspections_owner",
                "CASE WHEN work_order_id IS NULL THEN assignee_id IS NOT NULL ELSE assignee_id IS NULL "
                + "AND due_at IS NULL AND started_at IS NOT NULL "
                + "AND (status = 'HandedIn' OR (location_id IS NULL AND asset_id IS NULL)) END");
            table.HasCheckConstraint("ck_inspections_round", "round_checkpoint_id IS NULL OR work_order_id IS NULL");
            table.HasCheckConstraint(
                "ck_inspections_last_control",
                "last_control_id IS NULL OR (work_order_id IS NULL AND round_checkpoint_id IS NULL)");
            table.HasCheckConstraint(
                "ck_inspections_environment_period",
                "environment_period_id IS NULL "
                + "OR num_nonnulls(work_order_id, round_checkpoint_id, last_control_id, location_id, asset_id) = 0");
            table.HasCheckConstraint("ck_inspections_handed_in",
                "(status = 'HandedIn') = (handed_in_at IS NOT NULL) AND (status = 'HandedIn') = (handed_in_by IS NOT NULL) "
                + "AND (status = 'HandedIn') = (is_nonconforming IS NOT NULL) AND (status = 'HandedIn' OR score IS NULL) "
                + "AND (status <> 'HandedIn' OR (started_at IS NOT NULL AND handed_in_at >= started_at))");
            table.HasCheckConstraint("ck_inspections_heading", "heading IS NULL OR status = 'HandedIn'");
            table.HasCheckConstraint("ck_inspections_cancelled",
                "(status = 'Cancelled') = (cancelled_at IS NOT NULL) "
                + "AND (status = 'Cancelled') = (cancel_reason IS NOT NULL)");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.Property(row => row.Score).HasPrecision(5, 2);
        builder.Property(row => row.Status).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Heading).HasColumnType("jsonb").HasConversion(
            heading => JsonSerializer.Serialize(heading, JsonSerializerOptions.Web),
            text => JsonSerializer.Deserialize<InspectionHeading>(text, JsonSerializerOptions.Web)!);
        builder.Property(row => row.CancelReason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.Status });
        builder.HasIndex(row => new { row.TenantId, row.AssigneeId });
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId });
        builder.HasIndex(row => row.WorkOrderId, "ix_inspections_open_of_work").IsUnique().HasFilter("status = 'Open'");
        builder.HasIndex(row => row.RoundCheckpointId, "ix_inspections_one_of_checkpoint").IsUnique()
            .HasFilter("status <> 'Cancelled'");
        builder.HasIndex(row => row.LastControlId, "ix_inspections_one_of_last_control").IsUnique()
            .HasFilter("status <> 'Cancelled'");
        builder.HasIndex(row => row.EnvironmentPeriodId, "ix_inspections_one_of_environment_period").IsUnique()
            .HasFilter("status <> 'Cancelled'");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<LastControl>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.LastControlId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EnvironmentPeriod>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.EnvironmentPeriodId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PublishedProcedure>().WithMany().HasForeignKey(row => new { row.TenantId, row.ProcedureVersionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InspectionRoundCheckpoint>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.RoundCheckpointId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.LocationId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);

        // Without the facility in the key, so that the inspection stays where it was when the asset moves.
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssigneeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InspectionAnswerConfiguration : IEntityTypeConfiguration<InspectionAnswer>
{
    public void Configure(EntityTypeBuilder<InspectionAnswer> builder)
    {
        builder.ToTable("inspection_answers", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_inspection_answers_version", "version > 0"));
        builder.HasKey(row => new { row.TenantId, row.InspectionId, row.FieldId, row.Version });
        builder.Property(row => row.Content).HasColumnType("jsonb");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Inspection>().WithMany().HasForeignKey(row => new { row.TenantId, row.InspectionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InspectionReviewConfiguration : IEntityTypeConfiguration<InspectionReview>
{
    public void Configure(EntityTypeBuilder<InspectionReview> builder)
    {
        builder.ToTable("inspection_reviews", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_inspection_reviews_seen", "document_id IS NOT NULL OR video_id IS NOT NULL"));
        builder.HasKey(row => new { row.TenantId, row.InspectionId, row.FieldId, row.ReviewedBy });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Inspection>().WithMany().HasForeignKey(row => new { row.TenantId, row.InspectionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InspectionEvidenceConfiguration : IEntityTypeConfiguration<InspectionEvidence>
{
    public void Configure(EntityTypeBuilder<InspectionEvidence> builder)
    {
        builder.ToTable("inspection_evidence", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_inspection_evidence_signature",
                "(signed_at IS NULL) = (signer_role IS NULL) AND (signed_at IS NULL) = (declaration IS NULL) "
                + "AND (signed_at IS NULL) = (signed_answers_version IS NULL)");
            table.HasCheckConstraint("ck_inspection_evidence_removed", "(removed_at IS NULL) = (removed_by IS NULL)");
            table.HasCheckConstraint("ck_inspection_evidence_marks", "original_id IS NOT NULL OR marks = '[]'::jsonb");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.InspectionId, row.FieldId, row.Id });
        builder.Property(row => row.Marks).IsJsonList().HasDefaultValueSql("'[]'::jsonb");
        builder.Property(row => row.Note).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.SignerRole).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Declaration).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.FileId }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Inspection>().WithMany().HasForeignKey(row => new { row.TenantId, row.InspectionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.FileId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InspectionEvidence>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.InspectionId, row.FieldId, row.OriginalId })
            .HasPrincipalKey(row => new { row.TenantId, row.InspectionId, row.FieldId, row.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
