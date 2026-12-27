using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>What a person of a vendor reaches in the whole API: the vendor portal, the own account and nothing else.</summary>
public sealed partial class VendorEndpointTests(DatabaseFixture database) : VendorTestBase(database)
{
    private const string OpenMark = "OpenForVendors";

    /// <summary>A name here is a decision. Each of them touches only the person or the jobs of the person.</summary>
    private static readonly string[] Open =
    [
        "AnswerVendorPortalOrder", "ChangeLanguage", "ChangePassword", "ChangePhone", "CloseAccount", "ConfirmPhone",
        "CreatePersonalDataRequest",
        "DisableMfa", "EnableMfa", "GetAccountSecurity", "GetMe", "GetPhone", "GetPortalFileContent", "GetPortalJob",
        "GetProfile", "GetVendorPortalOrder", "LeaveOrganization", "LinkIdentity", "LinkLdapIdentity", "ListMyIdentities",
        "ListOwnPersonalDataRequests", "ListPortalJobs", "ListVendorPortalOrders", "RemovePhone", "ReplaceRecoveryCodes", "SetUpMfa", "SignOut",
        "SignOutOidc", "StartReauthentication", "SwitchOrganization", "UnlinkIdentity", "UpdatePortalJob",
        "UpdateProfile", "UploadPortalFile",
    ];

    [Fact]
    public void OnlyTheNamedEndpointsAreOpen()
    {
        var open = Endpoints().Where(IsOpen).Select(NameOf).Order(StringComparer.Ordinal);

        Assert.Equal(Open, open);
    }

    /// <summary>
    /// Goes over the whole list of endpoints that the running API has, so a new endpoint is part of the test at once.
    /// </summary>
    [Fact]
    public async Task EveryOtherEndpointRefusesAPersonOfAVendor()
    {
        var hired = await HireAsync("Alpha");
        using var browser = await Api.SignInAsync(Organization, hired.Email);
        List<string> reached = [];
        var tried = 0;
        foreach (var endpoint in Endpoints())
        {
            // The health checks tell only whether the server is up, and ask nobody who they are.
            if (IsOpen(endpoint) || endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
                || endpoint.RoutePattern.RawText is "/health/live" or "/health/ready")
            {
                continue;
            }

            var path = PathOf(endpoint);
            foreach (var method in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["GET"])
            {
                tried++;
                var answer = await OrganizationClient.AnswerAsync(SendAsync(browser, method, path));
                if (answer.Status != HttpStatusCode.Forbidden || answer.Refusal != Forbidden)
                {
                    reached.Add($"{method} {path}: {answer.Status} {answer.Body}");
                }
            }
        }

        Assert.True(reached.Count == 0, string.Join('\n', reached));
        Assert.True(tried > 100, $"Only {tried} calls were made.");
        Assert.Equal([hired.Job], await JobsOfAsync(hired.Client));
    }

    [Fact]
    public async Task ThePortalIsNotForThePeopleOfTheOrganization()
    {
        var hired = await HireAsync("Alpha");

        Assert.Equal(Forbidden, (await Admin.GetAsync(PortalJobs)).Refusal);
        Assert.Equal(Forbidden, (await Admin.GetAsync($"{PortalJobs}/{hired.Job}")).Refusal);
        Assert.Equal(Forbidden, (await Admin.PostAsync(
            $"{PortalJobs}/{hired.Job}/updates", new { step = "Accept", version = 1 })).Refusal);
    }

    private static Task<HttpResponseMessage> SendAsync(BrowserClient browser, string method, string path) => method switch
    {
        "GET" => browser.GetAsync(path),
        "POST" => browser.PostAsync(path, new { }),
        "PUT" => browser.PutAsync(path, new { }),
        "DELETE" => browser.DeleteAsync(path),
        _ => throw new InvalidOperationException($"The test does not know how to send {method} {path}."),
    };

    private static bool IsOpen(RouteEndpoint endpoint) =>
        endpoint.Metadata.Any(item => item.GetType().Name == OpenMark);

    private static string NameOf(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName ?? endpoint.RoutePattern.RawText!;

    private List<RouteEndpoint> Endpoints() =>
        [.. Api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()];

    /// <summary>An address of this organization. The other records do not exist, which nobody from outside learns.</summary>
    private string PathOf(RouteEndpoint endpoint)
    {
        var path = Parameter().Replace(endpoint.RoutePattern.RawText!, match =>
            match.Groups["name"].Value == "orgId" ? $"{Organization.Id}"
            : match.Groups["kind"].Value.StartsWith("guid", StringComparison.Ordinal) ? $"{Guid.NewGuid()}"
            : match.Groups["kind"].Value.StartsWith("int", StringComparison.Ordinal) ? "1"
            : "x");
        return $"/{path.TrimStart('/')}";
    }

    [GeneratedRegex(@"\{\**(?<name>\w+)(:(?<kind>[^}]*))?\??\}", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Parameter();
}
