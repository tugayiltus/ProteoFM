using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal sealed class RequestCategoryTeamConfiguration : IEntityTypeConfiguration<RequestCategoryTeam>
{
    public void Configure(EntityTypeBuilder<RequestCategoryTeam> builder)
    {
        builder.ToTable("request_category_teams", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.CategoryId, row.TeamId });
        builder.HasOne<RequestCategory>().WithMany().HasForeignKey(row => new { row.TenantId, row.CategoryId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        // With the facility, so that the team is always one of the facility that the row names.
        builder.HasOne<Team>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.TeamId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RequestDefinitionConfiguration : IEntityTypeConfiguration<RequestDefinition>
{
    public void Configure(EntityTypeBuilder<RequestDefinition> builder)
    {
        builder.ToTable("request_definitions", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Title).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Description).HasMaxLength(Lengths.Description);
        builder.Property(row => row.Icon).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Draft).HasColumnType("jsonb");
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.CategoryId, row.Position });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RequestCategory>().WithMany().HasForeignKey(row => new { row.TenantId, row.CategoryId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RequestDefinitionVersionConfiguration : IEntityTypeConfiguration<RequestDefinitionVersion>
{
    public void Configure(EntityTypeBuilder<RequestDefinitionVersion> builder)
    {
        builder.ToTable("request_definition_versions", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_request_definition_versions_number", "number > 0"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Title).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Description).HasMaxLength(Lengths.Description);
        builder.Property(row => row.Definition).HasColumnType("jsonb");
        builder.HasIndex(row => new { row.TenantId, row.DefinitionId, row.Number }).IsUnique();
        builder.HasOne<RequestDefinition>().WithMany().HasForeignKey(row => new { row.TenantId, row.DefinitionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RequestAnswerSetConfiguration : IEntityTypeConfiguration<RequestAnswerSet>
{
    public void Configure(EntityTypeBuilder<RequestAnswerSet> builder)
    {
        builder.ToTable("request_answer_sets", Schemas.Organization);

        // One work order has one set.
        builder.HasKey(row => new { row.TenantId, row.WorkOrderId });
        builder.Property(row => row.Answers).HasColumnType("jsonb");
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RequestDefinitionVersion>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.DefinitionVersionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
