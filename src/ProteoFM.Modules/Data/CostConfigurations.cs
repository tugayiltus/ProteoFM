using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Purchasing;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Data;

internal sealed class RateVersionConfiguration : IEntityTypeConfiguration<RateVersion>
{
    public void Configure(EntityTypeBuilder<RateVersion> builder)
    {
        builder.ToTable("cost_rates", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_cost_rates_owner", "num_nonnulls(membership_id, skill_id, facility_id) = 1");
            table.HasCheckConstraint("ck_cost_rates_amount", "hourly_rate > 0");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.HourlyRate).IsPrice();
        builder.Property(row => row.Currency).HasMaxLength(StockRules.CurrencyLength);
        builder.HasIndex(row => new { row.TenantId, row.StartsOn });
        builder.BelongsToFacility(row => new { row.TenantId, row.FacilityId });
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Skill>().WithMany().HasForeignKey(row => new { row.TenantId, row.SkillId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CostEntryConfiguration : IEntityTypeConfiguration<CostEntry>
{
    public void Configure(EntityTypeBuilder<CostEntry> builder)
    {
        builder.ToTable("cost_entries", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_cost_entries_source",
                "(kind = 'Labour') = (time_entry_id IS NOT NULL) AND (kind = 'Labour') = (rate_id IS NOT NULL) "
                + "AND (kind <> 'Labour' OR minutes IS NOT NULL) AND (kind = 'Part') = (movement_id IS NOT NULL) "
                + "AND (kind = 'Part') = (part_id IS NOT NULL) AND (kind IN ('OutsideService', 'Other')) = (entered_by IS NOT NULL) "
                + "AND (entered_by IS NOT NULL) = (description IS NOT NULL) "
                + "AND (kind NOT IN ('Labour', 'Part') OR work_order_id IS NOT NULL) "
                + "AND (vendor_id IS NULL OR kind = 'OutsideService') "
                + "AND (vendor_job_id IS NULL OR (vendor_id IS NOT NULL AND work_order_id IS NOT NULL)) "
                + "AND (minutes IS NULL OR kind = 'Labour' OR (vendor_job_id IS NOT NULL AND unit_price IS NOT NULL)) "
                + "AND (reverses_id IS NULL OR entered_by IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_cost_entries_amount",
                "CASE WHEN kind = 'Labour' THEN amount >= 0 WHEN kind = 'Part' THEN (amount < 0) = (quantity < 0) "
                + "WHEN reverses_id IS NULL THEN amount > 0 ELSE amount < 0 END");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Amount).IsMoney();
        builder.Property(row => row.Currency).HasMaxLength(StockRules.CurrencyLength);
        builder.Property(row => row.Quantity).IsQuantity();
        builder.Property(row => row.UnitPrice).IsCost();
        builder.Property(row => row.Description).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.TimeEntryId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.MovementId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.ReversesId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.CostOn });
        builder.HasIndex(row => new { row.TenantId, row.AssetId, row.CostOn });
        builder.BelongsToFacility(row => new { row.TenantId, row.FacilityId });
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // An asset can move later, and its cost stays. So a trigger checks the site while the line is written.
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(row => new { row.TenantId, row.DepartmentId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TimeEntry>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId, row.TimeEntryId })
            .HasPrincipalKey(row => new { row.TenantId, row.WorkOrderId, row.Id }).IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RateVersion>().WithMany().HasForeignKey(row => new { row.TenantId, row.RateId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockMovement>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.PartId, row.MovementId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.PartId, row.Id }).IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Vendor>().WithMany().HasForeignKey(row => new { row.TenantId, row.VendorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<VendorJob>().WithMany().HasForeignKey(row => new { row.TenantId, row.VendorId, row.VendorJobId })
            .HasPrincipalKey(row => new { row.TenantId, row.VendorId, row.Id }).IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CostEntry>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ReversesId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class BudgetConfiguration : IEntityTypeConfiguration<Budget>
{
    public void Configure(EntityTypeBuilder<Budget> builder)
    {
        builder.ToTable("budgets", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_budgets_period", "starts_on <= ends_on"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Currency).HasMaxLength(StockRules.CurrencyLength);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.DepartmentId, row.Currency, row.StartsOn }).IsUnique();
        builder.BelongsToFacility(row => new { row.TenantId, row.FacilityId });
        builder.HasOne<Department>().WithMany().HasForeignKey(row => new { row.TenantId, row.DepartmentId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class BudgetVersionConfiguration : IEntityTypeConfiguration<BudgetVersion>
{
    public void Configure(EntityTypeBuilder<BudgetVersion> builder)
    {
        builder.ToTable("budget_versions", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_budget_versions_amount", "amount > 0");
            table.HasCheckConstraint("ck_budget_versions_reason", "number = 1 OR reason IS NOT NULL");
        });
        builder.HasKey(row => new { row.TenantId, row.BudgetId, row.Number });
        builder.Property(row => row.Amount).IsMoney();
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.BelongsToTenant();
        builder.HasOne<Budget>().WithMany().HasForeignKey(row => new { row.TenantId, row.BudgetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AnnualBudgetConfiguration : IEntityTypeConfiguration<AnnualBudget>
{
    public void Configure(EntityTypeBuilder<AnnualBudget> builder)
    {
        builder.ToTable("annual_budgets", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Currency).HasMaxLength(StockRules.CurrencyLength);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Year, row.Currency });
        builder.BelongsToTenant();
    }
}

internal sealed class AnnualBudgetVersionConfiguration : IEntityTypeConfiguration<AnnualBudgetVersion>
{
    public void Configure(EntityTypeBuilder<AnnualBudgetVersion> builder)
    {
        builder.ToTable("annual_budget_versions", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_annual_budget_versions_reason", "number = 1 OR reason IS NOT NULL");
            table.HasCheckConstraint(
                "ck_annual_budget_versions_state",
                "(state = 'Draft') = (approved_at IS NULL) AND (approved_at IS NULL) = (approved_by IS NULL) "
                + "AND (state = 'Replaced') = (replaced_at IS NOT NULL)");
        });
        builder.HasKey(row => new { row.TenantId, row.BudgetId, row.Number });
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.BudgetId, row.State }).IsUnique().HasFilter("state <> 'Replaced'");
        builder.BelongsToTenant();
        builder.HasOne<AnnualBudget>().WithMany().HasForeignKey(row => new { row.TenantId, row.BudgetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AnnualBudgetLineConfiguration : IEntityTypeConfiguration<AnnualBudgetLine>
{
    public void Configure(EntityTypeBuilder<AnnualBudgetLine> builder)
    {
        builder.ToTable("annual_budget_lines", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_annual_budget_lines_month", "month BETWEEN 1 AND 12");
            table.HasCheckConstraint("ck_annual_budget_lines_amount", "amount > 0");
        });
        builder.HasKey(row => new { row.TenantId, row.BudgetId, row.VersionNumber, row.FacilityId, row.Kind, row.Month });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Amount).IsMoney();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId });
        builder.BelongsToFacility(row => new { row.TenantId, row.FacilityId });
        builder.HasOne<AnnualBudgetVersion>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.BudgetId, row.VersionNumber })
            .HasPrincipalKey(row => new { row.TenantId, row.BudgetId, row.Number }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AssetEventConfiguration : IEntityTypeConfiguration<AssetEvent>
{
    public void Configure(EntityTypeBuilder<AssetEvent> builder)
    {
        builder.ToTable("asset_events", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_asset_events_period", "ends_on >= occurred_on");
            table.HasCheckConstraint("ck_asset_events_amount", "(amount IS NULL) = (currency IS NULL) AND amount >= 0");
            table.HasCheckConstraint("ck_asset_events_transfer", "(kind = 'Transfer') = (transfer_id IS NOT NULL)");
        });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Amount).HasPrecision(PurchasingKeys.MoneyDigits, PurchaseMoney.Places);
        builder.Property(row => row.Currency).HasMaxLength(StockRules.CurrencyLength);
        builder.Property(row => row.Reference).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Note).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.AssetId, row.OccurredOn });
        builder.BelongsToFacility(row => new { row.TenantId, row.FacilityId });

        // An asset can move later, and its history keeps the old site. So a trigger checks the site while the row is written.
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Vendor>().WithMany().HasForeignKey(row => new { row.TenantId, row.VendorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AssetTransfer>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId, row.TransferId })
            .HasPrincipalKey(row => new { row.TenantId, row.AssetId, row.Id }).IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AssetTransferConfiguration : IEntityTypeConfiguration<AssetTransfer>
{
    public void Configure(EntityTypeBuilder<AssetTransfer> builder)
    {
        builder.ToTable("asset_transfers", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_asset_transfers_sites", "from_facility_id <> to_facility_id");
            table.HasCheckConstraint(
                "ck_asset_transfers_accepted",
                "(from_accepted_by IS NULL) = (from_accepted_at IS NULL) AND (to_accepted_by IS NULL) = (to_accepted_at IS NULL) "
                + "AND from_accepted_by <> to_accepted_by AND (status <> 'Completed' "
                + "OR (from_accepted_by IS NOT NULL AND to_accepted_by IS NOT NULL))");
            table.HasCheckConstraint(
                "ck_asset_transfers_closed",
                "(status = 'Requested') = (closed_at IS NULL) AND (closed_at IS NULL) = (closed_by IS NULL) "
                + "AND (status NOT IN ('Refused', 'Cancelled') OR close_reason IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_asset_transfers_serial",
                "(serial_choice IS NOT DISTINCT FROM 'Replace') = (new_serial_number IS NOT NULL)");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.AssetId, row.Id });
        builder.Property(row => row.Status).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.SerialChoice).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.NewSerialNumber).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.CloseReason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.AssetId }).IsUnique().HasDatabaseName("ux_asset_transfers_open")
            .HasFilter("closed_at IS NULL");
        builder.BelongsToFacility(row => new { row.TenantId, row.FromFacilityId });
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.ToFacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.ToFacilityId, row.ToLocationId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
