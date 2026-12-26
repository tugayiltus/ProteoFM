using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.FieldService;
using ProteoFM.Modules.Identity.Phones;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Data;

internal sealed class ServiceCallConfiguration : IEntityTypeConfiguration<ServiceCall>
{
    public void Configure(EntityTypeBuilder<ServiceCall> builder)
    {
        builder.ToTable("service_calls", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_service_calls_point",
                "(latitude IS NULL) = (longitude IS NULL) AND latitude BETWEEN -90 AND 90 AND longitude BETWEEN -180 AND 180");
            table.HasCheckConstraint(
                "ck_service_calls_department", "channel <> 'Department' OR department_id IS NOT NULL");
            table.HasCheckConstraint(
                "ck_service_calls_caller_phone", $"caller_phone ~ '{PhoneNumbers.Pattern}'");
        });
        builder.Property(row => row.Channel).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.DocumentNumber).HasMaxLength(Lengths.Code);
        builder.Property(row => row.CallerName).HasMaxLength(Lengths.Name);
        builder.Property(row => row.CallerPhone).HasMaxLength(Lengths.Phone);
        builder.Property(row => row.PlaceNote).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.CallerPhone }).HasFilter("caller_phone IS NOT NULL");
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(row => new { row.TenantId, row.DepartmentId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VisitConfiguration : IEntityTypeConfiguration<Visit>
{
    public void Configure(EntityTypeBuilder<Visit> builder)
    {
        builder.ToTable("visits", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_visits_steps", "finished_at IS NULL OR (arrived_at IS NOT NULL AND arrived_at <= finished_at)"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Note).HasMaxLength(Lengths.Comment);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.BookingId }).IsUnique();
        builder.HasOne<Booking>().WithMany().HasForeignKey(row => new { row.TenantId, row.BookingId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VisitPositionConfiguration : IEntityTypeConfiguration<VisitPosition>
{
    public void Configure(EntityTypeBuilder<VisitPosition> builder)
    {
        builder.ToTable("visit_positions", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_visit_positions_point", "latitude BETWEEN -90 AND 90 AND longitude BETWEEN -180 AND 180");
            table.HasCheckConstraint("ck_visit_positions_accuracy", "accuracy_meters >= 0");
        });
        builder.HasKey(row => new { row.TenantId, row.VisitId, row.Step });
        builder.Property(row => row.Step).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasOne<Visit>().WithMany().HasForeignKey(row => new { row.TenantId, row.VisitId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
