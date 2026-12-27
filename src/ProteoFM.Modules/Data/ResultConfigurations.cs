using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Modules.Data;

internal sealed class ResultLinkConfiguration : IEntityTypeConfiguration<ResultLink>
{
    public void Configure(EntityTypeBuilder<ResultLink> builder)
    {
        builder.ToTable("result_links", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_result_links_end", "expires_at > created_at"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.RecipientName).HasMaxLength(Lengths.Name);
        builder.Property(row => row.RecipientEmail).HasMaxLength(Lengths.Email);
        builder.Property(row => row.CodeHash).HasMaxLength(Lengths.Hash);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.CodeHash).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.InspectionId, row.CreatedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Inspection>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.InspectionId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ResultLinkOpeningConfiguration : IEntityTypeConfiguration<ResultLinkOpening>
{
    public void Configure(EntityTypeBuilder<ResultLinkOpening> builder)
    {
        builder.ToTable("result_link_openings", Schemas.Organization);
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasIndex(row => new { row.TenantId, row.LinkId, row.OpenedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ResultLink>().WithMany().HasForeignKey(row => new { row.TenantId, row.LinkId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
