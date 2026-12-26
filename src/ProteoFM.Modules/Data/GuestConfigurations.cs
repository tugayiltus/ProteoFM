using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.WorkOrders.Guests;

namespace ProteoFM.Modules.Data;

internal sealed class GuestLinkConfiguration : IEntityTypeConfiguration<GuestLink>
{
    public void Configure(EntityTypeBuilder<GuestLink> builder)
    {
        builder.ToTable("guest_links", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.CodeHash).HasMaxLength(Lengths.Hash);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.CodeHash).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.CreatedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.LocationId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class GuestRequestConfiguration : IEntityTypeConfiguration<GuestRequest>
{
    public void Configure(EntityTypeBuilder<GuestRequest> builder)
    {
        builder.ToTable("guest_requests", Schemas.Organization);
        builder.Property(row => row.KeyHash).HasMaxLength(Lengths.Hash);
        builder.Property(row => row.ContentHash).HasMaxLength(Lengths.Hash);
        builder.Property(row => row.Title).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Description).HasMaxLength(Lengths.Description);
        builder.HasIndex(row => row.KeyHash).IsUnique();

        // One request is of one guest.
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.GuestLinkId, row.CreatedAt });
        builder.HasIndex(row => new { row.TenantId, row.CreatedAt });
        builder.HasOne<GuestLink>().WithMany().HasForeignKey(row => new { row.TenantId, row.GuestLinkId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
