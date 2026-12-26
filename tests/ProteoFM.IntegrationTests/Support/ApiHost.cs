using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.Modules.Identity.Federation;
using ProteoFM.Modules.Measurements;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>One API instance. Instances with the same key directory behave like replicas.</summary>
public sealed class ApiHost(DatabaseFixture database, string keysPath, int signInsPerMinute = 1000)
    : WebApplicationFactory<Program>
{
    /// <summary>The address the gateway connects from. Only it may name the client's address.</summary>
    public const string GatewayAddress = "10.20.0.5";

    public TestClock Clock { get; } = new();

    /// <summary>The OpenID Connect issuers this instance can reach. Their hosts are approved destinations.</summary>
    public IReadOnlyList<OidcIssuer> Issuers { get; init; } = [];

    /// <summary>Further settings of this instance.</summary>
    public IReadOnlyDictionary<string, string?> Settings { get; init; } = new Dictionary<string, string?>();

    /// <summary>The ready forms of another version of the application. Without it this instance has its own ones.</summary>
    public ProcedureGallery? Gallery { get; init; }

    /// <summary>More checks of measuring devices, as another part of the product adds them.</summary>
    public IReadOnlyList<IDeviceCheck> DeviceChecks { get; init; } = [];

    /// <summary>The address of the direct network peer of every request.</summary>
    public string PeerAddress { get; set; } = GatewayAddress;

    public BrowserClient CreateBrowser() => new(Server.CreateHandler());

    /// <summary>A browser in which the person has signed in. Nothing given means the administrator.</summary>
    public async Task<BrowserClient> SignInAsync(TestOrganization organization, string? email = null)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var browser = CreateBrowser();
        using var response = await browser.SignInAsync(
            organization.Slug, email ?? organization.AdminEmail, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return browser;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment("Production");
        foreach (var (key, value) in database.ApiSettings)
        {
            builder.UseSetting(key, value);
        }

        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.UseSetting("DataProtection:KeysPath", keysPath);
        builder.UseSetting("Mail:PublicUrl", "https://fm.example.test");
        builder.UseSetting("SignIn:AttemptsPerMinute", $"{signInsPerMinute}");
        builder.UseSetting("Gateway:Network", "10.20.0.0/24");
        foreach (var (index, issuer) in Issuers.Index())
        {
            builder.UseSetting($"Federation:ApprovedHosts:{index}", new Uri(issuer.Issuer).Host);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock).AddSingleton<IStartupFilter>(new PeerAddressFilter(this));
            services.AddHttpClient(ApprovedDestinations.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => new IssuerNetwork(Issuers));
            if (Gallery is not null)
            {
                services.AddSingleton(Gallery);
            }

            foreach (var check in DeviceChecks)
            {
                services.AddSingleton(check);
            }
        });
    }

    // The in-memory server has no network, so requests would arrive without an address.
    private sealed class PeerAddressFilter(ApiHost host) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((http, following) =>
            {
                http.Connection.RemoteIpAddress = IPAddress.Parse(host.PeerAddress);
                return following(http);
            });
            next(app);
        };
    }
}
