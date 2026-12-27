using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>A request of a guest among the calls. Nothing there leads to the link or to the page of the guest.</summary>
public sealed class GuestCallListTests(DatabaseFixture database) : GuestTestBase(database)
{
    [Fact]
    public async Task ARequestOfAGuestHasNoOpenerAndShowsNoAddress()
    {
        var link = await OpenLinkAsync();
        var sendKey = NewSendKey();
        var sent = await SendAsGuestAsync(link.Code, sendKey);
        Assert.True(sent.Status == HttpStatusCode.OK, $"request: {sent.Status} {sent.Body}");
        var request = await OnlyRequestAsync();
        var approved = await ApproveAsync(Admin, request);
        Assert.True(approved.Status == HttpStatusCode.OK, $"approve: {approved.Status} {approved.Body}");

        var list = await Admin.ReadAsync("service-calls");
        var row = Assert.Single(ItemsOf(list));

        Assert.Equal(request, row.GetProperty("work").GetProperty("id").GetGuid());
        Assert.Equal("Portal", TextOf(row, "source"));
        Assert.Null(TextOf(row, "openedByName"));
        Assert.Null(TextOf(row, "callerName"));
        var opened = await Admin.ReadAsync($"service-calls/{request}");
        using var browser = await Api.SignInAsync(Organization);
        using var response = await browser.GetAsync(
            $"/api/v1/orgs/{Organization.Id}/service-calls/export?format=Csv&language=en");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var file = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        foreach (var text in new[] { list.GetRawText(), opened.GetRawText(), file })
        {
            Assert.Contains("Lift", text, StringComparison.Ordinal);
            Assert.DoesNotContain(link.Code, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(link.Id.ToString(), text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(sendKey, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("guest/", text, StringComparison.OrdinalIgnoreCase);
        }
    }
}
