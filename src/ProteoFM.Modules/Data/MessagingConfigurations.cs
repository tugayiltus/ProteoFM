using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Messaging;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal sealed class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> builder)
    {
        builder.ToTable("conversations", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_conversations_kind",
                "(kind = 'Department') = (department_id IS NOT NULL) AND (kind = 'Direct') = (first_membership_id IS NOT NULL) "
                + "AND (kind = 'Direct') = (second_membership_id IS NOT NULL)");
            table.HasCheckConstraint("ck_conversations_pair", "first_membership_id <> second_membership_id");
            table.HasCheckConstraint(
                "ck_conversations_sequence", "last_sequence >= 0 AND (last_sequence > 0) = (last_message_at IS NOT NULL)");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasIndex(row => new { row.TenantId, row.DepartmentId }).IsUnique().HasFilter("department_id IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.FirstMembershipId, row.SecondMembershipId }).IsUnique()
            .HasFilter("first_membership_id IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.SecondMembershipId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(row => new { row.TenantId, row.DepartmentId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.FirstMembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.SecondMembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ConversationMessageConfiguration : IEntityTypeConfiguration<ConversationMessage>
{
    public void Configure(EntityTypeBuilder<ConversationMessage> builder)
    {
        builder.ToTable(
            "messages", Schemas.Organization, table => table.HasCheckConstraint("ck_messages_sequence", "sequence > 0"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Text).HasMaxLength(Lengths.Comment);

        // Two messages can never have the same number, whatever goes wrong with the lock.
        builder.HasIndex(row => new { row.TenantId, row.ConversationId, row.Sequence }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Conversation>().WithMany().HasForeignKey(row => new { row.TenantId, row.ConversationId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ConversationReceiptConfiguration : IEntityTypeConfiguration<ConversationReceipt>
{
    public void Configure(EntityTypeBuilder<ConversationReceipt> builder)
    {
        builder.ToTable("conversation_receipts", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_conversation_receipts_sequence", "read_sequence >= 0"));
        builder.HasKey(row => new { row.TenantId, row.ConversationId, row.UserId });
        builder.HasIndex(row => new { row.TenantId, row.UserId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Conversation>().WithMany().HasForeignKey(row => new { row.TenantId, row.ConversationId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PersonPresenceConfiguration : IEntityTypeConfiguration<PersonPresence>
{
    public void Configure(EntityTypeBuilder<PersonPresence> builder)
    {
        builder.ToTable("presences", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.UserId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
