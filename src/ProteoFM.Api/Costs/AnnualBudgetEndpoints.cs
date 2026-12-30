using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.Costs;

/// <summary>The plans of the years and their versions.</summary>
internal static class AnnualBudgetEndpoints
{
    public static void MapAnnualBudgets(this IEndpointRouteBuilder organization)
    {
        var budgets = organization.MapGroup("/annual-budgets");
        budgets.MapGet("", ListAsync).WithName("ListAnnualBudgets");
        budgets.MapPost("", CreateAsync).WithName("CreateAnnualBudget");
        budgets.MapGet("/{id:guid}/versions/{number:int}", GetAsync).WithName("GetAnnualBudgetVersion");
        budgets.MapPut("/{id:guid}/draft", DraftAsync).WithName("DraftAnnualBudget");
        budgets.MapPost("/{id:guid}/approve", ApproveAsync).WithName("ApproveAnnualBudget");
        budgets.MapGet("/{id:guid}/figures", GetFiguresAsync).WithName("GetAnnualBudgetFigures");
        budgets.MapGet("/{id:guid}/commitments", ListCommitmentsAsync).WithName("ListAnnualBudgetCommitments");
        organization.MapGet("/budget-scenarios", ReadScenarioAsync).WithName("GetBudgetScenario");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/annual-budgets";

    private static async Task<Ok<Page<AnnualBudgetItem>>> ListAsync(
        HttpContext http, AnnualBudgetService budgets, CancellationToken cancellationToken, int? year = null,
        Guid? facilityId = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await budgets.ListAsync(
            http.GetSession(), year, facilityId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<AnnualBudgetItem>> CreateAsync(
        NewAnnualBudget body, HttpContext http, AnnualBudgetService budgets, CancellationToken cancellationToken)
    {
        var created = await budgets.CreateAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "CreateAnnualBudget", body), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<AnnualBudgetPlan>> GetAsync(
        Guid id, int number, HttpContext http, AnnualBudgetService budgets, CancellationToken cancellationToken) =>
        TypedResults.Ok(await budgets.GetAsync(http.GetSession(), id, number, cancellationToken));

    private static async Task<Ok<AnnualBudgetItem>> DraftAsync(
        Guid id, AnnualBudgetDraft body, HttpContext http, AnnualBudgetService budgets,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await budgets.DraftAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"DraftAnnualBudget:{id}", body),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<AnnualBudgetItem>> ApproveAsync(
        Guid id, AnnualBudgetApproval body, HttpContext http, AnnualBudgetService budgets,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await budgets.ApproveAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"ApproveAnnualBudget:{id}", body),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<AnnualBudgetFigures>> GetFiguresAsync(
        Guid id, HttpContext http, BudgetFigureService figures, CancellationToken cancellationToken,
        Guid? facilityId = null) =>
        TypedResults.Ok(await figures.GetAsync(http.GetSession(), id, facilityId, cancellationToken));

    private static async Task<Ok<BudgetCommitmentPage>> ListCommitmentsAsync(
        Guid id, HttpContext http, BudgetFigureService figures, CancellationToken cancellationToken,
        Guid? facilityId = null, int? month = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await figures.ListCommitmentsAsync(
            http.GetSession(), id, facilityId, month, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<BudgetScenario>> ReadScenarioAsync(
        DateOnly from, DateOnly to, HttpContext http, BudgetScenarioService scenarios, CancellationToken cancellationToken,
        Guid? facilityId = null, Guid? planId = null, int? every = null, RecurrenceUnit? unit = null)
    {
        QueryValues.Check(("unit", unit));
        return TypedResults.Ok(await scenarios.ReadAsync(
            http.GetSession(), new ScenarioFilter(from, to, facilityId, planId, every, unit), cancellationToken));
    }
}
