using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>The API answers to the gateway and to its own machine, whatever the forwarded headers say.</summary>
public sealed class PeerGuardTests(DatabaseFixture database) : IDisposable
{
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    public void Dispose() => Directory.Delete(keys, recursive: true);

    [Theory]
    [InlineData(ApiHost.GatewayAddress, true)]
    [InlineData("::ffff:10.20.0.5", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("10.20.1.5", false)]
    [InlineData("::ffff:10.20.1.5", false)]
    [InlineData("203.0.113.9", false)]
    [InlineData("2001:db8::1", false)]
    public async Task OnlyTheGatewayAndTheMachineItselfAreAnswered(string peer, bool isAnswered)
    {
        await using var api = new ApiHost(database, keys) { PeerAddress = peer };
        using var browser = api.CreateBrowser();
        browser.ForwardedFor = ApiHost.GatewayAddress;

        using var health = await browser.GetAsync("/health/ready");
        using var profile = await browser.GetAsync("/api/v1/profile");
        using var signIn = await browser.PostWithoutTokenAsync("/api/v1/auth/local/sign-in", new { });

        Assert.Equal(isAnswered ? HttpStatusCode.OK : HttpStatusCode.Forbidden, health.StatusCode);
        Assert.Equal(isAnswered ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden, profile.StatusCode);
        Assert.Equal(isAnswered ? HttpStatusCode.BadRequest : HttpStatusCode.Forbidden, signIn.StatusCode);
    }
}
