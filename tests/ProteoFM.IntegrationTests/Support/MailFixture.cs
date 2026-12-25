using System.Net.Http.Json;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>A real SMTP server that keeps what it receives.</summary>
public sealed class MailFixture : IAsyncLifetime
{
    private const string Image = "axllent/mailpit:v1.34.1";
    private const int SmtpPort = 1025;
    private const int HttpPort = 8025;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan PollDelay = TimeSpan.FromMilliseconds(100);

    private readonly HttpClient http = new();
    private readonly IContainer container = new ContainerBuilder(Image)
        .WithPortBinding(SmtpPort, assignRandomHostPort: true)
        .WithPortBinding(HttpPort, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(
            request => request.ForPort(HttpPort).ForPath("/readyz")))
        .Build();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public Dictionary<string, string?> Settings => new()
    {
        ["Mail:Host"] = container.Hostname,
        ["Mail:Port"] = $"{container.GetMappedPublicPort(SmtpPort)}",
        ["Mail:Security"] = "None",
        ["Mail:From"] = "no-reply@proteofm.test",
        ["Mail:PublicUrl"] = "https://fm.example.test",
    };

    public async ValueTask InitializeAsync()
    {
        await container.StartAsync();
        http.BaseAddress = new Uri($"http://{container.Hostname}:{container.GetMappedPublicPort(HttpPort)}");
    }

    public async ValueTask DisposeAsync()
    {
        http.Dispose();
        await container.DisposeAsync();
    }

    /// <summary>Returns the messages to an address, newest first.</summary>
    public async Task<IReadOnlyList<Mail>> ReadAsync(string address)
    {
        var query = Uri.EscapeDataString($"to:\"{address}\"");
        var found = await http.GetFromJsonAsync<JsonElement>($"/api/v1/search?query={query}", Token);
        var mails = new List<Mail>();
        foreach (var item in found.GetProperty("messages").EnumerateArray())
        {
            var id = item.GetProperty("ID").GetString();
            var message = await http.GetFromJsonAsync<JsonElement>($"/api/v1/message/{id}", Token);
            var files = new List<MailFile>();
            foreach (var part in message.GetProperty("Attachments").EnumerateArray())
            {
                var content = await http.GetByteArrayAsync(
                    $"/api/v1/message/{id}/part/{part.GetProperty("PartID").GetString()}", Token);
                files.Add(new MailFile(part.GetProperty("FileName").GetString()!, content));
            }

            mails.Add(new Mail(
                message.GetProperty("Subject").GetString()!, message.GetProperty("Text").GetString()!, files));
        }

        return mails;
    }

    /// <summary>Waits until an address has received this many messages.</summary>
    public async Task<IReadOnlyList<Mail>> WaitAsync(string address, int count)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (true)
        {
            var mails = await ReadAsync(address);
            if (mails.Count >= count || DateTime.UtcNow > deadline)
            {
                Assert.Equal(count, mails.Count);
                return mails;
            }

            await Task.Delay(PollDelay, Token);
        }
    }
}

public sealed record MailFile(string Name, byte[] Content);

public sealed record Mail(string Subject, string Text, IReadOnlyList<MailFile> Files)
{
    /// <summary>Reads the values that the link carries behind the hash sign.</summary>
    public Dictionary<string, string> ReadLink(string page)
    {
        var start = Text.IndexOf($"https://fm.example.test{page}#", StringComparison.Ordinal);
        Assert.True(start >= 0, Text);
        var link = Text[start..].Split('\n', '\r', ' ')[0];
        return link.Split('#')[1].Split('&').Select(pair => pair.Split('=', 2))
            .ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]));
    }
}
