using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.WorkPermits;

namespace ProteoFM.Modules.Data;

internal sealed class WorkPermitTypeConfiguration : IEntityTypeConfiguration<WorkPermitType>
{
    public void Configure(EntityTypeBuilder<WorkPermitType> builder)
    {
        builder.ToTable("work_permit_types", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_work_permit_types_key", "(key IS NULL) <> (name IS NULL)"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Key).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Draft).HasColumnType("jsonb");
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Key }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.Name }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WorkPermitTypeVersionConfiguration : IEntityTypeConfiguration<WorkPermitTypeVersion>
{
    public void Configure(EntityTypeBuilder<WorkPermitTypeVersion> builder)
    {
        builder.ToTable("work_permit_type_versions", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_work_permit_type_versions_number", "number > 0"));

        // A permit names its type and its version together, so the two can never belong to different types.
        builder.HasAlternateKey(row => new { row.TenantId, row.PermitTypeId, row.Id });
        builder.Property(row => row.Terms).HasColumnType("jsonb");
        builder.HasIndex(row => new { row.TenantId, row.PermitTypeId, row.Number }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkPermitType>().WithMany().HasForeignKey(row => new { row.TenantId, row.PermitTypeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WorkPermitRequirementConfiguration : IEntityTypeConfiguration<WorkPermitRequirement>
{
    public void Configure(EntityTypeBuilder<WorkPermitRequirement> builder)
    {
        builder.ToTable("work_permit_requirements", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_work_permit_requirements_target", "num_nonnulls(work_type_id, category_id, work_order_id) = 1");
            table.HasCheckConstraint(
                "ck_work_permit_requirements_lift",
                "num_nonnulls(lifted_at, lifted_by, lift_reason) = 0 "
                + "OR (work_order_id IS NOT NULL AND num_nonnulls(lifted_at, lifted_by, lift_reason) = 3)");
        });
        builder.Property(row => row.LiftReason).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.PermitTypeId, row.WorkTypeId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.PermitTypeId, row.CategoryId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.PermitTypeId, row.WorkOrderId }).IsUnique()
            .HasFilter("lifted_at IS NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkPermitType>().WithMany().HasForeignKey(row => new { row.TenantId, row.PermitTypeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkType>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkTypeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RequestCategory>().WithMany().HasForeignKey(row => new { row.TenantId, row.CategoryId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WorkPermitConfiguration : IEntityTypeConfiguration<WorkPermit>
{
    public void Configure(EntityTypeBuilder<WorkPermit> builder)
    {
        builder.ToTable("work_permits", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_work_permits_period", "valid_from < valid_until");

            // The rule of the card, also for somebody who writes past the services.
            table.HasCheckConstraint(
                "ck_work_permits_decision", "reviewed_by <> applicant_id AND decided_by <> applicant_id");
            table.HasCheckConstraint(
                "ck_work_permits_close", "closed_by <> applicant_id AND closed_by <> handed_back_by");
            table.HasCheckConstraint(
                "ck_work_permits_approval",
                "state NOT IN ('Approved', 'Active', 'HandedBack', 'Closed', 'Renewed') OR decided_by IS NOT NULL");
            table.HasCheckConstraint(
                "ck_work_permits_start", "state NOT IN ('Active', 'HandedBack', 'Closed') OR started_at IS NOT NULL");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.StopReason).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.ExtraMeasures).HasMaxLength(Lengths.Description);
        builder.Property(row => row.DecisionNote).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.StopNote).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.HandBackNote).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId, row.PermitTypeId }).IsUnique()
            .HasFilter("state = 'Active'").HasDatabaseName("ux_work_permits_active");
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId, row.CreatedAt });
        builder.HasIndex(row => new { row.TenantId, row.ValidUntil });
        builder.HasIndex(row => row.ValidUntil).HasFilter("state IN ('Approved', 'Active')")
            .HasDatabaseName("ix_work_permits_due");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkPermitTypeVersion>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.PermitTypeId, row.TypeVersionId })
            .HasPrincipalKey(row => new { row.TenantId, row.PermitTypeId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.ScopeLocationId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.ScopeAssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkType>().WithMany().HasForeignKey(row => new { row.TenantId, row.ScopeWorkTypeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RequestCategory>().WithMany().HasForeignKey(row => new { row.TenantId, row.ScopeCategoryId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkPermit>().WithMany().HasForeignKey(row => new { row.TenantId, row.RenewedFromId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.ApprovalFileId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.HandBackFileId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WorkPermitCrewMemberConfiguration : IEntityTypeConfiguration<WorkPermitCrewMember>
{
    public void Configure(EntityTypeBuilder<WorkPermitCrewMember> builder)
    {
        builder.ToTable("work_permit_crew", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.PermitId, row.MembershipId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkPermit>().WithMany().HasForeignKey(row => new { row.TenantId, row.PermitId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
