using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Modules.Data;

internal sealed class RoleProfileConfiguration : IEntityTypeConfiguration<RoleProfile>
{
    public void Configure(EntityTypeBuilder<RoleProfile> builder)
    {
        builder.ToTable("role_profiles", Schemas.Identity, table => table.HasCheckConstraint(
            "ck_role_profiles_permissions",
            "cardinality(permissions) > 0 "
            + "AND NOT permissions && ARRAY['ManageMembers', 'ManageOrgSettings', 'ManageIntegrations']"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Permissions).HasColumnType("text[]");
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Name }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RoleProfileGrantConfiguration : IEntityTypeConfiguration<RoleProfileGrant>
{
    public void Configure(EntityTypeBuilder<RoleProfileGrant> builder)
    {
        builder.ToTable("role_profile_grants", Schemas.Identity);
        builder.HasIndex(row => new { row.TenantId, row.MembershipId, row.ProfileId, row.FacilityId })
            .IsUnique().AreNullsDistinct(false);
        builder.HasIndex(row => new { row.TenantId, row.ProfileId });
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RoleProfile>().WithMany().HasForeignKey(row => new { row.TenantId, row.ProfileId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
