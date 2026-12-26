using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Data;

internal sealed class InspectionProgramConfiguration : IEntityTypeConfiguration<InspectionProgram>
{
    public void Configure(EntityTypeBuilder<InspectionProgram> builder)
    {
        builder.ToTable("inspection_programs", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_inspection_programs_every", "every BETWEEN 1 AND 365");
            table.HasCheckConstraint("ck_inspection_programs_minute", "local_minute BETWEEN 0 AND 1439");
            table.HasCheckConstraint("ck_inspection_programs_window", "window_minutes > 0");
            table.HasCheckConstraint("ck_inspection_programs_next", "is_active OR next_at IS NULL");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Unit).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.TimeZone).HasMaxLength(Lengths.TimeZone);
        builder.PrimitiveCollection(row => row.Months);
        builder.PrimitiveCollection(row => row.SkippedDays);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.NextAt).HasFilter("next_at IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Team>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.TeamId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InspectionProgramCheckpointConfiguration : IEntityTypeConfiguration<InspectionProgramCheckpoint>
{
    public void Configure(EntityTypeBuilder<InspectionProgramCheckpoint> builder)
    {
        builder.ToTable("inspection_program_checkpoints", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_inspection_program_checkpoints_position", "position > 0");
            table.HasCheckConstraint("ck_inspection_program_checkpoints_place", "COALESCE(location_id, asset_id) IS NOT NULL");
        });
        builder.HasKey(row => new { row.TenantId, row.ProgramId, row.Position });
        builder.Property(row => row.Hint).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.AssigneeId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InspectionProgram>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ProgramId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.LocationId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);

        // Without the facility in the key, because an asset can move.
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Procedure>().WithMany().HasForeignKey(row => new { row.TenantId, row.ProcedureId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssigneeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InspectionRoundConfiguration : IEntityTypeConfiguration<InspectionRound>
{
    public void Configure(EntityTypeBuilder<InspectionRound> builder)
    {
        builder.ToTable("inspection_rounds", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_inspection_rounds_window", "due_at > starts_at");
            table.HasCheckConstraint("ck_inspection_rounds_origin",
                "(period_on IS NULL) = (created_by IS NOT NULL) AND (created_by IS NULL OR started_at IS NOT NULL)");
            table.HasCheckConstraint("ck_inspection_rounds_finished",
                "(finished_at IS NULL) = (is_nonconforming IS NULL) AND (finished_at IS NOT NULL OR score IS NULL) "
                + "AND (finished_at IS NULL OR (started_at IS NOT NULL AND finished_at >= started_at))");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.Property(row => row.Score).HasPrecision(5, 2);
        builder.HasIndex(row => new { row.ProgramId, row.PeriodOn }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.StartsAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InspectionProgram>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ProgramId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Team>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.TeamId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InspectionRoundCheckpointConfiguration : IEntityTypeConfiguration<InspectionRoundCheckpoint>
{
    public void Configure(EntityTypeBuilder<InspectionRoundCheckpoint> builder)
    {
        builder.ToTable("inspection_round_checkpoints", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_inspection_round_checkpoints_position", "position > 0");
            table.HasCheckConstraint("ck_inspection_round_checkpoints_place", "COALESCE(location_id, asset_id) IS NOT NULL");
            table.HasCheckConstraint("ck_inspection_round_checkpoints_outcome",
                "(outcome IS NULL) = (outcome_reason IS NULL) AND (outcome IS NULL) = (outcome_by IS NULL) "
                + "AND (outcome IS NULL) = (outcome_at IS NULL)");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.Property(row => row.Hint).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Outcome).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.OutcomeReason).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.RoundId, row.Position }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.AssigneeId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InspectionRound>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.RoundId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PublishedProcedure>().WithMany().HasForeignKey(row => new { row.TenantId, row.ProcedureVersionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.LocationId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssigneeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
