using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Measurements;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal sealed class AssistanceSettingsConfiguration : IEntityTypeConfiguration<AssistanceSettings>
{
    public void Configure(EntityTypeBuilder<AssistanceSettings> builder)
    {
        builder.ToTable("assistance_settings", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_assistance_settings_transcription",
                "(transcription_address IS NOT NULL OR (NOT transcribes AND transcription_key IS NULL))");
            table.HasCheckConstraint(
                "ck_assistance_settings_drafting",
                "(drafting_address IS NOT NULL OR (NOT drafts AND NOT suggests_steps AND drafting_key IS NULL))");
        });
        builder.HasKey(row => row.TenantId);
        builder.Property(row => row.TranscriptionAddress).HasMaxLength(AssistanceSettingsService.LongestAddress);
        builder.Property(row => row.DraftingAddress).HasMaxLength(AssistanceSettingsService.LongestAddress);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TranscriptConfiguration : IEntityTypeConfiguration<Transcript>
{
    public void Configure(EntityTypeBuilder<Transcript> builder)
    {
        builder.ToTable("transcripts", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_transcripts_text",
            "(state = 'Done') = (machine_text IS NOT NULL) AND (work_order_id IS NULL OR text IS NOT NULL)"));
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Language).HasMaxLength(Lengths.Locale);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.MachineText).HasMaxLength(Lengths.Description);
        builder.Property(row => row.Text).HasMaxLength(Lengths.Description);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.FileId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId }).IsUnique().HasFilter("work_order_id IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.CreatedBy }).HasFilter("work_order_id IS NULL");
        builder.HasIndex(row => row.CreatedAt).HasFilter("work_order_id IS NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.FileId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SuggestionConfiguration : IEntityTypeConfiguration<Suggestion>
{
    public void Configure(EntityTypeBuilder<Suggestion> builder)
    {
        builder.ToTable("suggestions", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_suggestions_source",
            "(kind = 'Recording') = (transcript_id IS NOT NULL) AND (kind = 'Picture' OR file_id IS NULL) "
            + "AND (kind = 'Finding') = (finding_id IS NOT NULL) AND (kind = 'Measurement') = (alarm_id IS NOT NULL)"));
        builder.HasKey(row => row.Id);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.SourceText).HasMaxLength(Lengths.Description);
        builder.Property(row => row.Language).HasMaxLength(Lengths.Locale);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Draft).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Fields).IsJsonList();
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.CreatedAt });
        builder.HasIndex(row => new { row.TenantId, row.AlarmId }).HasFilter("alarm_id IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.FileId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Finding>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.FindingId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MeasurementAlarm>().WithMany().HasForeignKey(row => new { row.TenantId, row.AlarmId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RequestCategory>().WithMany().HasForeignKey(row => new { row.TenantId, row.CategoryId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkType>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkTypeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SuggestionDecisionConfiguration : IEntityTypeConfiguration<SuggestionDecision>
{
    public void Configure(EntityTypeBuilder<SuggestionDecision> builder)
    {
        builder.ToTable("suggestion_decisions", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_suggestion_decisions_result",
            "is_approved = (work_order_id IS NOT NULL) AND is_approved = (reason IS NULL) AND (is_approved OR NOT is_existing_work)"));

        // A suggestion is decided once.
        builder.HasKey(row => row.SuggestionId);
        builder.Property(row => row.SuggestionId).ValueGeneratedNever();
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Changes).IsJsonList();
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Suggestion>().WithOne()
            .HasForeignKey<SuggestionDecision>(row => new { row.TenantId, row.SuggestionId })
            .HasPrincipalKey<Suggestion>(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}
