using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Machines;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// Messages of machines only come in. No route, no field and no outgoing call can tell a machine to do something (WB7).
/// Whoever adds one of them has to change this test, and the decision ADR-0083 first.
/// </summary>
public sealed class MachineDirectionTests(DatabaseFixture database) : MachineTestBase(database)
{
    private static readonly string[] Routes =
    [
        "ChangeMachineCode", "ChangeMachineDevice", "CreateMachineCode", "CreateMachineDevice", "EndMachineAlarm",
        "GetAssetSignals", "ListMachineCodes", "ListMachineDevices", "ListMachineEvents", "ReviewMachineEvent",
    ];

    private static readonly string[] OutsideRoutes = ["SendMachineEvents"];

    /// <summary>What a machine knows: which asset it is, and nothing about a way back.</summary>
    private static readonly string[] DeviceFields =
        ["AssetId", "CreatedAt", "CreatedBy", "Id", "IsActive", "Key", "SourceSystem", "TenantId", "Version"];

    private static readonly string[] AnswerFields = ["conflicts", "items", "refused", "repeated", "stored"];

    private static readonly string[] ResultFields = ["index", "messageId", "outcome", "reason", "review"];

    [Fact]
    public void EachRouteIsKnown()
    {
        var endpoints = Api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();

        Assert.Equal(Routes, NamesOf(endpoints.Where(endpoint =>
            endpoint.Metadata.GetMetadata<MethodInfo>()?.DeclaringType?.Namespace == "ProteoFM.Api.Machines")));
        Assert.Equal(OutsideRoutes, NamesOf(endpoints.Where(endpoint =>
            endpoint.RoutePattern.RawText!.Contains("integrations/machine", StringComparison.Ordinal))));
    }

    [Fact]
    public async Task AMachineAndTheAnswerToItsSystemHoldNoCommand()
    {
        Assert.Equal(
            DeviceFields,
            typeof(MachineDevice).GetProperties().Select(property => property.Name).Order(StringComparer.Ordinal));

        var answer = (await SendAsync(await SetUpAsync(), Opened("m1", Now))).Body;

        Assert.Equal(AnswerFields, FieldsOf(answer));
        Assert.Equal(ResultFields, FieldsOf(Assert.Single(answer.GetProperty("items").EnumerateArray())));
    }

    [Fact]
    public void NothingOfTheMachinesCanCallOut()
    {
        var own = typeof(MachineDevice).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(MachineDevice).Namespace).ToList();
        var needed = new HashSet<Type>();
        var open = new Queue<Type>(own);
        while (open.TryDequeue(out var type))
        {
            var parameters = type.GetConstructors().SelectMany(constructor => constructor.GetParameters())
                .Select(parameter => parameter.ParameterType);
            foreach (var next in parameters.Where(next => needed.Add(next) && next.Assembly == typeof(MachineDevice).Assembly))
            {
                open.Enqueue(next);
            }
        }

        Assert.Contains(typeof(MachineSettlement), needed);
        Assert.DoesNotContain(typeof(IHttpClientFactory), needed);
        Assert.DoesNotContain(typeof(HttpClient), needed);
        Assert.DoesNotContain(typeof(WebhookClient), needed);

        // A connection is told about orders, never about a machine.
        Assert.DoesNotContain(Enum.GetNames<WebhookEvent>(), name =>
            name.Contains("Machine", StringComparison.Ordinal) || name.Contains("Alarm", StringComparison.Ordinal)
            || name.Contains("Downtime", StringComparison.Ordinal));
    }

    private static IEnumerable<string> NamesOf(IEnumerable<RouteEndpoint> endpoints) =>
        endpoints.Select(endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName)
            .Order(StringComparer.Ordinal);

    private static IEnumerable<string> FieldsOf(JsonElement row) =>
        row.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal);
}
