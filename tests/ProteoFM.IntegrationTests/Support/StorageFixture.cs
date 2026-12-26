using System.Text;
using Amazon.Runtime;
using Amazon.S3;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>A real object store and a real image service, the same ones as in an installation.</summary>
public sealed class StorageFixture : IAsyncLifetime
{
    private const string Image = "chrislusf/seaweedfs:4.57";
    private const string Bucket = "proteofm";
    private const string KeyFile = "/etc/proteofm-storage.json";
    private const int Port = 8333;

    /// <summary>For processes that need no files. Nothing listens there.</summary>
    public static IReadOnlyDictionary<string, string?> Unreachable { get; } = new Dictionary<string, string?>
    {
        ["Storage:ServiceUrl"] = "http://127.0.0.1:9",
        ["Storage:Bucket"] = Bucket,
        ["Storage:AccessKey"] = "none",
        ["Storage:SecretKey"] = "none",
    };

    private readonly string accessKey = Guid.NewGuid().ToString("N");
    private readonly string secretKey = Guid.NewGuid().ToString("N");
    private readonly IContainer container;
    private ImageServer? images;
    private AmazonS3Client? client;

    public StorageFixture()
    {
        var keys = $$"""
            {"identities":[{"name":"test","credentials":[{"accessKey":"{{accessKey}}","secretKey":"{{secretKey}}"}],
            "actions":["Admin"]}]}
            """;
        container = new ContainerBuilder(Image)
            .WithCommand("server", "-dir=/data", "-volume.max=0", "-filer", "-s3", $"-s3.config={KeyFile}")
            .WithResourceMapping(Encoding.UTF8.GetBytes(keys), new FileInfo(KeyFile))
            .WithPortBinding(Port, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(
                request => request.ForPort(Port).ForPath("/healthz")))
            .Build();
    }

    public Dictionary<string, string?> Settings => new()
    {
        ["Storage:ServiceUrl"] = Address,
        ["Storage:Bucket"] = Bucket,
        ["Storage:AccessKey"] = accessKey,
        ["Storage:SecretKey"] = secretKey,
        [ImageServer.UrlSetting] = images!.Address,
    };

    private string Address => $"http://{container.Hostname}:{container.GetMappedPublicPort(Port)}";

    public async ValueTask InitializeAsync()
    {
        images = await ImageServer.StartAsync();
        await container.StartAsync();
        client = new AmazonS3Client(new BasicAWSCredentials(accessKey, secretKey), new AmazonS3Config
        {
            ServiceURL = Address,
            AuthenticationRegion = "us-east-1",
            ForcePathStyle = true,
        });
        await client.PutBucketAsync(Bucket);
    }

    public async ValueTask DisposeAsync()
    {
        client?.Dispose();
        await container.DisposeAsync();
        if (images is not null)
        {
            await images.DisposeAsync();
        }
    }

    /// <summary>Lists the objects of one organization.</summary>
    public async Task<IReadOnlyList<string>> ListAsync(Guid tenantId)
    {
        var found = await client!.ListObjectsV2Async(
            new() { BucketName = Bucket, Prefix = $"{tenantId}/" }, TestContext.Current.CancellationToken);
        return [.. (found.S3Objects ?? []).Select(item => item.Key)];
    }
}
