using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal sealed class RequestRoutingConfiguration : IEntityTypeConfiguration<RequestRouting>
{
    public void Configure(EntityTypeBuilder<RequestRouting> builder)
    {
        builder.ToTable("request_routings", Schemas.Organization);
        builder.Property(row => row.Draft).HasColumnType("jsonb");
        builder.Property(row => row.Version).IsConcurrencyToken();

        // An organization has one set of rules.
        builder.HasIndex(row => row.TenantId).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RequestRoutingRuleVersionConfiguration : IEntityTypeConfiguration<RequestRoutingRuleVersion>
{
    public void Configure(EntityTypeBuilder<RequestRoutingRuleVersion> builder)
    {
        builder.ToTable("request_routing_rule_versions", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_request_routing_rule_versions_number", "number > 0"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Rules).HasColumnType("jsonb");
        builder.HasIndex(row => new { row.TenantId, row.Number }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
