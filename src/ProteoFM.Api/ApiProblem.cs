using Microsoft.AspNetCore.Http.HttpResults;

namespace ProteoFM.Api;

/// <summary>Problem details with a stable code. The web client translates the code; the title is for logs.</summary>
internal static class ApiProblem
{
    private const string CodeKey = "code";

    public static ProblemHttpResult Create(int status, string code) => TypedResults.Problem(
        statusCode: status, extensions: new Dictionary<string, object?> { [CodeKey] = code });

    /// <summary>Gives responses that the framework creates a code as well.</summary>
    public static void AddDefaultCode(ProblemDetailsContext context) =>
        context.ProblemDetails.Extensions.TryAdd(CodeKey, context.ProblemDetails.Status switch
        {
            StatusCodes.Status400BadRequest => "request.invalid",
            StatusCodes.Status401Unauthorized => "auth.required",
            StatusCodes.Status403Forbidden => "auth.forbidden",
            StatusCodes.Status404NotFound => "not_found",
            StatusCodes.Status429TooManyRequests => "rate_limited",
            >= StatusCodes.Status500InternalServerError => "server.error",
            _ => "request.rejected",
        });
}
