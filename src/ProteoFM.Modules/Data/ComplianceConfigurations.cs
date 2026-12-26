using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Compliance;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal sealed class ComplianceDocumentConfiguration : IEntityTypeConfiguration<ComplianceDocument>
{
    public void Configure(EntityTypeBuilder<ComplianceDocument> builder)
    {
        builder.ToTable("compliance_documents", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_compliance_documents_source", "(inspection_id IS NULL) <> (work_order_id IS NULL)");
            table.HasCheckConstraint(
                "ck_compliance_documents_number", "number >= 1 AND (number = 1) = (previous_id IS NULL)");
            table.HasCheckConstraint("ck_compliance_documents_file", "(size IS NULL) = (stored_at IS NULL)");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Ignore(row => row.Source);
        builder.Ignore(row => row.SourceId);
        builder.Property(row => row.Snapshot).HasColumnType("jsonb");
        builder.HasIndex(row => new { row.TenantId, row.InspectionId, row.Number }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId, row.Number }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Inspection>().WithMany().HasForeignKey(row => new { row.TenantId, row.InspectionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ComplianceDocument>().WithMany().HasForeignKey(row => new { row.TenantId, row.PreviousId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
