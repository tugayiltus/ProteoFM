using Microsoft.AspNetCore.Authorization;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Api.Vendors;

/// <summary>
/// Refuses a person of a vendor everywhere but in the vendor portal and the own account (ADR-0063). An endpoint is closed
/// unless it says otherwise, so a new one is closed without anybody thinking of it.
/// </summary>
internal sealed class VendorGuard(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext http)
    {
        var endpoint = http.GetEndpoint();
        return endpoint is null || http.Features.Get<ActiveSession>() is not { VendorId: not null }
            || endpoint.Metadata.GetMetadata<OpenForVendors>() is not null
            || endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
            ? next(http)
            : ApiProblem.Create(StatusCodes.Status403Forbidden, "auth.forbidden").ExecuteAsync(http);
    }
}

internal sealed class OpenForVendors;

internal static class VendorGuardExtensions
{
    /// <summary>
    /// For the vendor portal, and for steps that touch only the account of the person. The test of all endpoints names each
    /// of them.
    /// </summary>
    public static TBuilder OpenForVendors<TBuilder>(this TBuilder endpoint) where TBuilder : IEndpointConventionBuilder =>
        endpoint.WithMetadata(new OpenForVendors());
}
