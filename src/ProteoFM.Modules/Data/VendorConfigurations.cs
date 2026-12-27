using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Invitations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal static class VendorKeys
{
    /// <summary>Every record of a vendor belongs to an organization, and goes only when the vendor went before.</summary>
    public static void BelongsToVendor<T>(this EntityTypeBuilder<T> builder, Expression<Func<T, object?>> key)
        where T : class, ITenantOwned
    {
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Vendor>().WithMany().HasForeignKey(key)
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    /// <summary>The job has the same vendor as the record, or two vendors could reach each other through it.</summary>
    public static void BelongsToJob<T>(this EntityTypeBuilder<T> builder, Expression<Func<T, object?>> key)
        where T : class, ITenantOwned
    {
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<VendorJob>().WithMany().HasForeignKey(key)
            .HasPrincipalKey(row => new { row.TenantId, row.VendorId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VendorConfiguration : IEntityTypeConfiguration<Vendor>
{
    public void Configure(EntityTypeBuilder<Vendor> builder)
    {
        builder.ToTable("vendors", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.ExternalCode).HasMaxLength(Lengths.Code);
        builder.Property(row => row.ServiceArea).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Website).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Address).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.ContactName).HasMaxLength(Lengths.Name);
        builder.Property(row => row.ContactEmail).HasMaxLength(Lengths.Email);
        builder.Property(row => row.ContactPhone).HasMaxLength(Lengths.Phone);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.ExternalCode }).IsUnique().HasFilter("external_code IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VendorSiteConfiguration : IEntityTypeConfiguration<VendorSite>
{
    public void Configure(EntityTypeBuilder<VendorSite> builder)
    {
        builder.ToTable("vendor_sites", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.VendorId, row.FacilityId });
        builder.BelongsToVendor(row => new { row.TenantId, row.VendorId });
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VendorCategoryConfiguration : IEntityTypeConfiguration<VendorCategory>
{
    public void Configure(EntityTypeBuilder<VendorCategory> builder)
    {
        builder.ToTable("vendor_categories", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.VendorId, row.CategoryId });
        builder.BelongsToVendor(row => new { row.TenantId, row.VendorId });
        builder.HasOne<RequestCategory>().WithMany().HasForeignKey(row => new { row.TenantId, row.CategoryId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VendorPartConfiguration : IEntityTypeConfiguration<VendorPart>
{
    public void Configure(EntityTypeBuilder<VendorPart> builder)
    {
        builder.ToTable("vendor_parts", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.VendorId, row.PartId });
        builder.BelongsToVendor(row => new { row.TenantId, row.VendorId });
        builder.HasOne<Part>().WithMany().HasForeignKey(row => new { row.TenantId, row.PartId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VendorAssetConfiguration : IEntityTypeConfiguration<VendorAsset>
{
    public void Configure(EntityTypeBuilder<VendorAsset> builder)
    {
        builder.ToTable("vendor_assets", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.VendorId, row.AssetId });
        builder.BelongsToVendor(row => new { row.TenantId, row.VendorId });
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VendorDocumentConfiguration : IEntityTypeConfiguration<VendorDocument>
{
    public void Configure(EntityTypeBuilder<VendorDocument> builder)
    {
        builder.ToTable("vendor_documents", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_vendor_documents_notice",
            "notice_days BETWEEN 0 AND 365 AND (next_notice_at IS NULL OR (valid_until IS NOT NULL AND withdrawn_at IS NULL))"));
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.VendorId });
        builder.HasIndex(row => row.NextNoticeAt).HasFilter("next_notice_at IS NOT NULL");
        builder.BelongsToVendor(row => new { row.TenantId, row.VendorId });
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.FileId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VendorContractConfiguration : IEntityTypeConfiguration<VendorContract>
{
    public void Configure(EntityTypeBuilder<VendorContract> builder)
    {
        builder.ToTable("vendor_contracts", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_vendor_contracts_period",
                "ends_on >= starts_on AND notice_days BETWEEN 0 AND 365 AND response_minutes > 0 AND service_minutes > 0");
            table.HasCheckConstraint("ck_vendor_contracts_end", "ended_at IS NULL OR next_notice_at IS NULL");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.VendorId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Number).HasMaxLength(Lengths.Code);
        builder.Property(row => row.EndReason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.NextNoticeAt).HasFilter("next_notice_at IS NOT NULL");
        builder.BelongsToVendor(row => new { row.TenantId, row.VendorId });
    }
}

internal sealed class VendorJobConfiguration : IEntityTypeConfiguration<VendorJob>
{
    public void Configure(EntityTypeBuilder<VendorJob> builder)
    {
        builder.ToTable("vendor_jobs", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_vendor_jobs_closed",
                "(status IN ('Completed', 'Declined', 'Cancelled')) = (closed_at IS NOT NULL) "
                + "AND (status NOT IN ('Declined', 'Cancelled') OR close_reason IS NOT NULL)");
            table.HasCheckConstraint("ck_vendor_jobs_submitted", "status <> 'Submitted' OR submitted_at IS NOT NULL");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.VendorId, row.Id });
        builder.Property(row => row.Status).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Instructions).HasMaxLength(Lengths.Description);
        builder.Property(row => row.InternalNote).HasMaxLength(Lengths.Comment);
        builder.Property(row => row.ReturnReason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.CloseReason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId }).IsUnique()
            .HasDatabaseName("ux_vendor_jobs_open").HasFilter("closed_at IS NULL");
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.WorkOrderId });
        builder.BelongsToVendor(row => new { row.TenantId, row.VendorId });
        builder.HasOne<VendorContract>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.VendorId, row.ContractId })
            .HasPrincipalKey(row => new { row.TenantId, row.VendorId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VendorUpdateConfiguration : IEntityTypeConfiguration<VendorUpdate>
{
    public void Configure(EntityTypeBuilder<VendorUpdate> builder)
    {
        builder.ToTable("vendor_updates", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_vendor_updates_source",
            "(source = 'Organization') = (kind = 'ServiceNote') "
            + "AND (kind = 'ArrivalPlanned') = (planned_arrival_at IS NOT NULL) "
            + "AND (kind NOT IN ('Declined', 'Progress', 'ServiceNote') OR text IS NOT NULL)"));
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Source).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Text).HasMaxLength(Lengths.Comment);
        builder.HasIndex(row => new { row.TenantId, row.VendorId, row.JobId, row.RecordedAt });
        builder.BelongsToJob(row => new { row.TenantId, row.VendorId, row.JobId });
    }
}

internal sealed class VendorFileConfiguration : IEntityTypeConfiguration<VendorFile>
{
    public void Configure(EntityTypeBuilder<VendorFile> builder)
    {
        builder.ToTable("vendor_files", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.JobId, row.FileId });
        builder.Property(row => row.Source).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.BelongsToJob(row => new { row.TenantId, row.VendorId, row.JobId });
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.FileId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VendorRatingConfiguration : IEntityTypeConfiguration<VendorRating>
{
    public void Configure(EntityTypeBuilder<VendorRating> builder)
    {
        builder.ToTable("vendor_ratings", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_vendor_ratings_score", $"score BETWEEN {VendorRating.Worst} AND {VendorRating.Best}"));
        builder.Property(row => row.Comment).HasMaxLength(Lengths.Comment);
        builder.HasIndex(row => new { row.TenantId, row.JobId }).IsUnique();
        builder.BelongsToJob(row => new { row.TenantId, row.VendorId, row.JobId });
    }
}

internal sealed class VendorAccessConfiguration : IEntityTypeConfiguration<VendorAccess>
{
    public void Configure(EntityTypeBuilder<VendorAccess> builder)
    {
        builder.ToTable("vendor_accesses", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.VendorId, row.Id });
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.InvitationId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.MembershipId }).IsUnique();
        builder.BelongsToVendor(row => new { row.TenantId, row.VendorId });
        builder.HasOne<Invitation>().WithMany().HasForeignKey(row => new { row.TenantId, row.InvitationId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VendorAccessJobConfiguration : IEntityTypeConfiguration<VendorAccessJob>
{
    public void Configure(EntityTypeBuilder<VendorAccessJob> builder)
    {
        builder.ToTable("vendor_access_jobs", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.AccessId, row.JobId });
        builder.BelongsToJob(row => new { row.TenantId, row.VendorId, row.JobId });
        builder.HasOne<VendorAccess>().WithMany().HasForeignKey(row => new { row.TenantId, row.VendorId, row.AccessId })
            .HasPrincipalKey(row => new { row.TenantId, row.VendorId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
