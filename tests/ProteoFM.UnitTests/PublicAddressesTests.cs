using System.Net;
using ProteoFM.Modules.Integrations;

namespace ProteoFM.UnitTests;

public sealed class PublicAddressesTests
{
    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("10.1.2.3")]
    [InlineData("100.64.0.1")]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.1")]
    [InlineData("198.18.0.1")]
    [InlineData("224.0.0.1")]
    [InlineData("255.255.255.255")]
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("::127.0.0.1")]
    [InlineData("::ffff:10.1.2.3")]
    [InlineData("64:ff9b::a01:203")]
    [InlineData("2002:a01:203::1")]
    [InlineData("fc00::1")]
    [InlineData("fe80::1")]
    [InlineData("ff02::1")]
    public void AnInternalAddressIsNotPublic(string address) =>
        Assert.False(PublicAddresses.IsPublic(IPAddress.Parse(address)));

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("172.32.0.1")]
    [InlineData("::ffff:8.8.8.8")]
    [InlineData("2606:4700:4700::1111")]
    public void AnAddressOfTheInternetIsPublic(string address) =>
        Assert.True(PublicAddresses.IsPublic(IPAddress.Parse(address)));

    [Fact]
    public void TheSignatureCoversTheTimeAndTheText()
    {
        var at = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
        var signature = WebhookSecrets.Sign("a", at, "{}");

        Assert.StartsWith("t=1700000000,v1=", signature, StringComparison.Ordinal);
        Assert.Equal(signature, WebhookSecrets.Sign("a", at, "{}"));
        Assert.NotEqual(signature, WebhookSecrets.Sign("b", at, "{}"));
        Assert.NotEqual(signature[16..], WebhookSecrets.Sign("a", at.AddSeconds(1), "{}")[16..]);
        Assert.NotEqual(signature, WebhookSecrets.Sign("a", at, "[]"));
    }
}
