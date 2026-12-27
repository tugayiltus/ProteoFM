using System.Net.Mail;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Vendors;

/// <param name="FacilityIds">The sites where the vendor works. At least one.</param>
/// <param name="CategoryIds">The services. Empty when the vendor is not limited to some.</param>
/// <param name="PartIds">The parts that the vendor delivers.</param>
/// <param name="AssetIds">The assets that the vendor looks after. They stand at one of the sites.</param>
public sealed record VendorValues(
    [property: JsonRequired] VendorKind Kind, [property: JsonRequired] string Name, string? ExternalCode,
    string? ServiceArea, string? Website, string? Address, string? ContactName, string? ContactEmail,
    string? ContactPhone, [property: JsonRequired] IReadOnlyList<Guid> FacilityIds,
    [property: JsonRequired] IReadOnlyList<Guid> CategoryIds, [property: JsonRequired] IReadOnlyList<Guid> PartIds,
    [property: JsonRequired] IReadOnlyList<Guid> AssetIds);

public sealed record VendorChange(
    [property: JsonRequired] VendorValues Values, [property: JsonRequired] int Version);

public sealed record VendorVersion([property: JsonRequired] int Version);

/// <param name="NextDocumentEnd">The first day on which a valid document ends.</param>
/// <param name="ContractEndsOn">The last day of the contract that ends last.</param>
public sealed record VendorItem(
    Guid Id, VendorKind Kind, string Name, string? ExternalCode, bool IsActive, DateOnly? NextDocumentEnd,
    DateOnly? ContractEndsOn, int Version);

/// <param name="Sites">The sites that this person may see. The vendor can have others.</param>
/// <param name="CanEdit">True for somebody who may change vendors at all sites of this one.</param>
public sealed record VendorDetails(
    Guid Id, VendorKind Kind, string Name, string? ExternalCode, string? ServiceArea, string? Website, string? Address,
    string? ContactName, string? ContactEmail, string? ContactPhone, bool IsActive,
    IReadOnlyList<NamedReference> Sites, IReadOnlyList<NamedReference> Categories, IReadOnlyList<NamedReference> Parts,
    IReadOnlyList<NamedReference> Assets, bool CanEdit, int Version);

/// <summary>Keeps the outside companies of an organization, with their sites, services, parts and assets.</summary>
public sealed class VendorService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const string CodeTaken = "vendor.code_taken";
    private const int MostLinks = 500;

    public Task<Page<VendorItem>> ListAsync(
        ActiveSession active, string? search, bool? isActive, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewVendors, async (scope, token) =>
        {
            var rows = context.VendorsIn(scope).AsNoTracking().Where(row => isActive == null || row.IsActive == isActive);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = SearchPattern.Containing(search);
                rows = rows.Where(row =>
                    EF.Functions.ILike(row.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
                    || EF.Functions.ILike(
                        row.ExternalCode!.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
            }

            var today = await context.TodayAsync(clock, token);
            var found = await rows.OrderByText(row => row.Name, active.Language).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size)
                .Select(row => new VendorItem(
                    row.Id, row.Kind, row.Name, row.ExternalCode, row.IsActive,
                    context.VendorDocuments.Where(paper => paper.VendorId == row.Id && paper.WithdrawnAt == null
                        && paper.ValidUntil >= today).Min(paper => paper.ValidUntil),
                    context.VendorContracts.Where(contract => contract.VendorId == row.Id && contract.EndedAt == null)
                        .Max(contract => (DateOnly?)contract.EndsOn),
                    row.Version))
                .ToListAsync(token);
            return new Page<VendorItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<VendorDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var scope = AccessRules.ScopeOf(grants, Permission.ViewVendors) ?? throw VendorRefusals.Forbidden();
            var vendor = await context.VendorsIn(scope).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw VendorRefusals.NotFound();
            return await DescribeAsync(
                vendor, scope, AccessRules.ScopeOf(grants, Permission.ManageVendors), active.Language, token);
        }, cancellationToken);

    public Task<VendorDetails> CreateAsync(
        ActiveSession active, VendorValues values, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(values);
        Check(values);
        return WriteAsync(active, key, async (scope, token) =>
        {
            await CheckLinksAsync(values, scope, token);
            var row = new Vendor
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Kind = values.Kind,
                Name = values.Name,
                CreatedAt = clock.GetUtcNow(),
            };
            Apply(row, values);
            context.Add(row);
            AddLinks(row, values);
            return await SaveAsync(active, row, "vendor.created", scope, key, collection, token);
        }, cancellationToken);
    }

    public Task<VendorDetails> UpdateAsync(
        ActiveSession active, Guid id, VendorChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(change.Values);
        var values = change.Values;
        Check(values);
        return WriteAsync(active, key, async (scope, token) =>
        {
            var row = await context.LockVendorAsync(scope, id, token);
            VendorRefusals.RequireVersion(row.Version, change.Version);
            await CheckLinksAsync(values, scope, token);
            var facilities = values.FacilityIds.ToArray();
            if (await context.VendorJobs.AnyAsync(
                job => job.VendorId == id && job.ClosedAt == null && !facilities.Contains(job.FacilityId), token))
            {
                throw new RejectedException(RejectionKind.Conflict, "vendor.open_jobs");
            }

            await context.VendorSites.Where(link => link.VendorId == id).ExecuteDeleteAsync(token);
            await context.VendorCategories.Where(link => link.VendorId == id).ExecuteDeleteAsync(token);
            await context.VendorParts.Where(link => link.VendorId == id).ExecuteDeleteAsync(token);
            await context.VendorAssets.Where(link => link.VendorId == id).ExecuteDeleteAsync(token);
            Apply(row, values);
            AddLinks(row, values);
            row.Version++;
            return await SaveAsync(active, row, "vendor.changed", scope, key, collection, token);
        }, cancellationToken);
    }

    /// <summary>A vendor out of use gets no new job, and its people reach nothing from then on.</summary>
    public Task<VendorDetails> SetActiveAsync(
        ActiveSession active, Guid id, bool isActive, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, async (scope, token) =>
        {
            var row = await context.LockVendorAsync(scope, id, token);
            VendorRefusals.RequireVersion(row.Version, version);
            if (row.IsActive != isActive)
            {
                row.IsActive = isActive;
                row.Version++;
            }

            return await SaveAsync(
                active, row, isActive ? "vendor.activated" : "vendor.deactivated", scope, key, collection, token);
        }, cancellationToken);
    }

    /// <summary>
    /// Takes the person out of the record who was the contact and never had an account (ADR-0025). The company, its papers and
    /// its jobs stay.
    /// </summary>
    public Task<bool> ClearContactAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManagePersonalData, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await access.LockAsync(active, Permission.ManagePersonalData, token);
            var row = await context.Vendors.SingleOrDefaultAsync(vendor => vendor.Id == id, token)
                ?? throw VendorRefusals.NotFound();
            VendorRefusals.RequireVersion(row.Version, version);
            row.ContactName = null;
            row.ContactEmail = null;
            row.ContactPhone = null;
            row.Version++;
            events.Audit("vendor.contact_cleared", Vendor.Subject, id, active.UserId);
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return true;
        }, cancellationToken);
    }

    private Task<T> WriteAsync<T>(
        ActiveSession active, WriteKey? key, Func<AccessScope, CancellationToken, Task<T>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageVendors, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            return await change(await access.LockAsync(active, Permission.ManageVendors, token), token);
        }, cancellationToken);

    private async Task<VendorDetails> SaveAsync(
        ActiveSession active, Vendor row, string action, AccessScope scope, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        events.Audit(action, Vendor.Subject, row.Id, active.UserId);
        idempotency.Complete(key, $"{collection}/{row.Id}");
        await context.SaveOrRejectAsync(CodeTaken, cancellationToken);
        return await DescribeAsync(row, scope, scope, active.Language, cancellationToken);
    }

    private async Task<VendorDetails> DescribeAsync(
        Vendor row, AccessScope scope, AccessScope? managed, string language, CancellationToken cancellationToken)
    {
        var facilities = scope.FacilityIds;
        var sites = await context.Facilities
            .Where(site => (facilities == null || facilities.Contains(site.Id))
                && context.VendorSites.Any(link => link.VendorId == row.Id && link.FacilityId == site.Id))
            .OrderByText(site => site.Name, language).ThenBy(site => site.Id)
            .Select(site => new NamedReference(site.Id, site.Name)).ToListAsync(cancellationToken);
        var categories = await context.RequestCategories
            .Where(item => context.VendorCategories.Any(link => link.VendorId == row.Id && link.CategoryId == item.Id))
            .OrderByText(item => item.Name, language).ThenBy(item => item.Id)
            .Select(item => new NamedReference(item.Id, item.Name)).ToListAsync(cancellationToken);
        var parts = await context.Parts
            .Where(item => context.VendorParts.Any(link => link.VendorId == row.Id && link.PartId == item.Id))
            .OrderByText(item => item.Name, language).ThenBy(item => item.Id)
            .Select(item => new NamedReference(item.Id, item.Name)).ToListAsync(cancellationToken);
        var assets = await context.Assets
            .Where(item => (facilities == null || facilities.Contains(item.FacilityId))
                && context.VendorAssets.Any(link => link.VendorId == row.Id && link.AssetId == item.Id))
            .OrderByText(item => item.Name, language).ThenBy(item => item.Id)
            .Select(item => new NamedReference(item.Id, item.Name)).ToListAsync(cancellationToken);
        return new VendorDetails(
            row.Id, row.Kind, row.Name, row.ExternalCode, row.ServiceArea, row.Website, row.Address, row.ContactName,
            row.ContactEmail, row.ContactPhone, row.IsActive, sites, categories, parts, assets,
            managed is not null && await context.ManagesVendorAsync(managed, row.Id, cancellationToken), row.Version);
    }

    private static void Apply(Vendor row, VendorValues values)
    {
        row.Kind = values.Kind;
        row.Name = values.Name.Trim();
        row.ExternalCode = Trim(values.ExternalCode);
        row.ServiceArea = Trim(values.ServiceArea);
        row.Website = Trim(values.Website);
        row.Address = Trim(values.Address);
        row.ContactName = Trim(values.ContactName);
        row.ContactEmail = Trim(values.ContactEmail);
        row.ContactPhone = Trim(values.ContactPhone);
    }

    private static string? Trim(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private void AddLinks(Vendor row, VendorValues values)
    {
        context.AddRange(values.FacilityIds.Select(
            id => new VendorSite { TenantId = row.TenantId, VendorId = row.Id, FacilityId = id }));
        context.AddRange(values.CategoryIds.Select(
            id => new VendorCategory { TenantId = row.TenantId, VendorId = row.Id, CategoryId = id }));
        context.AddRange(values.PartIds.Select(
            id => new VendorPart { TenantId = row.TenantId, VendorId = row.Id, PartId = id }));
        context.AddRange(values.AssetIds.Select(
            id => new VendorAsset { TenantId = row.TenantId, VendorId = row.Id, AssetId = id }));
    }

    private static void Check(VendorValues values)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", values.Name, Lengths.Name);
        errors.CheckOptionalText("externalCode", values.ExternalCode, Lengths.Code);
        errors.CheckOptionalText("serviceArea", values.ServiceArea, Lengths.Reason);
        errors.CheckOptionalText("website", values.Website, Lengths.Reason);
        errors.CheckOptionalText("address", values.Address, Lengths.Reason);
        errors.CheckOptionalText("contactName", values.ContactName, Lengths.Name);
        errors.CheckOptionalText("contactEmail", values.ContactEmail, Lengths.Email);
        errors.CheckOptionalText("contactPhone", values.ContactPhone, Lengths.Phone);
        if (!Enum.IsDefined(values.Kind))
        {
            errors["kind"] = ["not_supported"];
        }

        // The address becomes a link, so nothing but a web page may stand there.
        if (Trim(values.Website) is { } website && !errors.ContainsKey("website")
            && !(Uri.TryCreate(website, UriKind.Absolute, out var page)
                && (page.Scheme == Uri.UriSchemeHttps || page.Scheme == Uri.UriSchemeHttp)))
        {
            errors["website"] = ["not_supported"];
        }

        if (Trim(values.ContactEmail) is { } email && !errors.ContainsKey("contactEmail")
            && !(MailAddress.TryCreate(email, out var parsed) && parsed.Address == email))
        {
            errors["contactEmail"] = ["not_supported"];
        }

        if (values.FacilityIds is not { Count: > 0 })
        {
            errors["facilityIds"] = ["required"];
        }

        foreach (var (field, ids) in new[]
                 {
                     ("facilityIds", values.FacilityIds), ("categoryIds", values.CategoryIds), ("partIds", values.PartIds),
                     ("assetIds", values.AssetIds),
                 })
        {
            if (ids is null)
            {
                errors[field] = ["required"];
            }
            else if (ids.Count > MostLinks || ids.Distinct().Count() != ids.Count)
            {
                errors[field] = ["not_supported"];
            }
        }

        RejectedException.ThrowIfAny(errors);
    }

    private async Task CheckLinksAsync(VendorValues values, AccessScope scope, CancellationToken cancellationToken)
    {
        // A sample goes away as a whole and would not go any more with a vendor on it.
        var facilities = values.FacilityIds.ToArray();
        if (!facilities.All(id => scope.Includes(id))
            || await context.Facilities.CountAsync(
                row => facilities.Contains(row.Id) && row.SampleSetId == null, cancellationToken) != facilities.Length)
        {
            throw FieldChecks.NotSupported("facilityIds");
        }

        var categories = values.CategoryIds.ToArray();
        if (await context.RequestCategories.CountAsync(row => categories.Contains(row.Id), cancellationToken)
            != categories.Length)
        {
            throw FieldChecks.NotSupported("categoryIds");
        }

        var parts = values.PartIds.ToArray();
        if (await context.Parts.CountAsync(row => parts.Contains(row.Id), cancellationToken) != parts.Length)
        {
            throw FieldChecks.NotSupported("partIds");
        }

        var assets = values.AssetIds.ToArray();
        if (await context.Assets.CountAsync(
            row => assets.Contains(row.Id) && facilities.Contains(row.FacilityId) && row.SampleSetId == null,
            cancellationToken) != assets.Length)
        {
            throw FieldChecks.NotSupported("assetIds");
        }
    }
}
