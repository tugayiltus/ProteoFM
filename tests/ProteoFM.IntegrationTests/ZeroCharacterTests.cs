using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>PostgreSQL refuses a text with a zero character. A person gets a refusal of the field and not an internal error.</summary>
public sealed class ZeroCharacterTests(DatabaseFixture database) : IAsyncLifetime
{
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private OrganizationClient admin = null!;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        admin = new OrganizationClient(await api.SignInAsync(organization), organization);
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task EveryListRefusesSuchASearch()
    {
        string[] lists =
        [
            "approvals", "locations", "members", "invitations", "join-requests", "departments", "teams", "asset-categories",
            "assets", "assets/lookup", "assets/critical", "request-categories", "closure-codes", "work-order-templates",
            "procedures", "procedure-gallery", "work-types", "requests/locations", "work-orders",
        ];

        foreach (var list in lists)
        {
            var answer = await admin.GetAsync($"{list}?search=a%00b");

            Assert.True(answer.Status == HttpStatusCode.BadRequest, $"{list}: {answer.Status}");
            Assert.Equal(["search"], answer.Fields);
        }

        var assignees = await admin.GetAsync($"work-orders/assignees?facilityId={organization.FacilityId}&search=a%00b");
        Assert.Equal(HttpStatusCode.BadRequest, assignees.Status);
    }

    [Fact]
    public async Task ATextIsRefusedWithTheNameOfItsField()
    {
        const string Text = "a\0b";

        var department = await admin.PostAsync("departments", new { code = "D-1", name = Text });
        var created = await admin.PostAsync("asset-categories", new { code = "C-1", name = "Pumps" });
        var category = await admin.PutAsync($"asset-categories/{created.Id}/attributes", new
        {
            version = created.Version,
            attributes = new object[]
            {
                new { key = "power", group = "Physical", label = "Power", type = "Number", unit = Text },
                new { key = "shape", group = "Physical", label = "Shape", type = "Choice", options = new[] { Text } },
            },
        });

        var procedure = await admin.PostAsync("procedures", new { code = "P-1", title = "Pump", subSector = Text });
        var provider = await admin.PostAsync("auth-providers", new
        {
            kind = "Oidc",
            name = Text,
            settings = new { oidc = new { issuer = "https://login.example.test", clientId = Text } },
            secret = "x",
        });

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), department.Refusal);
        Assert.Equal(["subSector"], procedure.Fields);
        Assert.Contains("name", provider.Fields);
        Assert.Contains("settings.oidc.clientId", provider.Fields);
        Assert.Equal(["name"], department.Fields);
        Assert.Equal(["attributes[0].unit", "attributes[1].options"], category.Fields.Order(StringComparer.Ordinal));
    }
}
