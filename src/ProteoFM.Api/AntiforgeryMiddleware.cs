using Microsoft.AspNetCore.Antiforgery;

namespace ProteoFM.Api;

/// <summary>Requires an antiforgery token on every write, whatever its content type.</summary>
internal sealed class AntiforgeryMiddleware(RequestDelegate next, IAntiforgery antiforgery)
{
    public async Task InvokeAsync(HttpContext http)
    {
        // Safe methods always pass this check.
        if (await antiforgery.IsRequestValidAsync(http))
        {
            await next(http);
            return;
        }

        await ApiProblem.Create(StatusCodes.Status400BadRequest, "antiforgery.invalid").ExecuteAsync(http);
    }
}
