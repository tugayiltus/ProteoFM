using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.EnvironmentDuties;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Invitations;
using ProteoFM.Modules.Identity.Joining;
using ProteoFM.Modules.Identity.PersonalData;
using ProteoFM.Modules.Identity.Phones;
using ProteoFM.Modules.Importing;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Messaging;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Onboarding;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.Reliability;
using ProteoFM.Modules.Security;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.Trials;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Data;

internal static class Schemas
{
    public const string Platform = "platform";
    public const string Identity = "identity";
    public const string Organization = "org";
}

internal static class Lengths
{
    public const int Code = 50;
    public const int Name = 200;
    public const int Email = 254;
    public const int Locale = 10;
    public const int TimeZone = 64;
    public const int Key = 200;
    public const int Domain = 253;
    public const int Authority = 500;
    public const int Hash = 32;
    public const int Phone = PhoneNumbers.LongestNumber;
    public const int Error = 1000;
    public const int Reason = 1000;
    public const int Comment = 2000;
    public const int Description = 4000;

    // An ending can be added to a name of 200.
    public const int FileName = 205;
}

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("tenants", Schemas.Platform, table =>
        {
            table.HasCheckConstraint("ck_tenants_slug", "slug ~ '^[a-z0-9]+(-[a-z0-9]+)*$'");
            table.HasCheckConstraint("ck_tenants_repeat_days", $"repeat_days BETWEEN 1 AND {Tenant.MostRepeatDays}");
        });
        builder.Property(row => row.Slug).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.DefaultLocale).HasMaxLength(Lengths.Locale);
        builder.Property(row => row.TimeZone).HasMaxLength(Lengths.TimeZone);
        builder.Property(row => row.Sector).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.PersonalDataNote).HasMaxLength(Lengths.Comment);
        builder.Property(row => row.RepeatDays).HasDefaultValue(Tenant.DefaultRepeatDays);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.Slug).IsUnique();
    }
}

internal sealed class FacilityConfiguration : IEntityTypeConfiguration<Facility>
{
    public void Configure(EntityTypeBuilder<Facility> builder)
    {
        builder.ToTable("facilities", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Code).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.TimeZone).HasMaxLength(Lengths.TimeZone);
        builder.Property(row => row.IsActive).HasDefaultValue(true).HasSentinel(true);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Code }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasSampleMark();
    }
}

internal sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> builder)
    {
        builder.ToTable("locations", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_locations_kind", "kind IN ('Building', 'Floor', 'Area')");
            table.HasCheckConstraint("ck_locations_parent", "parent_id <> id");
        });

        // The facility is part of the key, so a parent in another facility is impossible.
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Code).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.Code }).IsUnique();
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ParentId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasSampleMark();
    }
}

internal sealed class LocationNodeConfiguration : IEntityTypeConfiguration<LocationNode>
{
    public void Configure(EntityTypeBuilder<LocationNode> builder)
    {
        builder.ToView("location_nodes", Schemas.Organization);
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Kind).HasConversion<string>();
    }
}

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>,
    IEntityTypeConfiguration<IdentityUserToken<Guid>>,
    IEntityTypeConfiguration<IdentityUserClaim<Guid>>,
    IEntityTypeConfiguration<IdentityUserLogin<Guid>>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", Schemas.Identity);
        builder.Property(row => row.UserName).HasMaxLength(Lengths.Name);
        builder.Property(row => row.NormalizedUserName).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Email).HasMaxLength(Lengths.Name);
        builder.Property(row => row.NormalizedEmail).HasMaxLength(Lengths.Name);
        builder.Property(row => row.DisplayName).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Locale).HasMaxLength(Lengths.Locale);
        builder.Property(row => row.TimeZone).HasMaxLength(Lengths.TimeZone);
        builder.Property(row => row.ConcurrencyStamp).IsConcurrencyToken();
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.NormalizedUserName).IsUnique();
    }

    public void Configure(EntityTypeBuilder<IdentityUserToken<Guid>> builder)
    {
        builder.ToTable("user_tokens", Schemas.Identity);
        builder.HasKey(row => new { row.UserId, row.LoginProvider, row.Name });
        builder.HasOne<User>().WithMany().HasForeignKey(row => row.UserId);
    }

    public void Configure(EntityTypeBuilder<IdentityUserClaim<Guid>> builder)
    {
        builder.ToTable("user_claims", Schemas.Identity);
        builder.HasOne<User>().WithMany().HasForeignKey(row => row.UserId);
    }

    public void Configure(EntityTypeBuilder<IdentityUserLogin<Guid>> builder)
    {
        builder.ToTable("user_logins", Schemas.Identity);
        builder.HasKey(row => new { row.LoginProvider, row.ProviderKey });
        builder.HasOne<User>().WithMany().HasForeignKey(row => row.UserId);
    }
}

internal sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.ToTable("departments", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_departments_parent", "parent_id <> id"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Code).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Code }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(row => new { row.TenantId, row.ParentId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.ManagerMembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DepartmentMemberConfiguration : IEntityTypeConfiguration<DepartmentMember>
{
    public void Configure(EntityTypeBuilder<DepartmentMember> builder)
    {
        builder.ToTable("department_members", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.DepartmentId, row.MembershipId });
        builder.HasIndex(row => new { row.TenantId, row.MembershipId });
        builder.HasOne<Department>().WithMany().HasForeignKey(row => new { row.TenantId, row.DepartmentId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AssetCategoryConfiguration : IEntityTypeConfiguration<AssetCategory>
{
    public void Configure(EntityTypeBuilder<AssetCategory> builder)
    {
        builder.ToTable("asset_categories", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Code).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Code }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasSampleMark();
    }
}

internal sealed class AttributeDefinitionConfiguration : IEntityTypeConfiguration<AttributeDefinition>
{
    public void Configure(EntityTypeBuilder<AttributeDefinition> builder)
    {
        builder.ToTable("asset_attribute_definitions", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_asset_attribute_definitions_group", "\"group\" IN ('Physical', 'Functional')");
            table.HasCheckConstraint(
                "ck_asset_attribute_definitions_type", "type IN ('Text', 'Number', 'Boolean', 'Date', 'Choice')");
            table.HasCheckConstraint("ck_asset_attribute_definitions_unit", "unit IS NULL OR type = 'Number'");
            table.HasCheckConstraint(
                "ck_asset_attribute_definitions_options", "(type = 'Choice') = (cardinality(options) > 0)");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Key).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Group).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Label).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Type).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Unit).HasMaxLength(Lengths.Code);
        builder.HasIndex(row => new { row.TenantId, row.CategoryId, row.Key }).IsUnique();
        builder.HasOne<AssetCategory>().WithMany().HasForeignKey(row => new { row.TenantId, row.CategoryId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> builder)
    {
        builder.ToTable("assets", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_assets_parent", "parent_id <> id");
            table.HasCheckConstraint("ck_assets_warranty", "warranty_ends_on >= warranty_starts_on");
        });

        // The facility is part of the key, so a parent or a location in another facility is impossible.
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Code).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Brand).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Model).HasMaxLength(Lengths.Name);
        builder.Property(row => row.SerialNumber).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Criticality).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.OperatingStatus).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.OperatingStatusSource).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.OperatingStatusReason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Code }).IsUnique();
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.LocationId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ParentId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AssetCategory>().WithMany().HasForeignKey(row => new { row.TenantId, row.CategoryId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(row => new { row.TenantId, row.DepartmentId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.ResponsibleId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MaintainerId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.InspectorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasSampleMark();
    }
}

internal sealed class StoredFileConfiguration : IEntityTypeConfiguration<StoredFile>
{
    public void Configure(EntityTypeBuilder<StoredFile> builder)
    {
        builder.ToTable("files", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_files_owner",
                "(purpose = 'Asset') = (asset_id IS NOT NULL) AND (purpose IN ('Request', 'Work')) = (work_order_id IS NOT NULL) "
                + "AND (purpose = 'Part') = (part_id IS NOT NULL) "
                + "AND (purpose = 'Message') = (message_id IS NOT NULL) "
                + "AND num_nonnulls(location_id, owner_facility_id) = CASE purpose WHEN 'Location' THEN 1 ELSE 0 END");
            table.HasCheckConstraint("ck_files_scan", "(scan_state IN ('Clean', 'Uncheckable')) = (action_due_at IS NULL)");
            table.HasCheckConstraint(
                "ck_files_preview",
                "preview_size IS NULL OR (preview_size > 0 AND content_type <> 'application/pdf')");
        });

        builder.HasAlternateKey(row => new { row.TenantId, row.Id });

        // The defaults close every file from before the scan, and one that an older version adds during an upgrade.
        builder.Property(row => row.ScanState).HasConversion<string>().HasMaxLength(Lengths.Code)
            .HasDefaultValue(FileScanState.Waiting);
        builder.Property(row => row.ScanAttempts).HasDefaultValue(0);
        builder.Property(row => row.ActionDueAt).HasDefaultValueSql("now()");
        builder.HasIndex(row => row.ActionDueAt).HasFilter("action_due_at IS NOT NULL");
        builder.Property(row => row.Purpose).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.FileName);
        builder.Property(row => row.ContentType).HasMaxLength(Lengths.Code);
        builder.HasIndex(row => new { row.TenantId, row.AssetId, row.CreatedAt });
        builder.HasIndex(row => new { row.TenantId, row.PartId, row.CreatedAt });
        builder.HasIndex(row => new { row.TenantId, row.LocationId, row.CreatedAt });
        builder.HasIndex(row => new { row.TenantId, row.OwnerFacilityId, row.CreatedAt });
        builder.HasIndex(row => row.TenantId).IsUnique().HasFilter("purpose = 'Logo'");
        builder.HasIndex(row => new { row.TenantId, row.CreatedBy }).HasFilter("purpose IN ('Answer', 'MessageDraft')");
        builder.HasIndex(row => new { row.TenantId, row.MessageId }).HasFilter("message_id IS NOT NULL");
        builder.HasOne<ConversationMessage>().WithMany().HasForeignKey(row => new { row.TenantId, row.MessageId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.LocationId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Part>().WithMany().HasForeignKey(row => new { row.TenantId, row.PartId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.OwnerFacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FileDeletionConfiguration : IEntityTypeConfiguration<FileDeletion>
{
    public void Configure(EntityTypeBuilder<FileDeletion> builder)
    {
        builder.ToTable("file_deletions", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.FileId });
        builder.HasIndex(row => row.DueAt);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AssetLabelConfiguration : IEntityTypeConfiguration<AssetLabel>
{
    public void Configure(EntityTypeBuilder<AssetLabel> builder)
    {
        builder.ToTable("asset_labels", Schemas.Organization);
        builder.Property(row => row.Code).HasMaxLength(LabelCode.Length);

        // Over all organizations, so that a printed code never means two things.
        builder.HasIndex(row => row.Code).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.AssetId }).IsUnique().HasFilter("revoked_at IS NULL");
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class LocationLabelConfiguration : IEntityTypeConfiguration<LocationLabel>
{
    public void Configure(EntityTypeBuilder<LocationLabel> builder)
    {
        builder.ToTable("location_labels", Schemas.Organization);
        builder.Property(row => row.Code).HasMaxLength(LabelCode.Length);

        // Over all organizations, like the codes of assets.
        builder.HasIndex(row => row.Code).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.LocationId }).IsUnique()
            .AreNullsDistinct(false).HasFilter("revoked_at IS NULL");
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.LocationId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AssetAttributeValueConfiguration : IEntityTypeConfiguration<AssetAttributeValue>
{
    public void Configure(EntityTypeBuilder<AssetAttributeValue> builder)
    {
        builder.ToTable("asset_attribute_values", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.AssetId, row.DefinitionId });
        builder.Property(row => row.Value).HasMaxLength(AttributeValues.LongestText);
        builder.HasIndex(row => new { row.TenantId, row.DefinitionId });
        builder.HasOne<AttributeDefinition>().WithMany().HasForeignKey(row => new { row.TenantId, row.DefinitionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TeamConfiguration : IEntityTypeConfiguration<Team>
{
    public void Configure(EntityTypeBuilder<Team> builder)
    {
        builder.ToTable("teams", Schemas.Organization);

        // With the facility, so that work never waits in the queue of another facility.
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.Name }).IsUnique();
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.LeaderMembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TeamMemberConfiguration : IEntityTypeConfiguration<TeamMember>
{
    public void Configure(EntityTypeBuilder<TeamMember> builder)
    {
        builder.ToTable("team_members", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.TeamId, row.MembershipId });
        builder.HasIndex(row => new { row.TenantId, row.MembershipId });
        builder.HasOne<Team>().WithMany().HasForeignKey(row => new { row.TenantId, row.TeamId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MembershipConfiguration : IEntityTypeConfiguration<Membership>
{
    public void Configure(EntityTypeBuilder<Membership> builder)
    {
        builder.ToTable("memberships", Schemas.Identity);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.UserId });
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.UserId);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(row => row.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Vendor>().WithMany().HasForeignKey(row => new { row.TenantId, row.VendorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MemberProfileConfiguration : IEntityTypeConfiguration<MemberProfile>
{
    public void Configure(EntityTypeBuilder<MemberProfile> builder)
    {
        builder.ToView("member_profiles", Schemas.Identity);
        builder.HasKey(row => new { row.TenantId, row.UserId });
    }
}

internal sealed class RoleAssignmentConfiguration : IEntityTypeConfiguration<RoleAssignment>
{
    public void Configure(EntityTypeBuilder<RoleAssignment> builder)
    {
        builder.ToTable("role_assignments", Schemas.Identity, table => table.HasCheckConstraint(
            "ck_role_assignments_scope", "(role = 'OrgAdmin') = (facility_id IS NULL)"));
        builder.Property(row => row.Role).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasIndex(row => new { row.TenantId, row.MembershipId, row.FacilityId, row.Role })
            .IsUnique().AreNullsDistinct(false);
        builder.HasOne<Membership>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id });
        builder.HasOne<Facility>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InvitationConfiguration : IEntityTypeConfiguration<Invitation>
{
    public void Configure(EntityTypeBuilder<Invitation> builder)
    {
        builder.ToTable("invitations", Schemas.Identity, table =>
        {
            table.HasCheckConstraint("ck_invitations_status", "status IN ('Pending', 'Accepted', 'Revoked')");
            table.HasCheckConstraint(
                "ck_invitations_code", "status = 'Pending' OR (code_hash IS NULL AND phone_code_hash IS NULL)");
            table.HasCheckConstraint(
                "ck_invitations_receiver",
                "(email IS NOT NULL OR phone IS NOT NULL) AND (email IS NULL) = (normalized_email IS NULL)");
            table.HasCheckConstraint("ck_invitations_phone", $"phone ~ '{PhoneNumbers.Pattern}'");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Email).HasMaxLength(Lengths.Email);
        builder.Property(row => row.NormalizedEmail).HasMaxLength(Lengths.Email);
        builder.Property(row => row.Status).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.CodeHash).HasMaxLength(Lengths.Hash);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.CodeHash).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.NormalizedEmail }).IsUnique()
            .HasFilter("status = 'Pending'");
        builder.Property(row => row.Phone).HasMaxLength(Lengths.Phone);
        builder.Property(row => row.PhoneCodeHash).HasMaxLength(Lengths.Hash);
        builder.HasIndex(row => row.PhoneCodeHash).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.Phone }).IsUnique().HasFilter("status = 'Pending'");
        builder.HasIndex(row => new { row.TenantId, row.CreatedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.InvitedByMembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Vendor>().WithMany().HasForeignKey(row => new { row.TenantId, row.VendorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InvitationGrantConfiguration : IEntityTypeConfiguration<InvitationGrant>
{
    public void Configure(EntityTypeBuilder<InvitationGrant> builder)
    {
        builder.ToTable("invitation_grants", Schemas.Identity, table => table.HasCheckConstraint(
            "ck_invitation_grants_scope", "(role = 'OrgAdmin') = (facility_id IS NULL)"));
        builder.Property(row => row.Role).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasIndex(row => new { row.TenantId, row.InvitationId, row.FacilityId, row.Role })
            .IsUnique().AreNullsDistinct(false);
        builder.HasOne<Invitation>().WithMany().HasForeignKey(row => new { row.TenantId, row.InvitationId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class JoiningConfiguration : IEntityTypeConfiguration<JoinLink>, IEntityTypeConfiguration<JoinProof>,
    IEntityTypeConfiguration<JoinRequest>
{
    private const string RoleCheck = "role IN ('Requester', 'Technician')";

    public void Configure(EntityTypeBuilder<JoinLink> builder)
    {
        builder.ToTable("join_links", Schemas.Identity, table =>
        {
            table.HasCheckConstraint("ck_join_links_role", RoleCheck);
            table.HasCheckConstraint("ck_join_links_uses", "uses BETWEEN 0 AND max_uses");
        });

        // With the facility, so that a request never asks for another one than its link offers.
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Role).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.CodeHash).HasMaxLength(Lengths.Hash);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.CodeHash).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.CreatedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<JoinProof> builder)
    {
        builder.ToTable("join_proofs", Schemas.Identity);
        builder.Property(row => row.Email).HasMaxLength(Lengths.Email);
        builder.Property(row => row.NormalizedEmail).HasMaxLength(Lengths.Email);
        builder.Property(row => row.CodeHash).HasMaxLength(Lengths.Hash);
        builder.HasIndex(row => row.CodeHash).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.NormalizedEmail }).IsUnique();
        builder.HasOne<JoinLink>().WithMany().HasForeignKey(row => new { row.TenantId, row.JoinLinkId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<JoinRequest> builder)
    {
        builder.ToTable("join_requests", Schemas.Identity, table =>
        {
            table.HasCheckConstraint("ck_join_requests_role", RoleCheck);
            table.HasCheckConstraint("ck_join_requests_status", "status IN ('Pending', 'Approved', 'Rejected', 'Withdrawn')");
            table.HasCheckConstraint("ck_join_requests_phone", $"phone ~ '{PhoneNumbers.Pattern}'");
        });
        builder.Property(row => row.Role).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Status).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Email).HasMaxLength(Lengths.Email);
        builder.Property(row => row.DisplayName).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Phone).HasMaxLength(Lengths.Phone);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.UserId }).IsUnique().HasFilter("status = 'Pending'");
        builder.HasIndex(row => new { row.TenantId, row.CreatedAt });
        builder.HasOne<User>().WithMany().HasForeignKey(row => row.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JoinLink>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.JoinLinkId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PhoneCodeConfiguration : IEntityTypeConfiguration<PhoneCode>
{
    // The key of 32 bytes together with what the encryption adds.
    private const int LongestKey = 500;

    public void Configure(EntityTypeBuilder<PhoneCode> builder)
    {
        builder.ToTable("phone_codes", Schemas.Identity, table =>
        {
            table.HasCheckConstraint("ck_phone_codes_phone", $"phone ~ '{PhoneNumbers.Pattern}'");
            table.HasCheckConstraint("ck_phone_codes_tries", $"tries BETWEEN 0 AND {PhoneCode.MostTries}");
            table.HasCheckConstraint("ck_phone_codes_used", "used_at IS NULL OR (code_hash IS NULL AND code_key IS NULL)");
        });
        builder.Property(row => row.Phone).HasMaxLength(Lengths.Phone);
        builder.Property(row => row.CodeHash).HasMaxLength(Lengths.Hash);
        builder.Property(row => row.CodeKey).HasMaxLength(LongestKey);
        builder.HasIndex(row => new { row.TenantId, row.SubjectId, row.CreatedAt });
        builder.HasIndex(row => new { row.TenantId, row.Phone, row.CreatedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JoinLink>().WithMany().HasForeignKey(row => new { row.TenantId, row.JoinLinkId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class OnboardingConfiguration : IEntityTypeConfiguration<Registration>,
    IEntityTypeConfiguration<OnboardingSession>, IEntityTypeConfiguration<OnboardingAttempt>
{
    public void Configure(EntityTypeBuilder<Registration> builder)
    {
        builder.ToTable("registrations", Schemas.Identity);
        builder.Property(row => row.Email).HasMaxLength(Lengths.Email);
        builder.Property(row => row.NormalizedEmail).HasMaxLength(Lengths.Email);
        builder.Property(row => row.Locale).HasMaxLength(Lengths.Locale);
        builder.Property(row => row.CodeHash).HasMaxLength(Lengths.Hash);
        builder.HasIndex(row => row.NormalizedEmail).IsUnique();
        builder.HasIndex(row => row.CodeHash).IsUnique();
        builder.HasIndex(row => row.NextMailAt).HasFilter("next_mail_at IS NOT NULL");
        builder.HasIndex(row => row.ExpiresAt);
    }

    public void Configure(EntityTypeBuilder<OnboardingSession> builder)
    {
        builder.ToTable("onboarding_sessions", Schemas.Identity);
        builder.Property(row => row.KeyHash).HasMaxLength(Lengths.Hash);
        builder.HasIndex(row => row.KeyHash).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(row => row.UserId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<OnboardingAttempt> builder)
    {
        builder.ToTable("onboarding_attempts", Schemas.Identity);
        builder.Property(row => row.Key).HasMaxLength(Lengths.Key);
        builder.Property(row => row.RequestHash).HasMaxLength(Lengths.Hash);
        builder.HasIndex(row => row.TenantId).IsUnique();
        builder.HasIndex(row => new { row.UserId, row.Key }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(row => row.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PersonalDataRequestConfiguration : IEntityTypeConfiguration<PersonalDataRequest>
{
    public void Configure(EntityTypeBuilder<PersonalDataRequest> builder)
    {
        builder.ToTable("personal_data_requests", Schemas.Identity, table =>
        {
            table.HasCheckConstraint("ck_personal_data_requests_kind", "kind IN ('Correction', 'Deletion')");
            table.HasCheckConstraint(
                "ck_personal_data_requests_status", "status IN ('Open', 'Approved', 'Rejected')");
            table.HasCheckConstraint(
                "ck_personal_data_requests_confirmation", "confirmation IN ('Password', 'ProviderSignIn')");
            table.HasCheckConstraint(
                "ck_personal_data_requests_decision",
                "(status = 'Open') = (decided_at IS NULL) AND (status = 'Open') = (decided_by IS NULL) "
                + "AND (status = 'Open') = (reason IS NULL)");
            table.HasCheckConstraint(
                "ck_personal_data_requests_cleared",
                "cleared_at IS NULL OR (kind = 'Deletion' AND status = 'Approved')");
        });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Status).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Confirmation).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.OrganizationName).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Details).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();

        // One open request of a kind. An approved deletion stays the only one, also after it was carried out.
        builder.HasIndex(row => new { row.TenantId, row.UserId, row.Kind }).IsUnique()
            .HasFilter("status = 'Open' OR (kind = 'Deletion' AND status = 'Approved')");
        builder.HasIndex(row => new { row.TenantId, row.CreatedAt });
        builder.HasIndex(row => row.UserId);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.UserId })
            .HasPrincipalKey(row => new { row.TenantId, row.UserId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.DecidedBy })
            .HasPrincipalKey(row => new { row.TenantId, row.UserId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AuthProviderConfiguration : IEntityTypeConfiguration<AuthProvider>,
    IEntityTypeConfiguration<AuthProviderDomain>, IEntityTypeConfiguration<ExternalIdentity>,
    IEntityTypeConfiguration<IdentityLinkRequest>
{
    public void Configure(EntityTypeBuilder<AuthProvider> builder)
    {
        builder.ToTable("auth_providers", Schemas.Identity, table => table.HasCheckConstraint(
            "ck_auth_providers_tested", "NOT is_enabled OR (tested_revision IS NOT NULL AND tested_revision = revision)"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.AuthorityKey).HasMaxLength(Lengths.Authority);
        builder.Property(row => row.Settings).HasColumnType("jsonb");
        builder.Property(row => row.Revision).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.AuthorityKey }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<AuthProviderDomain> builder)
    {
        builder.ToTable("auth_provider_domains", Schemas.Identity);
        builder.HasKey(row => new { row.TenantId, row.Domain, row.ProviderId });
        builder.Property(row => row.Domain).HasMaxLength(Lengths.Domain);
        builder.HasIndex(row => new { row.TenantId, row.Domain }).IsUnique().HasFilter("is_default");
        builder.HasOne<AuthProvider>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.ProviderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id });
    }

    public void Configure(EntityTypeBuilder<ExternalIdentity> builder)
    {
        builder.ToTable("external_identities", Schemas.Identity);
        builder.Property(row => row.AuthorityKey).HasMaxLength(Lengths.Authority);
        builder.Property(row => row.SubjectId).HasMaxLength(Lengths.Authority);
        builder.HasIndex(row => new { row.TenantId, row.AuthorityKey, row.SubjectId }).IsUnique();
        builder.HasOne<AuthProvider>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.ProviderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.UserId })
            .HasPrincipalKey(row => new { row.TenantId, row.UserId });
    }

    public void Configure(EntityTypeBuilder<IdentityLinkRequest> builder)
    {
        builder.ToTable("identity_link_requests", Schemas.Identity);
        builder.Property(row => row.AuthorityKey).HasMaxLength(Lengths.Authority);
        builder.Property(row => row.SubjectId).HasMaxLength(Lengths.Authority);
        builder.Property(row => row.Email).HasMaxLength(IdentityLinkRequest.MaxTextLength);
        builder.Property(row => row.DisplayName).HasMaxLength(IdentityLinkRequest.MaxTextLength);
        builder.HasIndex(row => new { row.TenantId, row.AuthorityKey, row.SubjectId }).IsUnique();
        builder.HasOne<AuthProvider>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.ProviderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id });
    }
}

internal sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("sessions", Schemas.Identity);
        builder.Property(row => row.UpstreamSessionId).HasMaxLength(Lengths.Authority);
        builder.HasIndex(row => new { row.TenantId, row.ProviderId, row.UpstreamSessionId });
        builder.Property(row => row.KeyHash).HasMaxLength(Lengths.Hash);
        builder.HasIndex(row => row.KeyHash).IsUnique();
        builder.HasIndex(row => row.ExpiresAt);
        builder.HasOne<Membership>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.UserId })
            .HasPrincipalKey(row => new { row.TenantId, row.UserId });
        builder.HasOne<AuthProvider>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.ProviderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id });
    }
}

internal sealed class PlatformConfiguration : IEntityTypeConfiguration<AuditEvent>,
    IEntityTypeConfiguration<IdempotencyRecord>, IEntityTypeConfiguration<OutboxMessage>,
    IEntityTypeConfiguration<OutboxDelivery>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.ToTable("audit_events", Schemas.Platform);
        builder.Property(row => row.Action).HasMaxLength(Lengths.Key);
        builder.Property(row => row.SubjectType).HasMaxLength(Lengths.Key);
        builder.Property(row => row.CorrelationId).HasMaxLength(Lengths.Key);
        builder.Property(row => row.Details).HasColumnType("jsonb");
        builder.HasIndex(row => new { row.TenantId, row.OccurredAt, row.Id });
        builder.HasIndex(row => new { row.TenantId, row.SubjectId, row.OccurredAt })
            .HasFilter("action IN ('work_order.cancelled', 'request.cancelled')");

        // For the history of one record, the latest first. The index above holds only what the reports count.
        builder.HasIndex(row => new { row.TenantId, row.SubjectId, row.OccurredAt, row.Id });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("idempotency_records", Schemas.Platform);
        builder.HasKey(row => new { row.TenantId, row.UserId, row.Operation, row.Key });
        builder.Property(row => row.Operation).HasMaxLength(Lengths.Key);
        builder.Property(row => row.Key).HasMaxLength(Lengths.Key);
        builder.Property(row => row.RequestHash).HasMaxLength(Lengths.Hash);
        builder.Property(row => row.Location).HasMaxLength(Lengths.Authority);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox", Schemas.Platform);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Type).HasMaxLength(Lengths.Key);
        builder.Property(row => row.DeduplicationKey).HasMaxLength(Lengths.Key);
        builder.Property(row => row.CorrelationId).HasMaxLength(Lengths.Key);
        builder.Property(row => row.Payload).HasColumnType("jsonb");
        builder.Property(row => row.LastError).HasMaxLength(Lengths.Error);
        builder.HasIndex(row => new { row.TenantId, row.Type, row.DeduplicationKey }).IsUnique();
        builder.HasIndex(row => row.AvailableAt).HasFilter("processed_at IS NULL AND dead_lettered_at IS NULL");
        builder.HasIndex(row => row.DeadLetteredAt).HasFilter("dead_lettered_at IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<OutboxDelivery> builder)
    {
        builder.ToTable("outbox_deliveries", Schemas.Platform);
        builder.HasKey(row => new { row.TenantId, row.MessageId, row.Consumer });
        builder.Property(row => row.Consumer).HasMaxLength(Lengths.Key);
        builder.HasOne<OutboxMessage>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.MessageId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id });
    }
}

internal sealed class RequestCategoryConfiguration : IEntityTypeConfiguration<RequestCategory>
{
    public void Configure(EntityTypeBuilder<RequestCategory> builder)
    {
        builder.ToTable("request_categories", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_request_categories_minutes", "least_minutes BETWEEN 1 AND 10080"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Priority).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Name }).IsUnique();
        builder.Property(row => row.Description).HasMaxLength(Lengths.Description);
        builder.Property(row => row.Icon).HasMaxLength(Lengths.Code);
        builder.HasIndex(row => new { row.TenantId, row.ParentId });
        builder.HasOne<RequestCategory>().WithMany().HasForeignKey(row => new { row.TenantId, row.ParentId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WorkCalendarConfiguration : IEntityTypeConfiguration<WorkCalendar>
{
    public void Configure(EntityTypeBuilder<WorkCalendar> builder)
    {
        builder.ToTable("work_calendars", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_work_calendars_hours", "jsonb_array_length(hours) > 0"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.TimeZone).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Hours).HasColumnType("jsonb").HasConversion(
            hours => JsonSerializer.Serialize(hours, JsonSerializerOptions.Web),
            text => JsonSerializer.Deserialize<List<WorkingHours>>(text, JsonSerializerOptions.Web)!,
            new ValueComparer<List<WorkingHours>>(
                (left, right) => left!.SequenceEqual(right!),
                hours => hours.Aggregate(0, (hash, row) => HashCode.Combine(hash, row)),
                hours => hours.ToList()));
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.SeriesId, row.Number }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.SeriesId }).IsUnique().HasFilter("published_at IS NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SlaPolicyConfiguration : IEntityTypeConfiguration<SlaPolicy>
{
    public void Configure(EntityTypeBuilder<SlaPolicy> builder)
    {
        builder.ToTable("sla_policies", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Targets).IsJsonList();
        builder.PrimitiveCollection(row => row.PausingReasons).ElementType().HasConversion<string>();
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.Number }).IsUnique().AreNullsDistinct(false);
        builder.HasIndex(row => new { row.TenantId, row.FacilityId }).IsUnique().AreNullsDistinct(false)
            .HasFilter("published_at IS NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkCalendar>().WithMany().HasForeignKey(row => new { row.TenantId, row.CalendarSeriesId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SlaPeriodConfiguration : IEntityTypeConfiguration<SlaPeriod>
{
    public void Configure(EntityTypeBuilder<SlaPeriod> builder)
    {
        builder.ToTable("sla_periods", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_sla_periods_end",
                "(ended_at IS NULL) = (outcome IS NULL) AND ended_at >= started_at");
            table.HasCheckConstraint("ck_sla_periods_escalation",
                "next_escalation_at IS NULL OR (ended_at IS NULL AND paused_at IS NULL)");
            table.HasCheckConstraint("ck_sla_periods_pause", "ended_at IS NULL OR paused_at IS NULL");
            table.HasCheckConstraint("ck_sla_periods_reopened",
                "NOT is_reopened OR (response_due_at IS NULL AND responded_at IS NULL)");
        });
        builder.Property(row => row.Priority).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Outcome).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.EscalationLevels).IsJsonList().HasDefaultValueSql("'[]'::jsonb");
        builder.HasAlternateKey(row => new { row.TenantId, row.WorkOrderId, row.Id });
        builder.HasIndex(row => row.NextEscalationAt).HasFilter("next_escalation_at IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId }).IsUnique().HasFilter("ended_at IS NULL");
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId, row.StartedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SlaPolicy>().WithMany().HasForeignKey(row => new { row.TenantId, row.PolicyId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkCalendar>().WithMany().HasForeignKey(row => new { row.TenantId, row.CalendarId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ClosureCodeConfiguration : IEntityTypeConfiguration<ClosureCode>
{
    public void Configure(EntityTypeBuilder<ClosureCode> builder)
    {
        builder.ToTable("closure_codes", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Name }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WorkTypeGrantConfiguration : IEntityTypeConfiguration<WorkTypeGrant>
{
    public void Configure(EntityTypeBuilder<WorkTypeGrant> builder)
    {
        builder.ToTable("work_type_grants", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.MembershipId, row.WorkTypeId });
        builder.HasIndex(row => new { row.TenantId, row.WorkTypeId });
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkType>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkTypeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FailureModeConfiguration : IEntityTypeConfiguration<FailureMode>
{
    public void Configure(EntityTypeBuilder<FailureMode> builder)
    {
        builder.ToTable("failure_modes", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Name }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DowntimeConfiguration : IEntityTypeConfiguration<Downtime>
{
    public void Configure(EntityTypeBuilder<Downtime> builder)
    {
        builder.ToTable("downtimes", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_downtimes_end", "ended_at > started_at");
            table.HasCheckConstraint("ck_downtimes_failure_mode", "failure_mode_id IS NULL OR NOT is_planned");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Effect).HasMaxLength(Lengths.Comment);
        builder.Property(row => row.RootCause).HasMaxLength(Lengths.Comment);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.AssetId, row.StartedAt });

        // An asset can stand still only once at a time. This holds also for two requests at the same moment.
        builder.HasIndex(row => new { row.TenantId, row.AssetId }).IsUnique().HasFilter("ended_at IS NULL");
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FailureMode>().WithMany().HasForeignKey(row => new { row.TenantId, row.FailureModeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DowntimeCorrectionConfiguration : IEntityTypeConfiguration<DowntimeCorrection>
{
    public void Configure(EntityTypeBuilder<DowntimeCorrection> builder)
    {
        builder.ToTable("downtime_corrections", Schemas.Organization);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Effect).HasMaxLength(Lengths.Comment);
        builder.Property(row => row.RootCause).HasMaxLength(Lengths.Comment);
        builder.Property(row => row.CorrectionReason).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.DowntimeId, row.CorrectedAt });
        builder.HasOne<Downtime>().WithMany().HasForeignKey(row => new { row.TenantId, row.DowntimeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FailureMode>().WithMany().HasForeignKey(row => new { row.TenantId, row.FailureModeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WorkTypeConfiguration : IEntityTypeConfiguration<WorkType>
{
    public void Configure(EntityTypeBuilder<WorkType> builder)
    {
        builder.ToTable("work_types", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_work_types_name", "(key IS NULL) <> (name IS NULL)"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Key).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Key }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.Name }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WorkOrderTemplateConfiguration : IEntityTypeConfiguration<WorkOrderTemplate>
{
    public void Configure(EntityTypeBuilder<WorkOrderTemplate> builder)
    {
        builder.ToTable("work_order_templates", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_work_order_templates_estimate", "estimate_minutes BETWEEN 1 AND 10080");
            table.HasCheckConstraint(
                "ck_work_order_templates_cost", "expected_cost > 0 AND (expected_cost IS NULL) = (currency IS NULL)");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Title).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Description).HasMaxLength(Lengths.Description);
        builder.Property(row => row.Priority).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Name }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkType>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkTypeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(row => new { row.TenantId, row.DepartmentId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Procedure>().WithMany().HasForeignKey(row => new { row.TenantId, row.ProcedureId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.Property(row => row.ExpectedCost).IsMoney();
        builder.Property(row => row.Currency).HasMaxLength(StockRules.CurrencyLength);
        builder.HasOne<ProcedureFile>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.ProcedureId, row.DocumentId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Vendor>().WithMany().HasForeignKey(row => new { row.TenantId, row.VendorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TemplatePartConfiguration : IEntityTypeConfiguration<TemplatePart>
{
    public void Configure(EntityTypeBuilder<TemplatePart> builder)
    {
        builder.ToTable("work_order_template_parts", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_work_order_template_parts_quantity", "quantity > 0 AND spare_quantity >= 0"));
        builder.HasKey(row => new { row.TenantId, row.TemplateId, row.PartId });
        builder.Property(row => row.Quantity).IsQuantity();
        builder.Property(row => row.SpareQuantity).IsQuantity();
        builder.HasOne<WorkOrderTemplate>().WithMany().HasForeignKey(row => new { row.TenantId, row.TemplateId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Part>().WithMany().HasForeignKey(row => new { row.TenantId, row.PartId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WorkMaterialsConfiguration : IEntityTypeConfiguration<WorkMaterials>
{
    public void Configure(EntityTypeBuilder<WorkMaterials> builder)
    {
        builder.ToTable("work_materials", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_work_materials_cost", "expected_cost > 0 AND (expected_cost IS NULL) = (currency IS NULL)");
            table.HasCheckConstraint(
                "ck_work_materials_document", "(document_id IS NULL) = (procedure_version_id IS NULL)");
        });
        builder.HasKey(row => new { row.TenantId, row.WorkOrderId });
        builder.Property(row => row.ExpectedCost).IsMoney();
        builder.Property(row => row.Currency).HasMaxLength(StockRules.CurrencyLength);
        builder.HasOne<WorkOrder>().WithOne().HasForeignKey<WorkMaterials>(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey<WorkOrder>(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PublishedProcedureFile>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.ProcedureVersionId, row.DocumentId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Vendor>().WithMany().HasForeignKey(row => new { row.TenantId, row.VendorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TemplateFollowUpConfiguration : IEntityTypeConfiguration<TemplateFollowUp>
{
    public void Configure(EntityTypeBuilder<TemplateFollowUp> builder)
    {
        builder.ToTable("work_order_template_follow_ups", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_work_order_template_follow_ups_itself", "opens_template_id <> template_id"));
        builder.HasKey(row => new { row.TenantId, row.TemplateId, row.FieldId });
        builder.HasOne<WorkOrderTemplate>().WithMany().HasForeignKey(row => new { row.TenantId, row.TemplateId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrderTemplate>().WithMany().HasForeignKey(row => new { row.TenantId, row.OpensTemplateId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProcedureConfiguration : IEntityTypeConfiguration<Procedure>
{
    public void Configure(EntityTypeBuilder<Procedure> builder)
    {
        builder.ToTable("procedures", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_procedures_gallery", "(gallery_code IS NULL) = (gallery_version IS NULL) AND gallery_version > 0"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Code).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Title).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Description).HasMaxLength(Lengths.Description);
        builder.Property(row => row.Sector).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.SubSector).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Draft).HasColumnType("jsonb");
        builder.Property(row => row.GalleryCode).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Code }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AssetCategory>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetCategoryId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkType>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkTypeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PublishedProcedureConfiguration : IEntityTypeConfiguration<PublishedProcedure>
{
    public void Configure(EntityTypeBuilder<PublishedProcedure> builder)
    {
        builder.ToTable("procedure_versions", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_procedure_versions_number", "number > 0"));
        // Named here, because a configuration that runs earlier and refers to this key would name it after the class.
        builder.HasAlternateKey(row => new { row.TenantId, row.Id }).HasName("ak_procedure_versions_tenant_id_id");
        builder.Property(row => row.Title).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Description).HasMaxLength(Lengths.Description);
        builder.Property(row => row.Definition).HasColumnType("jsonb");
        builder.HasIndex(row => new { row.TenantId, row.ProcedureId, row.Number }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Procedure>().WithMany().HasForeignKey(row => new { row.TenantId, row.ProcedureId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProcedureFileConfiguration : IEntityTypeConfiguration<ProcedureFile>
{
    public void Configure(EntityTypeBuilder<ProcedureFile> builder)
    {
        builder.ToTable("procedure_files", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.ProcedureId, row.FileId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Procedure>().WithMany().HasForeignKey(row => new { row.TenantId, row.ProcedureId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.FileId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PublishedProcedureFileConfiguration : IEntityTypeConfiguration<PublishedProcedureFile>
{
    public void Configure(EntityTypeBuilder<PublishedProcedureFile> builder)
    {
        builder.ToTable("procedure_version_files", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.VersionId, row.FileId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PublishedProcedure>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.ProcedureId, row.VersionId })
            .HasPrincipalKey(row => new { row.TenantId, row.ProcedureId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        // The file belongs to the same procedure as the version.
        builder.HasOne<ProcedureFile>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.ProcedureId, row.FileId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TimeEntryConfiguration : IEntityTypeConfiguration<TimeEntry>
{
    public void Configure(EntityTypeBuilder<TimeEntry> builder)
    {
        builder.ToTable("time_entries", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_time_entries_end",
                "(ended_at IS NULL) = (minutes IS NULL) AND ended_at >= started_at");
            table.HasCheckConstraint("ck_time_entries_manual",
                "kind <> 'Manual' OR (minutes IS NOT NULL AND minutes BETWEEN 1 AND 1440)");
        });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Activity).HasConversion<string>().HasMaxLength(Lengths.Code)
            .HasDefaultValue(TimeActivity.Work);
        builder.Property(row => row.Note).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.UserId }).IsUnique().HasFilter("ended_at IS NULL");
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WorkOrderCommentConfiguration : IEntityTypeConfiguration<WorkOrderComment>
{
    public void Configure(EntityTypeBuilder<WorkOrderComment> builder)
    {
        builder.ToTable("work_order_comments", Schemas.Organization);
        builder.Property(row => row.Text).HasMaxLength(Lengths.Comment);
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId, row.CreatedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RecurrenceConfiguration : IEntityTypeConfiguration<Recurrence>
{
    public void Configure(EntityTypeBuilder<Recurrence> builder)
    {
        builder.ToTable("work_order_recurrences", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_work_order_recurrences_every", "every BETWEEN 1 AND 365");
            table.HasCheckConstraint("ck_work_order_recurrences_minute",
                "(mode = 'Calendar') = (local_minute IS NOT NULL) AND local_minute BETWEEN 0 AND 1439");
            table.HasCheckConstraint("ck_work_order_recurrences_next", "(next_on IS NULL) = (next_at IS NULL)");
            table.HasCheckConstraint("ck_work_order_recurrences_end",
                "(ended_at IS NULL) = (outcome IS NULL) AND (ended_at IS NULL OR next_at IS NULL)");
        });
        builder.Property(row => row.Mode).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Unit).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Outcome).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasIndex(row => new { row.TenantId, row.SourceId, row.Number }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.SourceId }).IsUnique().HasFilter("ended_at IS NULL");
        builder.HasIndex(row => new { row.TenantId, row.LatestId });
        builder.HasIndex(row => row.NextAt).HasFilter("next_at IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.SourceId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.LatestId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MaintenancePlanConfiguration : IEntityTypeConfiguration<MaintenancePlan>
{
    public void Configure(EntityTypeBuilder<MaintenancePlan> builder)
    {
        builder.ToTable("maintenance_plans", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_maintenance_plans_suspension",
            "(suspended_at IS NULL OR next_at IS NULL) AND (suspended_by IS NULL) = (suspension_reason IS NULL) "
            + "AND (suspended_at IS NOT NULL OR suspended_by IS NULL)"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.SuspensionReason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.NextAt).HasFilter("next_at IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MaintenancePlanRevisionConfiguration : IEntityTypeConfiguration<MaintenancePlanRevision>
{
    public void Configure(EntityTypeBuilder<MaintenancePlanRevision> builder)
    {
        builder.ToTable("maintenance_plan_revisions", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_maintenance_plan_revisions_every", "every BETWEEN 1 AND 365");
            table.HasCheckConstraint("ck_maintenance_plan_revisions_minute", "local_minute BETWEEN 0 AND 1439");
            table.HasCheckConstraint("ck_maintenance_plan_revisions_estimate", "estimate_minutes BETWEEN 1 AND 10080");
            table.HasCheckConstraint("ck_maintenance_plan_revisions_warning", "warning_days BETWEEN 0 AND 90");
            table.HasCheckConstraint("ck_maintenance_plan_revisions_queue", "team_id IS NULL OR department_id IS NULL");
            table.HasCheckConstraint("ck_maintenance_plan_revisions_maintainer",
                "COALESCE(assignee_id, team_id, department_id) IS NOT NULL");
            table.HasCheckConstraint("ck_maintenance_plan_revisions_published",
                "(published_at IS NULL) = (published_by IS NULL)");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.PlanId, row.Id });
        builder.Property(row => row.Title).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Description).HasMaxLength(Lengths.Description);
        builder.Property(row => row.Priority).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Unit).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.TimeZone).HasMaxLength(Lengths.TimeZone);
        builder.PrimitiveCollection(row => row.Months);
        builder.PrimitiveCollection(row => row.SkippedDays);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.PlanId, row.Number }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.PlanId }).IsUnique().HasFilter("published_at IS NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MaintenancePlan>().WithMany().HasForeignKey(row => new { row.TenantId, row.PlanId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkType>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkTypeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RequestCategory>().WithMany().HasForeignKey(row => new { row.TenantId, row.CategoryId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssigneeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Team>().WithMany().HasForeignKey(row => new { row.TenantId, row.TeamId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(row => new { row.TenantId, row.DepartmentId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Procedure>().WithMany().HasForeignKey(row => new { row.TenantId, row.ProcedureId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MaintenanceOccurrenceConfiguration : IEntityTypeConfiguration<MaintenanceOccurrence>
{
    public void Configure(EntityTypeBuilder<MaintenanceOccurrence> builder)
    {
        builder.ToTable("maintenance_occurrences", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_maintenance_occurrences_work", "(state = 'Made') = (work_order_id IS NOT NULL)"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);

        // One record for each period, so that two workers can never make its work twice.
        builder.HasIndex(row => new { row.TenantId, row.PlanId, row.PeriodOn }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.DueAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MaintenancePlan>().WithMany().HasForeignKey(row => new { row.TenantId, row.PlanId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MaintenancePlanRevision>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.PlanId, row.RevisionId })
            .HasPrincipalKey(row => new { row.TenantId, row.PlanId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MaintenanceMoveConfiguration : IEntityTypeConfiguration<MaintenanceMove>
{
    public void Configure(EntityTypeBuilder<MaintenanceMove> builder)
    {
        builder.ToTable("maintenance_moves", Schemas.Organization);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.OccurrenceId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MaintenanceOccurrence>().WithMany().HasForeignKey(row => new { row.TenantId, row.OccurrenceId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_notifications_subject",
            "num_nonnulls(work_order_id, file_id, finding_id, leave_request_id, round_id, control_plan_id, certificate_id, "
            + "proposal_id, vendor_id, conversation_id, patrol_round_id, incident_id, "
            + "environment_obligation_id) = 1 "
            + "AND (kind LIKE 'Environment%') = (environment_obligation_id IS NOT NULL) "
            + "AND (kind IN ('FileRefused', 'FileUncheckable')) = (file_id IS NOT NULL) "
            + "AND (kind LIKE 'Finding%') = (finding_id IS NOT NULL) "
            + "AND (kind LIKE 'Leave%') = (leave_request_id IS NOT NULL) "
            + "AND (kind LIKE 'Cleaning%') = (round_id IS NOT NULL) "
            + "AND (kind LIKE 'Message%') = (conversation_id IS NOT NULL) "
            + "AND (kind LIKE 'Patrol%') = (patrol_round_id IS NOT NULL) "
            + "AND (kind LIKE 'Incident%') = (incident_id IS NOT NULL) "
            + "AND (kind = 'ControlDue') = (control_plan_id IS NOT NULL) "
            + "AND (kind = 'CertificateEnding') = (certificate_id IS NOT NULL) "
            + "AND (kind = 'StockLow') = (proposal_id IS NOT NULL) "
            + "AND (kind IN ('VendorDocumentEnding', 'VendorContractEnding')) = (vendor_id IS NOT NULL)"));
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.EventKey).HasMaxLength(Lengths.Key);
        builder.HasIndex(row => new { row.TenantId, row.EventKey, row.UserId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.UserId, row.CreatedAt });
        builder.HasOne<Conversation>().WithMany().HasForeignKey(row => new { row.TenantId, row.ConversationId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Finding>().WithMany().HasForeignKey(row => new { row.TenantId, row.FindingId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<LeaveRequest>().WithMany().HasForeignKey(row => new { row.TenantId, row.LeaveRequestId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            // Whoever clears the data of a person cannot reach the notifications of other people.
            .IsRequired(false).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<CleaningRound>().WithMany().HasForeignKey(row => new { row.TenantId, row.RoundId })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PatrolRound>().WithMany().HasForeignKey(row => new { row.TenantId, row.PatrolRoundId })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SecurityIncident>().WithMany().HasForeignKey(row => new { row.TenantId, row.IncidentId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ControlPlan>().WithMany().HasForeignKey(row => new { row.TenantId, row.ControlPlanId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Certificate>().WithMany().HasForeignKey(row => new { row.TenantId, row.CertificateId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockProposal>().WithMany().HasForeignKey(row => new { row.TenantId, row.ProposalId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Vendor>().WithMany().HasForeignKey(row => new { row.TenantId, row.VendorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EnvironmentObligation>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.EnvironmentObligationId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> builder)
    {
        builder.ToTable("notification_preferences", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.UserId });
        builder.Property(row => row.Stock).HasDefaultValue(true);

        // Everything is on until the person changes it, also in the rows from before these choices.
        builder.Property(row => row.Messages).HasConversion<string>().HasMaxLength(Lengths.Code)
            .HasDefaultValue(MessageChoice.All);
        builder.Property(row => row.EmailComments).HasDefaultValue(true);
        builder.Property(row => row.EmailMentions).HasDefaultValue(true);
        builder.Property(row => row.EmailOverdue).HasDefaultValue(true);
        builder.Property(row => row.EmailStatus).HasDefaultValue(true);
        builder.Property(row => row.EmailMessages).HasDefaultValue(true);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UserPreferenceConfiguration : IEntityTypeConfiguration<UserPreference>
{
    public void Configure(EntityTypeBuilder<UserPreference> builder)
    {
        builder.ToTable("user_preferences", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.UserId });
        builder.Property(row => row.DateFormat).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.WeekStart).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SavedFilterConfiguration : IEntityTypeConfiguration<SavedFilter>
{
    public void Configure(EntityTypeBuilder<SavedFilter> builder)
    {
        builder.ToTable("saved_filters", Schemas.Organization);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Filter).IsJson();
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.UserId, row.Name }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WorkOrderConfiguration : IEntityTypeConfiguration<WorkOrder>
{
    public void Configure(EntityTypeBuilder<WorkOrder> builder)
    {
        builder.ToTable("work_orders", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_work_orders_queue", "team_id IS NULL OR department_id IS NULL");
            table.HasCheckConstraint("ck_work_orders_assignee",
                "(status <> 'Assigned' OR assignee_id IS NOT NULL) AND (status <> 'Open' OR assignee_id IS NULL)");
            table.HasCheckConstraint("ck_work_orders_category", "NOT is_request OR category_id IS NOT NULL");
            table.HasCheckConstraint("ck_work_orders_estimate", "estimate_minutes BETWEEN 1 AND 10080");
            table.HasCheckConstraint("ck_work_orders_submission",
                "status <> 'PendingReview' OR (solution IS NOT NULL AND submitted_by IS NOT NULL AND submitted_at IS NOT NULL)");
            table.HasCheckConstraint("ck_work_orders_postponed", "(status = 'Postponed') = (postponed_until IS NOT NULL)");
            table.HasCheckConstraint("ck_work_orders_closed", "(status = 'Closed') = (closed_at IS NOT NULL)");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Status).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Priority).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Title).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Description).HasMaxLength(Lengths.Description);
        builder.Property(row => row.RequesterMessage).HasMaxLength(Lengths.Comment);
        builder.Property(row => row.InternalNote).HasMaxLength(Lengths.Comment);
        builder.Property(row => row.CancelReason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.HoldReason).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.HoldNote).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Solution).HasMaxLength(Lengths.Description);
        builder.Property(row => row.ReviewNote).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Year, row.Sequence }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.Status });
        builder.HasIndex(row => new { row.TenantId, row.TeamId });
        builder.HasIndex(row => row.PostponedUntil).HasFilter("postponed_until IS NOT NULL");
        builder.HasIndex(row => row.RemindAt).HasFilter("remind_at IS NOT NULL AND reminded_at IS NULL");
        builder.HasOne<WorkOrder>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.RecursFromId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(row => new { row.TenantId, row.CreatedBy });
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.LocationId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);

        // Without the facility in the key, so that the work stays where it was when the asset moves. A trigger refuses
        // an asset that stands in another facility when the work is written.
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RequestCategory>().WithMany().HasForeignKey(row => new { row.TenantId, row.CategoryId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClosureCode>().WithMany().HasForeignKey(row => new { row.TenantId, row.ClosureCodeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrderTemplate>().WithMany().HasForeignKey(row => new { row.TenantId, row.TemplateId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PublishedProcedure>().WithMany().HasForeignKey(row => new { row.TenantId, row.ProcedureVersionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FieldRuleVersion>().WithMany().HasForeignKey(row => new { row.TenantId, row.FieldRuleVersionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkType>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkTypeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssigneeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Team>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.TeamId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(row => new { row.TenantId, row.DepartmentId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasSampleMark();
    }
}

internal sealed class WorkOrderCounterConfiguration : IEntityTypeConfiguration<WorkOrderCounter>
{
    public void Configure(EntityTypeBuilder<WorkOrderCounter> builder)
    {
        builder.ToTable("work_order_counters", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.Year });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class EscalationRuleSetConfiguration : IEntityTypeConfiguration<EscalationRuleSet>
{
    public void Configure(EntityTypeBuilder<EscalationRuleSet> builder)
    {
        builder.ToTable("escalation_rule_sets", Schemas.Organization);
        builder.Property(row => row.Levels).IsJsonList();
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId }).IsUnique().AreNullsDistinct(false);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class EscalationConfiguration : IEntityTypeConfiguration<Escalation>
{
    public void Configure(EntityTypeBuilder<Escalation> builder)
    {
        builder.ToTable("escalations", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_escalations_level", "level BETWEEN 1 AND 3");
            table.HasCheckConstraint("ck_escalations_origin",
                "(level IS NULL) = (period_id IS NULL) AND (level IS NULL) = (reason IS NOT NULL) "
                + "AND (level IS NULL) = (actor_user_id IS NOT NULL)");
        });
        builder.PrimitiveCollection(row => row.Recipients).ElementType().HasConversion<string>();
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.PeriodId, row.Level }).IsUnique()
            .HasFilter("level IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId, row.CreatedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SlaPeriod>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.WorkOrderId, row.PeriodId })
            .HasPrincipalKey(row => new { row.TenantId, row.WorkOrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ImportBatchConfiguration : IEntityTypeConfiguration<ImportBatch>
{
    public void Configure(EntityTypeBuilder<ImportBatch> builder)
    {
        builder.ToTable("import_batches", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_import_batches_applied", "(status = 'Applied') = (applied_at IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_import_batches_counts",
                "valid_count >= 0 AND invalid_count >= 0 AND skipped_count >= 0 AND error_count >= invalid_count "
                + "AND row_count = valid_count + invalid_count + skipped_count");
            table.HasCheckConstraint(
                "ck_import_batches_faulty", "status NOT IN ('Ready', 'Applied') OR invalid_count = 0");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Status).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.FileHash).HasMaxLength(Lengths.Hash);
        builder.Property(row => row.MappingHash).HasMaxLength(Lengths.Hash);
        builder.Property(row => row.SourceHash).HasMaxLength(Lengths.Hash);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.Kind, row.FileHash, row.MappingHash })
            .IsUnique().HasFilter("status = 'Applied'").HasDatabaseName("ix_import_batches_applied_content");
        builder.HasIndex(row => row.CreatedAt).HasFilter("status IN ('Ready', 'Blocked')")
            .HasDatabaseName("ix_import_batches_open");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.CreatedByMembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ImportRowConfiguration : IEntityTypeConfiguration<ImportRow>
{
    public void Configure(EntityTypeBuilder<ImportRow> builder)
    {
        builder.ToTable("import_rows", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_import_rows_created", "created_id IS NULL OR status = 'New'"));
        builder.HasKey(row => new { row.TenantId, row.BatchId, row.Position });
        builder.Property(row => row.Status).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Data).IsJsonList();
        builder.Property(row => row.Issues).IsJsonList();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ImportBatch>().WithMany().HasForeignKey(row => new { row.TenantId, row.BatchId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal static class JsonColumns
{
    /// <summary>With names, so that a new value of an enumeration never changes the meaning of a stored one.</summary>
    private static readonly JsonSerializerOptions Names = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static PropertyBuilder<List<T>> IsJsonList<T>(this PropertyBuilder<List<T>> property) =>
        property.HasColumnType("jsonb").HasConversion(
            rows => JsonSerializer.Serialize(rows, Names),
            text => JsonSerializer.Deserialize<List<T>>(text, Names)!,
            new ValueComparer<List<T>>(
                (left, right) => JsonSerializer.Serialize(left, Names) == JsonSerializer.Serialize(right, Names),
                rows => JsonSerializer.Serialize(rows, Names).GetHashCode(StringComparison.Ordinal),
                rows => rows.ToList()));

    /// <summary>For a record that is replaced and never changed.</summary>
    public static PropertyBuilder<T> IsJson<T>(this PropertyBuilder<T> property) where T : class? =>
        property.HasColumnType("jsonb").HasConversion(
            row => JsonSerializer.Serialize(row, Names), text => JsonSerializer.Deserialize<T>(text, Names)!);
}

internal sealed class TrialConfiguration : IEntityTypeConfiguration<TrialPeriod>, IEntityTypeConfiguration<SampleSet>
{
    public void Configure(EntityTypeBuilder<TrialPeriod> builder)
    {
        builder.ToTable("trial_periods", Schemas.Identity, table =>
            table.HasCheckConstraint("ck_trial_periods_end", "ends_at > started_at AND data_kept_until >= ends_at"));

        // One trial for each organization, also when two requests arrive together.
        builder.HasIndex(row => row.TenantId).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<SampleSet> builder)
    {
        builder.ToTable("sample_sets", Schemas.Identity);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.HasIndex(row => row.TenantId).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal static class SampleMarks
{
    /// <summary>Real records have no mark, so the index holds the samples only.</summary>
    public static void HasSampleMark<T>(this EntityTypeBuilder<T> builder)
        where T : class, ITenantOwned, ISampleMarked
    {
        builder.HasIndex(row => new { row.TenantId, row.SampleSetId }).HasFilter("sample_set_id IS NOT NULL");
        builder.HasOne<SampleSet>().WithMany().HasForeignKey(row => new { row.TenantId, row.SampleSetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}
