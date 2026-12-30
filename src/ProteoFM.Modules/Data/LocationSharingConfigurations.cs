using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.LocationSharing;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Modules.Data;

internal sealed class SharingPolicyConfiguration : IEntityTypeConfiguration<SharingPolicy>
{
    public void Configure(EntityTypeBuilder<SharingPolicy> builder)
    {
        builder.ToTable("sharing_policies", Schemas.Organization, table =>
        {
            // A decision has all terms, or none when it ends the collection.
            table.HasCheckConstraint(
                "ck_sharing_policies_terms", "num_nonnulls(purpose, audience, sampling_seconds, retention_hours) IN (0, 4)");
            table.HasCheckConstraint("ck_sharing_policies_number", "number > 0");
            table.HasCheckConstraint("ck_sharing_policies_sampling", "sampling_seconds BETWEEN 15 AND 900");
            table.HasCheckConstraint("ck_sharing_policies_retention", "retention_hours BETWEEN 1 AND 720");
        });
        builder.HasKey(row => new { row.TenantId, row.Number });
        builder.Property(row => row.Purpose).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Audience).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
