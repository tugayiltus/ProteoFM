using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Controls;

/// <summary>Adds certificates and their next versions. Nothing changes or deletes a version.</summary>
public sealed class CertificateService(
    ProteoDbContext context, OrganizationAccess access, ControlAssets assets, CertificateReader reader,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    public Task<CertificateItem> CreateAsync(
        ActiveSession active, NewCertificate request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", request.Name, Lengths.Name);
        request.Terms.Check(errors);
        RejectedException.ThrowIfAny(errors);
        return access.ExecuteAsync(active, Permission.ManageAssets, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageAssets, token);
            var facilityId = await assets.RequireAsync(scope, request.AssetId, token);
            var certificate = new Certificate
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                AssetId = request.AssetId,
                Name = request.Name.Trim(),
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            certificate.ScheduleNotice(
                request.Terms.ValidUntil, await context.FindZoneAsync(facilityId, token), clock.GetUtcNow());
            context.Add(certificate);
            Add(certificate, number: 1, request.Terms, active.UserId);
            events.Audit("certificate.created", Certificate.Subject, certificate.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{certificate.Id}");
            await context.SaveChangesAsync(token);
            return await reader.DescribeAsync(certificate, token);
        }, cancellationToken);
    }

    public Task<CertificateItem> RenewAsync(
        ActiveSession active, Guid id, CertificateRenewal renewal, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(renewal);
        var errors = new Dictionary<string, string[]>();
        renewal.Terms.Check(errors);
        RejectedException.ThrowIfAny(errors);
        return access.ExecuteAsync(active, Permission.ManageAssets, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageAssets, token);
            await reader.HoldAsync(id, token);
            await reader.FindAsync(scope, id, token);
            var certificate = await context.Certificates.SingleAsync(row => row.Id == id, token);
            if (certificate.Version != renewal.Version)
            {
                throw ControlRefusals.Outdated();
            }

            var newest = await context.CertificateVersions.AsNoTracking().Where(row => row.CertificateId == id)
                .OrderByDescending(row => row.Number).FirstAsync(token);
            if (renewal.Terms.ValidUntil <= newest.ValidUntil)
            {
                errors["validUntil"] = ["certificate.ends_no_later"];
                RejectedException.ThrowIfAny(errors);
            }

            Add(certificate, newest.Number + 1, renewal.Terms, active.UserId);
            var facilityId = await context.Assets.Where(asset => asset.Id == certificate.AssetId)
                .Select(asset => asset.FacilityId).SingleAsync(token);
            certificate.ScheduleNotice(
                renewal.Terms.ValidUntil, await context.FindZoneAsync(facilityId, token), clock.GetUtcNow());
            certificate.Version++;
            events.Audit("certificate.renewed", Certificate.Subject, id, active.UserId);
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await reader.DescribeAsync(certificate, token);
        }, cancellationToken);
    }

    private void Add(Certificate certificate, int number, CertificateTerms terms, Guid userId) =>
        context.Add(new CertificateVersion
        {
            Id = Guid.CreateVersion7(),
            TenantId = certificate.TenantId,
            CertificateId = certificate.Id,
            Number = number,
            DocumentNumber = terms.DocumentNumber.Trim(),
            Issuer = terms.Issuer.Trim(),
            ValidFrom = terms.ValidFrom,
            ValidUntil = terms.ValidUntil,
            CreatedBy = userId,
            CreatedAt = clock.GetUtcNow(),
        });
}
