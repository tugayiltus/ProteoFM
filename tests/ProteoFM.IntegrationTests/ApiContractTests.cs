using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

public sealed class ApiContractTests(DatabaseFixture database) : IDisposable
{
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    public void Dispose() => Directory.Delete(keys, recursive: true);

    /// <summary>Run <c>tools/api-types.sh</c> after a change of the API.</summary>
    [Fact]
    public async Task WebAppKnowsTheCurrentContract()
    {
        await using var api = new ApiHost(database, keys);
        var provider = api.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
        var document = await provider.GetOpenApiDocumentAsync(TestContext.Current.CancellationToken);
        var current = await document.SerializeAsJsonAsync(
            OpenApiSpecVersion.OpenApi3_1, TestContext.Current.CancellationToken) + "\n";

        await RepositoryFile.AssertCurrentAsync(
            "web/src/api/openapi.json", current, TestContext.Current.CancellationToken);
    }
}
