using ProteoFM.Api.Auth;

namespace ProteoFM.Api;

/// <summary>
/// Refuses an address that names another organization than the session. The session alone decides which
/// organization a request works in.
/// </summary>
internal sealed class OrganizationFilter : IEndpointFilter
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        Guid.TryParse(context.HttpContext.GetRouteValue("orgId")?.ToString(), out var organizationId)
        && organizationId == context.HttpContext.GetSession().TenantId
            ? next(context)
            : ValueTask.FromResult<object?>(ApiProblem.Create(StatusCodes.Status404NotFound, "not_found"));
}
