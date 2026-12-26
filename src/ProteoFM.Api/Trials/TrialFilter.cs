using ProteoFM.Api.Auth;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Api.Trials;

/// <summary>
/// Refuses changes in an organization whose trial is over, when the operator chose that people then only read
/// (ADR-0039). A new endpoint is refused as well, unless it says that it stays open.
/// </summary>
internal sealed class TrialFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        return HttpMethods.IsGet(http.Request.Method)
            || http.GetEndpoint()?.Metadata.GetMetadata<AllowedAfterTrial>() is not null
            || await http.RequestServices.GetRequiredService<TrialService>()
                .MayWriteAsync(http.GetSession(), http.RequestAborted)
            ? await next(context)
            : ApiProblem.Create(StatusCodes.Status403Forbidden, "trial.ended");
    }
}

internal sealed class AllowedAfterTrial;

internal static class TrialFilterExtensions
{
    /// <summary>For steps that take away access, protect a person or clean up. They add nothing to the organization.</summary>
    public static RouteHandlerBuilder AllowAfterTrial(this RouteHandlerBuilder endpoint) =>
        endpoint.WithMetadata(new AllowedAfterTrial());
}
