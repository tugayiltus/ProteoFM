using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="PartId">An active part. Each one can stand here once.</param>
/// <param name="SpareQuantity">What the person takes along as well.</param>
/// <param name="NeedsSerial">Whether each piece is named by its serial number. Only for parts that are counted whole.</param>
public sealed record TemplatePartChoice(
    [property: JsonRequired] Guid PartId, [property: JsonRequired] decimal Quantity, decimal SpareQuantity = 0,
    bool NeedsSerial = false);

/// <summary>What new work gets from its template. A value that the person may not see is kept when it is left out.</summary>
/// <param name="ExpectedCost">What the work usually costs. It is never counted as a cost.</param>
/// <param name="Currency">Needed with an expected cost, and only then.</param>
/// <param name="DocumentId">A file of the newest published version of the procedure.</param>
/// <param name="VendorId">The company that usually does the work. Nothing is ordered by it.</param>
/// <param name="RequiresParts">Whether the work starts only when its parts are there.</param>
public sealed record TemplateMaterials(
    IReadOnlyList<TemplatePartChoice>? Parts = null, decimal? ExpectedCost = null, string? Currency = null,
    Guid? DocumentId = null, Guid? VendorId = null, bool RequiresParts = false);

/// <param name="IsActive">New work does not get an archived part.</param>
public sealed record TemplatePartItem(
    Guid PartId, string Sku, string Name, PartUnit Unit, decimal Quantity, decimal SpareQuantity, bool NeedsSerial,
    bool IsActive);

/// <param name="Parts">Empty as well when the person may not see stock.</param>
/// <param name="ExpectedCost">Null as well when the person may not see costs.</param>
/// <param name="Vendor">Null as well when the person may not see the vendor.</param>
public sealed record TemplateMaterialItem(
    IReadOnlyList<TemplatePartItem> Parts, decimal? ExpectedCost, string? Currency, NamedReference? Document,
    NamedReference? Vendor, bool RequiresParts);

/// <summary>Checks and stores the parts, the document, the vendor and the expected cost of a template.</summary>
public sealed class TemplateMaterialRules(ProteoDbContext context)
{
    /// <param name="template">The template with the procedure that it has after the change.</param>
    /// <param name="grants">What the writer may see. A hidden value can be neither read nor replaced.</param>
    /// <param name="materials">Null leaves everything as it is, except a document of another procedure.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    internal async Task SetAsync(
        WorkOrderTemplate template, IReadOnlyCollection<AccessGrant> grants, TemplateMaterials? materials,
        CancellationToken cancellationToken)
    {
        var documentId = materials is null ? template.DocumentId : materials.DocumentId;
        if (documentId is not null && !await HasDocumentAsync(template.ProcedureId, documentId.Value, cancellationToken))
        {
            if (materials is not null && documentId != template.DocumentId)
            {
                throw WorkOrderRefusals.WrongTarget("documentId");
            }

            // The procedure or its newest version went on without the document.
            documentId = null;
        }

        template.DocumentId = documentId;
        if (materials is null)
        {
            return;
        }

        SetCost(template, grants, materials);
        await SetVendorAsync(template, grants, materials.VendorId, cancellationToken);
        template.RequiresParts = materials.RequiresParts;
        await SetPartsAsync(template, grants, materials.Parts ?? [], cancellationToken);
    }

    /// <summary>The vendors that the grants show at any site.</summary>
    internal static IQueryable<Vendor> VendorsFor(ProteoDbContext context, IReadOnlyCollection<AccessGrant> grants) =>
        AccessRules.ScopeOf(grants, Permission.ViewVendors) is { } scope
            ? context.VendorsIn(scope)
            : context.Vendors.Where(_ => false);

    private static void SetCost(
        WorkOrderTemplate template, IReadOnlyCollection<AccessGrant> grants, TemplateMaterials materials)
    {
        if (AccessRules.ScopeOf(grants, Permission.ViewStockCosts) is null)
        {
            if (materials.ExpectedCost is not null || materials.Currency is not null)
            {
                throw WorkOrderRefusals.WrongTarget("expectedCost");
            }

            return;
        }

        var errors = new Dictionary<string, string[]>();
        if (materials.ExpectedCost is { } cost)
        {
            errors.CheckAmount("expectedCost", cost, PurchaseMoney.Places);
            errors.CheckCurrency("currency", materials.Currency);
        }
        else if (materials.Currency is not null)
        {
            errors["expectedCost"] = ["required"];
        }

        RejectedException.ThrowIfAny(errors);
        template.ExpectedCost = materials.ExpectedCost;
        template.Currency = materials.Currency;
    }

    private async Task SetVendorAsync(
        WorkOrderTemplate template, IReadOnlyCollection<AccessGrant> grants, Guid? vendorId,
        CancellationToken cancellationToken)
    {
        if (vendorId == template.VendorId)
        {
            return;
        }

        var vendors = VendorsFor(context, grants);
        if (vendorId is null)
        {
            // Somebody who does not see the vendor does not know that there is one to take away.
            if (await vendors.AnyAsync(row => row.Id == template.VendorId, cancellationToken))
            {
                template.VendorId = null;
            }

            return;
        }

        if (!await vendors.AnyAsync(row => row.Id == vendorId && row.IsActive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("vendorId");
        }

        template.VendorId = vendorId;
    }

    private async Task SetPartsAsync(
        WorkOrderTemplate template, IReadOnlyCollection<AccessGrant> grants, IReadOnlyList<TemplatePartChoice> wanted,
        CancellationToken cancellationToken)
    {
        if (AccessRules.ScopeOf(grants, Permission.ViewStock) is null)
        {
            if (wanted.Count > 0)
            {
                throw WorkOrderRefusals.WrongTarget("parts");
            }

            return;
        }

        var stored = await context.TemplateParts.Where(row => row.TemplateId == template.Id)
            .ToDictionaryAsync(row => row.PartId, cancellationToken);
        var ids = wanted.Select(choice => choice.PartId).Distinct().ToList();
        var parts = await context.Parts.Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        if (ids.Count != wanted.Count
            || ids.Any(id => !parts.TryGetValue(id, out var part) || (!part.IsActive && !stored.ContainsKey(id))))
        {
            throw WorkOrderRefusals.WrongTarget("parts");
        }

        foreach (var choice in wanted)
        {
            var unit = parts[choice.PartId].Unit;
            StockRules.RequireQuantity("quantity", choice.Quantity, unit);
            StockRules.RequireQuantity("spareQuantity", choice.SpareQuantity, unit, mayBeZero: true);
            if (choice.NeedsSerial && StockRules.AllowsFractions(unit))
            {
                throw FieldChecks.NotSupported("needsSerial");
            }

            if (stored.Remove(choice.PartId, out var kept))
            {
                kept.Quantity = choice.Quantity;
                kept.SpareQuantity = choice.SpareQuantity;
                kept.NeedsSerial = choice.NeedsSerial;
                continue;
            }

            context.Add(new TemplatePart
            {
                TenantId = template.TenantId,
                TemplateId = template.Id,
                PartId = choice.PartId,
                Quantity = choice.Quantity,
                SpareQuantity = choice.SpareQuantity,
                NeedsSerial = choice.NeedsSerial,
            });
        }

        context.RemoveRange(stored.Values);
    }

    private async Task<bool> HasDocumentAsync(Guid? procedureId, Guid documentId, CancellationToken cancellationToken)
    {
        var newest = await context.PublishedProcedures.Where(row => row.ProcedureId == procedureId)
            .OrderByDescending(row => row.Number).Select(row => (Guid?)row.Id).FirstOrDefaultAsync(cancellationToken);
        return await context.PublishedProcedureFiles.AnyAsync(
            row => row.VersionId == newest && row.FileId == documentId, cancellationToken);
    }
}

/// <summary>Copies what a template says about parts, cost, document and vendor into work.</summary>
internal static class TemplateMaterialCopy
{
    /// <summary>
    /// Adds what the work does not have yet. A need that somebody wrote down stays, and an empty value of the template takes
    /// nothing away. It is a copy: a later change of the template changes no work.
    /// </summary>
    public static async Task CopyMaterialsAsync(
        this ProteoDbContext context, WorkOrder work, Guid? templateId, Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // Work of the sample data is deleted again, so it gets nothing that would hold on to it.
        if (templateId is null || work.SampleSetId is not null)
        {
            return;
        }

        var template = await context.WorkOrderTemplates.Where(row => row.Id == templateId)
            .Select(row => new
            {
                row.ExpectedCost,
                row.Currency,
                row.DocumentId,
                row.RequiresParts,
                VendorId = context.Vendors.Where(vendor => vendor.Id == row.VendorId && vendor.IsActive
                        && context.VendorSites.Any(site =>
                            site.VendorId == vendor.Id && site.FacilityId == work.FacilityId))
                    .Select(vendor => (Guid?)vendor.Id).FirstOrDefault(),
                HasDocument = context.PublishedProcedureFiles.Any(
                    file => file.VersionId == work.ProcedureVersionId && file.FileId == row.DocumentId),
            }).SingleAsync(cancellationToken);
        if (template.ExpectedCost is not null || template.VendorId is not null || template.HasDocument
            || template.RequiresParts)
        {
            var row = await context.WorkMaterials.SingleOrDefaultAsync(
                one => one.WorkOrderId == work.Id, cancellationToken);
            if (row is null)
            {
                row = new WorkMaterials { TenantId = work.TenantId, WorkOrderId = work.Id };
                context.Add(row);
            }

            if (template.ExpectedCost is not null)
            {
                row.ExpectedCost = template.ExpectedCost;
                row.Currency = template.Currency;
            }

            if (template.HasDocument)
            {
                row.ProcedureVersionId = work.ProcedureVersionId;
                row.DocumentId = template.DocumentId;
            }

            row.VendorId = template.VendorId ?? row.VendorId;
            row.RequiresParts |= template.RequiresParts;
        }

        var known = context.PartNeeds.Where(need => need.WorkOrderId == work.Id);
        var parts = await context.TemplateParts.Where(row => row.TemplateId == templateId
                && context.Parts.Any(part => part.Id == row.PartId && part.IsActive)
                && !known.Any(need => need.PartId == row.PartId))
            .AsNoTracking().ToListAsync(cancellationToken);
        context.AddRange(parts.Select(part => new PartNeed
        {
            TenantId = work.TenantId,
            WorkOrderId = work.Id,
            PartId = part.PartId,
            Quantity = part.Quantity,
            SpareQuantity = part.SpareQuantity,
            NeedsSerial = part.NeedsSerial,
            ChangedBy = userId,
            ChangedAt = now,
        }));
    }
}
