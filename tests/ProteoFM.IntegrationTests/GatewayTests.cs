using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>The gateway stops a large body before the API sees it, so it has to know every address that takes one.</summary>
public sealed partial class GatewayTests(DatabaseFixture database) : IDisposable
{
    /// <summary>What the gateway lets through to every other address.</summary>
    private const long OrdinaryBody = 1_000_000;

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    public void Dispose() => Directory.Delete(keys, recursive: true);

    [Fact]
    public async Task TheGatewayKnowsEveryAddressThatTakesALargeBody()
    {
        await using var api = new ApiHost(database, keys);
        var gateway = await File.ReadAllTextAsync(
            RepositoryFile.Locate("deploy/Caddyfile"), TestContext.Current.CancellationToken);
        var endpoints = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
        var files = AddressesOf(endpoints, endpoint =>
            endpoint.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType == typeof(Stream));
        var drafts = AddressesOf(endpoints, endpoint =>
            endpoint.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize > OrdinaryBody);

        Assert.Contains("/api/v1/guest/requests/photos", files);
        Assert.NotEmpty(drafts);
        Assert.All(files, address => Assert.True(Matches(gateway, "@upload", address), address));
        Assert.All(drafts, address => Assert.True(Matches(gateway, "@draft", address), address));
        Assert.All(files.Concat(drafts), address => Assert.True(Matches(gateway, "@other", address), address));
    }

    /// <summary>A live answer never ends by itself. Whatever collects or cuts an answer would keep its signals back.</summary>
    [Theory]
    [InlineData("FollowMessages", "messages/live")]
    [InlineData("FollowLiveBoard", "dispatch/live/stream")]
    public async Task TheGatewayPassesALiveAnswerOnAsItComes(string name, string address)
    {
        await using var api = new ApiHost(database, keys);
        var gateway = await File.ReadAllTextAsync(
            RepositoryFile.Locate("deploy/Caddyfile"), TestContext.Current.CancellationToken);
        var live = Assert.Single(api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>(),
            endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == name);
        var start = gateway.IndexOf("handle /api/* {", StringComparison.Ordinal);
        var end = gateway.IndexOf("handle {", start, StringComparison.Ordinal);
        var block = gateway[start..end];

        Assert.StartsWith("api/", live.RoutePattern.RawText!.TrimStart('/'), StringComparison.Ordinal);
        Assert.EndsWith(address, live.RoutePattern.RawText, StringComparison.Ordinal);
        Assert.Contains("reverse_proxy api:8080\n", block, StringComparison.Ordinal);
        Assert.DoesNotContain("encode", block, StringComparison.Ordinal);
        Assert.DoesNotContain("timeout", block, StringComparison.Ordinal);
        Assert.DoesNotMatch(Encoding(), gateway[..start]);
    }

    /// <summary>Messages need the microphone and a live connection. Both are for the own pages only, and a recording is heard from memory.</summary>
    [Fact]
    public async Task TheGatewayAllowsTheMicrophoneAndTheLiveConnectionOnlyForItsOwnPages()
    {
        var gateway = await File.ReadAllTextAsync(
            RepositoryFile.Locate("deploy/Caddyfile"), TestContext.Current.CancellationToken);
        var permissions = Assert.Single(HeaderOf(gateway, "Permissions-Policy"));
        var content = Assert.Single(HeaderOf(gateway, "Content-Security-Policy")).Split("; ");

        Assert.Contains("microphone=(self)", permissions.Split(", "));
        Assert.Contains("default-src 'none'", content);
        Assert.Contains("connect-src 'self'", content);
        Assert.Contains("media-src blob:", content);
    }

    private static List<string> HeaderOf(string gateway, string name) =>
    [
        .. HeaderLine().Matches(gateway).Where(line => line.Groups[1].Value == name).Select(line => line.Groups[2].Value),
    ];

    private static List<string> AddressesOf(IEnumerable<RouteEndpoint> endpoints, Func<RouteEndpoint, bool> isChosen) =>
    [
        .. endpoints.Where(isChosen).Select(endpoint => "/" + Parameter().Replace(endpoint.RoutePattern.RawText!, "x").Trim('/')),
    ];

    /// <summary>The block of a name goes on until the next name. For "@other" the addresses are the ones that it leaves out.</summary>
    private static bool Matches(string gateway, string name, string address)
    {
        var start = gateway.IndexOf($"{name} {{", StringComparison.Ordinal);
        Assert.True(start >= 0, $"{name} is missing.");
        var end = gateway.IndexOf("request_body", start, StringComparison.Ordinal);
        var next = gateway.IndexOf('@', start + 1);
        var block = gateway[start..Math.Min(end, next)];
        return Expression().Matches(block)
            .Any(found => Regex.IsMatch(address, found.Groups[1].Value, RegexOptions.None, TimeSpan.FromSeconds(1)));
    }

    [GeneratedRegex(@"^\s*(encode|timeouts)\b", RegexOptions.Multiline)]
    private static partial Regex Encoding();

    [GeneratedRegex(@"^\s*(\S+) ""(.+)""\s*$", RegexOptions.Multiline)]
    private static partial Regex HeaderLine();

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex Parameter();

    [GeneratedRegex(@"path_regexp (\S+(?: \S+)*)")]
    private static partial Regex Expression();
}
