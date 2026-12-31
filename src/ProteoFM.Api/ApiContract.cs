using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api;

/// <summary>
/// The OpenAPI document that the types of the web app come from. No address serves it. A test compares it with
/// <c>web/src/api/openapi.json</c>.
/// </summary>
internal static class ApiContract
{
    public const string DocumentName = "v1";

    private const string OrganizationId = "orgId";

    /// <summary>
    /// The values that every work order and every entry of an outside system has. The generator describes an enum as it
    /// meets it first, and when that is an optional filter, the empty value would count for all answers. The filter says by
    /// itself that it can be empty.
    /// </summary>
    private static readonly string[] AlwaysPresent =
        [nameof(DeliveryState), nameof(InboxState), nameof(SkuReviewState), nameof(WorkOrderStatus), nameof(WorkPriority)];

    public static void Configure(OpenApiOptions options) =>
        options.AddDocumentTransformer((document, _, _) =>
        {
            // The address of the server depends on where the document is made.
            document.Servers = [];
            document.Info.Title = Brand.Name;
            DeclareOrganization(document);
            TakeEmptyValuesAway(document);
            NameRoles(document);
            return Task.CompletedTask;
        });

    private static void TakeEmptyValuesAway(OpenApiDocument document)
    {
        foreach (var name in AlwaysPresent)
        {
            if (document.Components?.Schemas?[name] is OpenApiSchema { Enum: { } values } schema)
            {
                schema.Enum = [.. values.Where(value => value?.GetValueKind() is JsonValueKind.String && !JsonNullSentinel.IsJsonNullSentinel(value))];
            }
        }
    }

    /// <summary>
    /// The generator describes a type as it meets it first. A form names a role that may be missing, so "null" would
    /// become a role everywhere. The places where a role may be missing say so themselves.
    /// </summary>
    private static void NameRoles(OpenApiDocument document)
    {
        if (document.Components?.Schemas?.TryGetValue(nameof(Role), out var schema) == true && schema is OpenApiSchema role)
        {
            role.Enum = [.. Enum.GetNames<Role>().Select(name => (JsonNode)name)];
        }
    }

    /// <summary>
    /// Handlers take the organization from the session, which a filter compares with the address. So no handler has the
    /// parameter, and the generator does not see it.
    /// </summary>
    private static void DeclareOrganization(OpenApiDocument document)
    {
        var operations = document.Paths
            .Where(path => path.Key.Contains($"{{{OrganizationId}}}", StringComparison.Ordinal))
            .SelectMany(path => path.Value.Operations ?? []);
        foreach (var (_, operation) in operations)
        {
            operation.Parameters ??= [];
            if (operation.Parameters.All(parameter => parameter.Name != OrganizationId))
            {
                operation.Parameters.Insert(0, new OpenApiParameter
                {
                    Name = OrganizationId,
                    In = ParameterLocation.Path,
                    Required = true,
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" },
                });
            }
        }
    }
}
