using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Reports;

namespace ProteoFM.Modules.Data;

internal sealed class ReportBoardConfiguration : IEntityTypeConfiguration<ReportBoard>
{
    public void Configure(EntityTypeBuilder<ReportBoard> builder)
    {
        builder.ToTable("dashboards", Schemas.Organization);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.SharedWith).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Cards).IsJsonList();
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.UserId, row.Name }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
