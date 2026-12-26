using Microsoft.Extensions.Options;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Mail;
using ProteoFM.Worker;

namespace ProteoFM.IntegrationTests;

public sealed class MailEncryptionTests(DatabaseFixture database) : IDisposable
{
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-mail-").FullName;

    public void Dispose() => Directory.Delete(keys, recursive: true);

    [Theory]
    [InlineData(false)] // The server offers no encryption at all.
    [InlineData(true)] // It does, with a certificate that nobody vouches for.
    public async Task NothingIsSentWithoutATrustedEncryptedConnection(bool offersEncryption)
    {
        await using var server = new FakeMailServer(offersEncryption);
        var sender = new SmtpMailSender(Options.Create(new MailOptions
        {
            Host = "127.0.0.1",
            Port = server.Port,
            Security = MailSecurity.StartTls,
            From = "no-reply@proteofm.test",
        }));

        var error = await Assert.ThrowsAsync<MailEncryptionException>(() => sender.SendAsync(
            Guid.NewGuid(), "person@proteofm.test", "Subject", "Text", TestContext.Current.CancellationToken));

        Assert.Contains("Mail:Security", error.Message, StringComparison.Ordinal);
        Assert.Contains("EHLO", server.Commands);
        Assert.DoesNotContain("MAIL", server.Commands);
        Assert.DoesNotContain("RCPT", server.Commands);
    }

    [Fact]
    public async Task NeitherProcessStartsWithTheSettingsOfTheExample()
    {
        Dictionary<string, string?> example = new()
        {
            ["Installation:Development"] = "false",
            ["Mail:Host"] = "mail",
        };
        await using var api = new ApiHost(database, keys) { Settings = example };
        var settings = database.WorkerSettings.Append(new("DataProtection:KeysPath", keys)).Concat(example);

        var refused = Assert.ThrowsAny<Exception>(api.CreateBrowser);
        var worker = Assert.Throws<InvalidOperationException>(
            () => WorkerHost.Build([.. settings.Select(setting => $"--{setting.Key}={setting.Value}")]));

        Assert.Contains("Mail__Host", refused.ToString(), StringComparison.Ordinal);
        Assert.Contains("Mail__Host", worker.Message, StringComparison.Ordinal);
    }
}
