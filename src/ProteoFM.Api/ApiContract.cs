using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Api;

/// <summary>
/// The OpenAPI document that the types of the web app come from. No address serves it. A test compares it with
/// <c>web/src/api/openapi.json</c>.
/// </summary>
internal static class ApiContract
{
    public const string DocumentName = "v1";

    private const string OrganizationId = "orgId";

    public static void Configure(OpenApiOptions options) =>
        options.AddDocumentTransformer((document, _, _) =>
        {
            // The address of the server depends on where the document is made.
            document.Servers = [];
            document.Info.Title = Brand.Name;
            DeclareOrganization(document);
            NameRoles(document);
            return Task.CompletedTask;
        });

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
