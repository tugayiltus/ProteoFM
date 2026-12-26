using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Identity;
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

internal sealed class RequestRouteConfiguration : IEntityTypeConfiguration<RequestRoute>
{
    public void Configure(EntityTypeBuilder<RequestRoute> builder)
    {
        builder.ToTable("request_routes", Schemas.Organization);

        // One request goes one way.
        builder.HasKey(row => new { row.TenantId, row.WorkOrderId });
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RequestRoutingRuleVersion>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.RuleVersionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RequestApprovalStepConfiguration : IEntityTypeConfiguration<RequestApprovalStep>
{
    public void Configure(EntityTypeBuilder<RequestApprovalStep> builder)
    {
        builder.ToTable("request_approval_steps", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_request_approval_steps_position", "position > 0");

            // A decision has a time, and only a step that was open can be decided.
            table.HasCheckConstraint(
                "ck_request_approval_steps_decided",
                "(decided_at IS NULL) = (decision IS NULL) AND (decided_at IS NULL OR opened_at IS NOT NULL)");
        });
        builder.Property(row => row.Decision).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId, row.Position }).IsUnique();
        builder.HasIndex(row => row.DueAt).HasFilter("decided_at IS NULL AND escalated_at IS NULL")
            .HasDatabaseName("ix_request_approval_steps_due");
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.ApproverId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
