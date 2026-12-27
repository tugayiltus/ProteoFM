using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Trials;
using ProteoFM.Api.Vendors;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.PersonalData;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Profile;

/// <param name="Password">Empty for a person who signs in through an identity provider.</param>
/// <param name="Code">The current code, when the second factor is on.</param>
/// <param name="RecoveryCode">Takes the place of the code.</param>
internal sealed record IdentityConfirmationRequest(string? Password, string? Code, string? RecoveryCode)
{
    public Credentials ToCredentials() => new(Password ?? string.Empty, Code, RecoveryCode);
}

internal sealed record CreatePersonalDataRequest(
    PersonalDataRequestKind? Kind, string? Details, IdentityConfirmationRequest? Confirmation);

/// <summary>Requests about the own data, and the two ways out. Every one of them has its own address.</summary>
internal static class PersonalDataEndpoints
{
    private const string OwnRequests = "/api/v1/profile/data-requests";

    public static void MapPersonalData(this IEndpointRouteBuilder routes, IEndpointRouteBuilder organization)
    {
        var own = routes.MapGroup("/profile");
        own.MapGet("/data-requests", ListOwnAsync).WithName("ListOwnPersonalDataRequests").OpenForVendors();
        own.MapPost("/data-requests", CreateAsync).WithName("CreatePersonalDataRequest").OpenForVendors();
        own.MapPost("/leave", LeaveAsync).WithName("LeaveOrganization").OpenForVendors();
        own.MapPost("/close", CloseAsync).WithName("CloseAccount").OpenForVendors();
        var requests = organization.MapGroup("/personal-data-requests");
        requests.MapGet("", ListAsync).WithName("ListPersonalDataRequests");
        requests.MapPost("/{id:guid}/approve", ApproveAsync).WithName("ApprovePersonalDataRequest").AllowAfterTrial();
        requests.MapPost("/{id:guid}/reject", RejectAsync).WithName("RejectPersonalDataRequest").AllowAfterTrial();
    }

    private static string Collection(HttpContext http) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/personal-data-requests";

    private static async Task<Ok<Page<OwnPersonalDataRequest>>> ListOwnAsync(
        HttpContext http, PersonalDataRequestService requests, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await requests.ListOwnAsync(
            http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<OwnPersonalDataRequest>> CreateAsync(
        CreatePersonalDataRequest request, HttpContext http, PersonalDataRequestService requests,
        CancellationToken cancellationToken)
    {
        // The password stays out of the key: not even its hash is stored.
        var input = new NewPersonalDataRequest(request.Kind, request.Details);
        return TypedResults.Created(OwnRequests, await requests.CreateAsync(
            http.GetSession(), input, request.Confirmation?.ToCredentials(),
            WriteKeys.Read(http.Request, "CreatePersonalDataRequest", input), OwnRequests, cancellationToken));
    }

    private static async Task<NoContent> LeaveAsync(
        IdentityConfirmationRequest request, HttpContext http, AccountExit exit, CancellationToken cancellationToken)
    {
        await exit.LeaveAsync(http.GetSession(), request.ToCredentials(), cancellationToken);
        SessionCookie.Delete(http.Response);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> CloseAsync(
        IdentityConfirmationRequest request, HttpContext http, AccountExit exit, CancellationToken cancellationToken)
    {
        await exit.CloseAsync(http.GetSession(), request.ToCredentials(), cancellationToken);
        SessionCookie.Delete(http.Response);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<Page<PersonalDataRequestItem>>> ListAsync(
        HttpContext http, PersonalDataRequestService requests, CancellationToken cancellationToken,
        PersonalDataRequestStatus? status = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await requests.ListAsync(
            http.GetSession(), status, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<PersonalDataRequestItem>> ApproveAsync(
        Guid id, PersonalDataDecision decision, HttpContext http, PersonalDataRequestService requests,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await requests.ApproveAsync(
            http.GetSession(), id, decision,
            WriteKeys.Read(http.Request, $"ApprovePersonalDataRequest:{id}", decision), Collection(http),
            cancellationToken));

    private static async Task<Ok<PersonalDataRequestItem>> RejectAsync(
        Guid id, PersonalDataDecision decision, HttpContext http, PersonalDataRequestService requests,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await requests.RejectAsync(
            http.GetSession(), id, decision,
            WriteKeys.Read(http.Request, $"RejectPersonalDataRequest:{id}", decision), Collection(http),
            cancellationToken));
}
