using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;

namespace ProteoFM.Api;

/// <summary>
/// One line for each request: route, result and time. It names the route pattern, because the address itself can hold
/// sign-in codes and identifiers. The trace is also in the audit events that the request caused.
/// </summary>
internal sealed partial class RequestLog(RequestDelegate next, ILogger<RequestLog> logger)
{
    private const string UnknownRoute = "(unknown)";

    public async Task InvokeAsync(HttpContext context)
    {
        var start = Stopwatch.GetTimestamp();
        await next(context);
        var status = context.Response.StatusCode;
        var level = status >= StatusCodes.Status500InternalServerError ? LogLevel.Error : LogLevel.Information;
        if (logger.IsEnabled(level))
        {
            // The exception handler takes the endpoint off the request and keeps it with the error.
            var endpoint = context.GetEndpoint() ?? context.Features.Get<IExceptionHandlerFeature>()?.Endpoint;
            var route = (endpoint as RouteEndpoint)?.RoutePattern.RawText ?? UnknownRoute;
            var milliseconds = Math.Round(Stopwatch.GetElapsedTime(start).TotalMilliseconds, 1);
            var trace = Activity.Current?.TraceId.ToString();
            LogRequest(logger, level, context.Request.Method, route, status, milliseconds, trace);
        }
    }

    [LoggerMessage(Message = "{Method} {Route} {Status} {Milliseconds} ms, trace {Trace}")]
    private static partial void LogRequest(
        ILogger logger, LogLevel level, string method, string route, int status, double milliseconds, string? trace);
}
