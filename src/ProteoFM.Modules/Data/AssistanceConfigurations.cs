using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Files;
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
                "(drafting_address IS NOT NULL OR (NOT drafts AND drafting_key IS NULL))");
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
