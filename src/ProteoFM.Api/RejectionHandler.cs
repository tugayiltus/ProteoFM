using Microsoft.AspNetCore.Diagnostics;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api;

/// <summary>Turns a refused request into problem details.</summary>
internal sealed class RejectionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not RejectedException rejection)
        {
            return false;
        }

        if (rejection.Location is { } location)
        {
            httpContext.Response.Headers.Location = location;
        }

        var extensions = new Dictionary<string, object?> { [ApiProblem.CodeKey] = rejection.Code };
        if (rejection.Errors is { } errors)
        {
            extensions["errors"] = errors;
        }

        await TypedResults.Problem(
            statusCode: rejection.Kind switch
            {
                RejectionKind.Conflict => StatusCodes.Status409Conflict,
                RejectionKind.Mismatch => StatusCodes.Status422UnprocessableEntity,
                RejectionKind.Forbidden => StatusCodes.Status403Forbidden,
                RejectionKind.NotFound => StatusCodes.Status404NotFound,
                RejectionKind.TooLarge => StatusCodes.Status413PayloadTooLarge,
                RejectionKind.Unavailable => StatusCodes.Status503ServiceUnavailable,
                _ => StatusCodes.Status400BadRequest,
            },
            extensions: extensions).ExecuteAsync(httpContext);
        return true;
    }
}
