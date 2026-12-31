using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Organizations;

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
