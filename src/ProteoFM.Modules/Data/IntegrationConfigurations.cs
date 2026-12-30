using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Modules.Data;

internal sealed class ConnectorConfiguration : IEntityTypeConfiguration<Connector>
{
    public void Configure(EntityTypeBuilder<Connector> builder)
    {
        builder.ToTable("connectors", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_connectors_scopes", "cardinality(scopes) > 0");
            table.HasCheckConstraint("ck_connectors_sites", "cardinality(facility_ids) > 0");
            table.HasCheckConstraint("ck_connectors_source", "source_system ~ '^[a-z0-9]+(-[a-z0-9]+)*$'");
            table.HasCheckConstraint("ck_connectors_end", "valid_until > created_at");
        });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.SourceSystem).HasMaxLength(Lengths.Code);
        builder.Property(row => row.KeyHash).HasMaxLength(Lengths.Hash);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.KeyHash).IsUnique();

        // One open connection for each system. A closed one makes room for the next.
        builder.HasIndex(row => new { row.TenantId, row.SourceSystem }).IsUnique().HasFilter("revoked_at IS NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
