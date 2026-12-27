using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Automation;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.Automation;

/// <summary>The rules of an organization, and its own names for states.</summary>
internal static class AutomationEndpoints
{
    public static void MapAutomation(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/status-names", ListStatusNamesAsync).WithName("ListStatusNames");
        organization.MapPut("/status-names/{status}", SetStatusNamesAsync).WithName("SetStatusNames");
        var rules = organization.MapGroup("/automation-rules");
        rules.MapGet("", ListAsync).WithName("ListAutomationRules");
        rules.MapPost("", CreateAsync).WithName("CreateAutomationRule");
        rules.MapPost("/simulate", SimulateAsync).WithName("SimulateAutomationRule");
        rules.MapGet("/{id:guid}", ReadAsync).WithName("GetAutomationRule");
        rules.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateAutomationRule");
        rules.MapPost("/{id:guid}/publish", PublishAsync).WithName("PublishAutomationRule");
        rules.MapPost("/{id:guid}/disable", DisableAsync).WithName("DisableAutomationRule");
        rules.MapGet("/{id:guid}/versions", ListVersionsAsync).WithName("ListAutomationVersions");
        rules.MapGet("/{id:guid}/runs", ListRunsAsync).WithName("ListRuleRuns");
    }

    private static string Collection(HttpContext http) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/automation-rules";

    private static async Task<Ok<IReadOnlyList<StatusNames>>> ListStatusNamesAsync(
        HttpContext http, StatusNameService names, CancellationToken cancellationToken) =>
        TypedResults.Ok(await names.ListAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<StatusNames>> SetStatusNamesAsync(
        WorkOrderStatus status, StatusNamesChange change, HttpContext http, StatusNameService names,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await names.SetAsync(
            http.GetSession(), status, change, WriteKeys.Read(http.Request, $"SetStatusNames:{status}", change),
            $"/api/v1/orgs/{http.GetSession().TenantId}/status-names", cancellationToken));

    private static async Task<Ok<IReadOnlyList<AutomationRuleItem>>> ListAsync(
        HttpContext http, AutomationService rules, CancellationToken cancellationToken) =>
        TypedResults.Ok(await rules.ListAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<AutomationRuleItem>> ReadAsync(
        Guid id, HttpContext http, AutomationService rules, CancellationToken cancellationToken) =>
        TypedResults.Ok(await rules.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Created<AutomationRuleItem>> CreateAsync(
        NewAutomationRule request, HttpContext http, AutomationService rules, CancellationToken cancellationToken)
    {
        var collection = Collection(http);
        var created = await rules.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateAutomationRule", request), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Ok<AutomationRuleItem>> UpdateAsync(
        Guid id, AutomationRuleChange change, HttpContext http, AutomationService rules,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await rules.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateAutomationRule:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<Ok<AutomationRuleItem>> PublishAsync(
        Guid id, VersionBody body, HttpContext http, AutomationService rules, CancellationToken cancellationToken) =>
        TypedResults.Ok(await rules.PublishAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"PublishAutomationRule:{id}", body),
            Collection(http), cancellationToken));

    private static async Task<Ok<AutomationRuleItem>> DisableAsync(
        Guid id, VersionBody body, HttpContext http, AutomationService rules, CancellationToken cancellationToken) =>
        TypedResults.Ok(await rules.DisableAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"DisableAutomationRule:{id}", body),
            Collection(http), cancellationToken));

    private static async Task<Ok<RuleTrial>> SimulateAsync(
        RuleTrialRequest request, HttpContext http, AutomationService rules, CancellationToken cancellationToken) =>
        TypedResults.Ok(await rules.SimulateAsync(http.GetSession(), request, cancellationToken));

    private static async Task<Ok<IReadOnlyList<AutomationVersionItem>>> ListVersionsAsync(
        Guid id, HttpContext http, AutomationService rules, CancellationToken cancellationToken) =>
        TypedResults.Ok(await rules.ListVersionsAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<Page<RuleRunItem>>> ListRunsAsync(
        Guid id, HttpContext http, AutomationService rules, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await rules.ListRunsAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));
}
