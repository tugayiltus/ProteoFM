using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Telemetry;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// Values only come in. No route, no field and no outgoing call of the channels can tell a machine to do something (A25-T).
/// Whoever adds one of them has to change this test, and the decision ADR-0079 first.
/// </summary>
public sealed class SensorDirectionTests(DatabaseFixture database) : ChannelTestBase(database)
{
    private static readonly string[] Routes =
    [
        "ChangeChannel", "CheckChannelSamples", "CountChannel", "CreateChannel", "GetChannel", "GetChannelConnection",
        "GetChannelSeries", "GetEnergyUse", "GetMeterSeries", "ListChannelConnectionEvents", "ListChannelSamples",
        "ListChannelUnits", "ListChannels", "RemoveChannelSensor",
    ];

    private static readonly string[] OutsideRoutes = ["CheckSamples", "SendSamples"];

    /// <summary>What a channel knows: where its values come from, and nothing about a way back.</summary>
    private static readonly string[] ChannelFields =
    [
        "DeactivatedAt", "ExpectedSeconds", "Id", "InstalledAt", "IsActive", "IsSubmeter", "Key", "MeterId", "Name", "Quantity",
        "ReactivatedAt", "RemovalReason", "RemovedAt", "RemovedBy", "Source", "SourceSystem", "TenantId", "Unit",
    ];

    private static readonly string[] AnswerFields = ["conflicts", "items", "refused", "repeated", "stored"];

    private static readonly string[] ResultFields =
        ["channel", "index", "meterUnit", "meterValue", "observedAt", "outcome", "reason"];

    [Fact]
    public void EachRouteIsKnown()
    {
        var endpoints = Api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();

        Assert.Equal(Routes, NamesOf(endpoints.Where(endpoint =>
            endpoint.Metadata.GetMetadata<MethodInfo>()?.DeclaringType?.Namespace == "ProteoFM.Api.Telemetry")));
        Assert.Equal(OutsideRoutes, NamesOf(endpoints.Where(endpoint =>
            endpoint.RoutePattern.RawText!.Contains("integrations/samples", StringComparison.Ordinal))));
    }

    [Fact]
    public async Task AChannelAndTheAnswerToASystemHoldNoCommand()
    {
        var own = typeof(Channel).GetProperties().Select(property => property.Name).Order(StringComparer.Ordinal);
        Assert.Equal(ChannelFields, own.Except(["ChangedAt", "CreatedAt", "CreatedBy", "Version"]));
        await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), "main"));

        var answer = (await PushAsync(await ConnectAsync(), [SampleOf("main", Now, 1)])).Body;

        Assert.Equal(AnswerFields, FieldsOf(answer));
        Assert.Equal(ResultFields, FieldsOf(Assert.Single(answer.GetProperty("items").EnumerateArray())));
    }

    [Fact]
    public void NothingOfTheChannelsCanCallOut()
    {
        var types = typeof(Channel).Assembly.GetTypes().Where(type => type.Namespace == typeof(Channel).Namespace).ToList();
        var needed = new HashSet<Type>();
        var open = new Queue<Type>(types);
        while (open.TryDequeue(out var type))
        {
            var parameters = type.GetConstructors().SelectMany(constructor => constructor.GetParameters())
                .Select(parameter => parameter.ParameterType);
            foreach (var next in parameters.Where(next => needed.Add(next) && next.Assembly == typeof(Channel).Assembly))
            {
                open.Enqueue(next);
            }
        }

        Assert.Contains(typeof(MeterFeed), needed);
        Assert.DoesNotContain(typeof(IHttpClientFactory), needed);
        Assert.DoesNotContain(typeof(HttpClient), needed);
        Assert.DoesNotContain(typeof(WebhookClient), needed);

        // A connection is told about orders, never about a channel.
        Assert.DoesNotContain(Enum.GetNames<WebhookEvent>(), name =>
            name.Contains("Channel", StringComparison.Ordinal) || name.Contains("Sample", StringComparison.Ordinal)
            || name.Contains("Meter", StringComparison.Ordinal));
    }

    private static IEnumerable<string> NamesOf(IEnumerable<RouteEndpoint> endpoints) =>
        endpoints.Select(endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName)
            .Order(StringComparer.Ordinal);

    private static IEnumerable<string> FieldsOf(JsonElement row) =>
        row.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal);
}
