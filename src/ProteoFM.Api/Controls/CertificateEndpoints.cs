using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Controls;

/// <summary>The certificates of the assets with all their versions. The files come in through the file endpoints.</summary>
internal static class CertificateEndpoints
{
    public static void MapCertificates(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/certificates");
        group.MapGet("", ListAsync).WithName("ListCertificates");
        group.MapPost("", CreateAsync).WithName("CreateCertificate");
        group.MapGet("/expiring", ListExpiringAsync).WithName("ListExpiringCertificates");
        group.MapGet("/{id:guid}", ReadAsync).WithName("GetCertificate");
        group.MapPost("/{id:guid}/renew", RenewAsync).WithName("RenewCertificate");
    }

    private static async Task<Ok<Page<CertificateItem>>> ListAsync(
        HttpContext http, CertificateReader certificates, CancellationToken cancellationToken, Guid? facilityId = null,
        Guid? assetId = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await certificates.ListAsync(
            http.GetSession(), facilityId, assetId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<Page<CertificateItem>>> ListExpiringAsync(
        HttpContext http, CertificateReader certificates, CancellationToken cancellationToken,
        int days = CertificateReader.UsualDays, Guid? facilityId = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await certificates.ListExpiringAsync(
            http.GetSession(), days, facilityId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<CertificateItem>> CreateAsync(
        NewCertificate request, HttpContext http, CertificateService certificates, CancellationToken cancellationToken)
    {
        var created = await certificates.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateCertificate", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<CertificateItem>> ReadAsync(
        Guid id, HttpContext http, CertificateReader certificates, CancellationToken cancellationToken) =>
        TypedResults.Ok(await certificates.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<CertificateItem>> RenewAsync(
        Guid id, CertificateRenewal request, HttpContext http, CertificateService certificates,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await certificates.RenewAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"RenewCertificate:{id}", request),
            $"{Collection(http)}/{id}", cancellationToken));

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/certificates";
}
