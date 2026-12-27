using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal sealed class CleaningProgramConfiguration : IEntityTypeConfiguration<CleaningProgram>
{
    public void Configure(EntityTypeBuilder<CleaningProgram> builder)
    {
        builder.ToTable("cleaning_programs", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.ProgramId });
        builder.Property(row => row.Shift).HasMaxLength(Lengths.Name);
        builder.PrimitiveCollection(row => row.Products);
        builder.PrimitiveCollection(row => row.Equipment);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InspectionProgram>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ProgramId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ZoneId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CleaningRoundConfiguration : IEntityTypeConfiguration<CleaningRound>
{
    public void Configure(EntityTypeBuilder<CleaningRound> builder)
    {
        builder.ToTable("cleaning_rounds", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_cleaning_rounds_repeats", "(repeats IS NULL) = (repeats_round_id IS NULL) AND repeats_round_id <> round_id"));
        builder.HasKey(row => new { row.TenantId, row.RoundId });
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.RoundId });
        builder.Property(row => row.Shift).HasMaxLength(Lengths.Name);
        builder.PrimitiveCollection(row => row.Products);
        builder.PrimitiveCollection(row => row.Equipment);
        builder.Property(row => row.Repeats).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasIndex(row => row.NoticeAt).HasFilter("notice_at IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.ZoneId });

        // One round makes up for the places that a round left out, and one cleans places again after its check.
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.RepeatsRoundId, row.Repeats }).IsUnique()
            .HasFilter("repeats_round_id IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InspectionRound>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.RoundId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ZoneId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CleaningRound>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.RepeatsRoundId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.RoundId })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CleaningConfirmationConfiguration : IEntityTypeConfiguration<CleaningConfirmation>
{
    public void Configure(EntityTypeBuilder<CleaningConfirmation> builder)
    {
        builder.ToTable("cleaning_confirmations", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.CheckpointId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InspectionRoundCheckpoint>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.CheckpointId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CleaningCheckConfiguration : IEntityTypeConfiguration<CleaningCheck>
{
    public void Configure(EntityTypeBuilder<CleaningCheck> builder)
    {
        builder.ToTable("cleaning_checks", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_cleaning_checks_reason", "verdict <> 'CleanAgain' OR reason IS NOT NULL"));
        builder.HasKey(row => new { row.TenantId, row.RoundId });
        builder.Property(row => row.Verdict).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CleaningRound>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.RoundId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.RoundId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CleaningFollowUpConfiguration : IEntityTypeConfiguration<CleaningFollowUp>
{
    public void Configure(EntityTypeBuilder<CleaningFollowUp> builder)
    {
        builder.ToTable("cleaning_follow_ups", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_cleaning_follow_ups_reports", "reports > 0");
            table.HasCheckConstraint("ck_cleaning_follow_ups_times", "reported_at >= opened_at AND closed_at >= opened_at");
        });

        // However many reports come at the same moment, a place of a program has one open work.
        builder.HasIndex(row => new { row.TenantId, row.ProgramId, row.LocationId }).IsUnique().HasFilter("closed_at IS NULL");
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CleaningProgram>().WithMany().HasForeignKey(row => new { row.TenantId, row.ProgramId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.LocationId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
