using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.FieldRules;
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
