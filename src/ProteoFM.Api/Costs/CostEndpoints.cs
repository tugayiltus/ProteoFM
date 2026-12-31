using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Reports;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reports;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.Costs;

/// <summary>The lines of cost, the rates behind the counted time and the budgets.</summary>
internal static class CostEndpoints
{
    public static void MapCosts(this IEndpointRouteBuilder organization)
    {
        var costs = organization.MapGroup("/costs");
        costs.MapGet("", ListAsync).WithName("ListCosts");
        costs.MapGet("/summary", SummarizeAsync).WithName("GetCostSummary");
        costs.MapGet("/export", ExportAsync).WithName("ExportCosts")
            .Produces<Stream>(StatusCodes.Status200OK, ReportExportService.CsvType, ReportExportService.XlsxType);
        costs.MapPost("", AddAsync).WithName("AddCost");
        costs.MapPost("/{id:guid}/reverse", ReverseAsync).WithName("ReverseCost");

        var rates = organization.MapGroup("/cost-rates");
        rates.MapGet("", ListRatesAsync).WithName("ListCostRates");
        rates.MapPost("", AddRateAsync).WithName("AddCostRate");

        var budgets = organization.MapGroup("/budgets");
        budgets.MapGet("", ListBudgetsAsync).WithName("ListBudgets");
        budgets.MapPost("", CreateBudgetAsync).WithName("CreateBudget");
        budgets.MapPut("/{id:guid}", UpdateBudgetAsync).WithName("UpdateBudget");
    }

    private static string Costs(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/costs";

    private static string Rates(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/cost-rates";

    private static string Budgets(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/budgets";

    private static async Task<Ok<CostPage>> ListAsync(
        HttpContext http, CostService costs, CancellationToken cancellationToken, Guid? facilityId = null,
        Guid? assetId = null, Guid? workOrderId = null, Guid? departmentId = null, CostKind? kind = null,
        DateOnly? from = null, DateOnly? to = null, int? page = null, int? pageSize = null, string? currency = null)
    {
        QueryValues.Check(("kind", kind));
        return TypedResults.Ok(await costs.ListAsync(
            http.GetSession(),
            new CostFilter(facilityId, assetId, workOrderId, departmentId, kind, WorkPeriod.Read(null, from, to), currency),
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Ok<CostSummary>> SummarizeAsync(
        HttpContext http, CostService costs, CancellationToken cancellationToken, Guid? facilityId = null,
        Guid? assetId = null, Guid? workOrderId = null, Guid? departmentId = null, CostKind? kind = null,
        DateOnly? from = null, DateOnly? to = null, string? currency = null)
    {
        QueryValues.Check(("kind", kind));
        return TypedResults.Ok(await costs.SummarizeAsync(
            http.GetSession(),
            new CostFilter(facilityId, assetId, workOrderId, departmentId, kind, WorkPeriod.Read(null, from, to), currency),
            cancellationToken));
    }

    private static async Task<FileContentHttpResult> ExportAsync(
        ExportFormat format, HttpContext http, CostExportService costs, CancellationToken cancellationToken,
        string? language = null, Guid? facilityId = null, Guid? assetId = null, Guid? workOrderId = null,
        Guid? departmentId = null, CostKind? kind = null, DateOnly? from = null, DateOnly? to = null, string? currency = null)
    {
        QueryValues.Check(("format", format), ("kind", kind));
        return http.Download(await costs.ExportAsync(
            http.GetSession(),
            new CostFilter(facilityId, assetId, workOrderId, departmentId, kind, WorkPeriod.Read(null, from, to), currency),
            format, language, cancellationToken));
    }

    private static async Task<Created<CostItem>> AddAsync(
        NewCost body, HttpContext http, CostService costs, CancellationToken cancellationToken)
    {
        var added = await costs.AddAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "AddCost", body), Costs(http), cancellationToken);
        return TypedResults.Created($"{Costs(http)}/{added.Id}", added);
    }

    private static async Task<Created<CostItem>> ReverseAsync(
        Guid id, CostReversal body, HttpContext http, CostService costs, CancellationToken cancellationToken)
    {
        var added = await costs.ReverseAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"ReverseCost:{id}", body), Costs(http),
            cancellationToken);
        return TypedResults.Created($"{Costs(http)}/{added.Id}", added);
    }

    private static async Task<Ok<Page<RateItem>>> ListRatesAsync(
        HttpContext http, RateService rates, CancellationToken cancellationToken, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await rates.ListAsync(http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<RateItem>> AddRateAsync(
        NewRate body, HttpContext http, RateService rates, CancellationToken cancellationToken)
    {
        var added = await rates.AddAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "AddCostRate", body), Rates(http), cancellationToken);
        return TypedResults.Created($"{Rates(http)}/{added.Id}", added);
    }

    private static async Task<Ok<Page<BudgetItem>>> ListBudgetsAsync(
        HttpContext http, BudgetService budgets, CancellationToken cancellationToken, Guid? facilityId = null,
        Guid? departmentId = null, DateOnly? on = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await budgets.ListAsync(
            http.GetSession(), facilityId, departmentId, on, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<BudgetItem>> CreateBudgetAsync(
        NewBudget body, HttpContext http, BudgetService budgets, CancellationToken cancellationToken)
    {
        var created = await budgets.CreateAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "CreateBudget", body), Budgets(http), cancellationToken);
        return TypedResults.Created($"{Budgets(http)}/{created.Id}", created);
    }

    private static async Task<Ok<BudgetItem>> UpdateBudgetAsync(
        Guid id, BudgetChange body, HttpContext http, BudgetService budgets, CancellationToken cancellationToken) =>
        TypedResults.Ok(await budgets.UpdateAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"UpdateBudget:{id}", body), $"{Budgets(http)}/{id}",
            cancellationToken));
}
