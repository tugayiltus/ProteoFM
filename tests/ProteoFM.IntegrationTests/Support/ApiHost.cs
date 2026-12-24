using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>One API instance. Instances with the same key directory behave like replicas.</summary>
public sealed class ApiHost(DatabaseFixture database, string keysPath, int signInsPerMinute = 1000)
    : WebApplicationFactory<Program>
{
    public TestClock Clock { get; } = new();

    public BrowserClient CreateBrowser() => new(Server.CreateHandler());

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment("Production");
        foreach (var (key, value) in database.ApiSettings)
        {
            builder.UseSetting(key, value);
        }

        builder.UseSetting("DataProtection:KeysPath", keysPath);
        builder.UseSetting("SignIn:AttemptsPerMinute", $"{signInsPerMinute}");
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
    }
}
