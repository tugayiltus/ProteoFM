using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Files;

/// <summary>
/// Keeps the content of files. Every method refuses with <c>storage.unavailable</c> while the store cannot be used.
/// </summary>
public interface IObjectStorage
{
    Task PutAsync(string key, byte[] content, string contentType, CancellationToken cancellationToken);

    /// <summary>Returns null when there is no such object.</summary>
    Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken);

    /// <summary>Succeeds when there is no such object, so it can be repeated.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken);

    /// <summary>Reads one page of all objects. The position comes from the page before.</summary>
    Task<StoredObjectPage> ListAsync(string? position, CancellationToken cancellationToken);
}

/// <param name="Next">The position of the next page, or null after the last one.</param>
public sealed record StoredObjectPage(IReadOnlyList<StoredObject> Objects, string? Next);

public sealed record StoredObject(string Key, DateTimeOffset ChangedAt);

/// <summary>Uses any service with the S3 interface.</summary>
internal sealed partial class S3ObjectStorage(IOptions<StorageOptions> options, ILogger<S3ObjectStorage> logger)
    : IObjectStorage, IDisposable
{
    // SeaweedFS accepts any region, but the signature needs one.
    private const string Region = "us-east-1";
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    private readonly AmazonS3Client client = CreateClient(options.Value);
    private readonly string bucket = options.Value.Bucket;

    public Task PutAsync(string key, byte[] content, string contentType, CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            using var stream = new MemoryStream(content, writable: false);
            await client.PutObjectAsync(
                new PutObjectRequest
                {
                    BucketName = bucket,
                    Key = key,
                    ContentType = contentType,
                    InputStream = stream,
                    UseChunkEncoding = false,
                },
                cancellationToken);
            return true;
        }, cancellationToken);

    public Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken) =>
        GuardAsync<Stream?>(async () =>
        {
            try
            {
                return (await client.GetObjectAsync(bucket, key, cancellationToken)).ResponseStream;
            }
            catch (AmazonS3Exception error) when (error.StatusCode == HttpStatusCode.NotFound)
            {
                LogMissing(logger, key);
                return null;
            }
        }, cancellationToken);

    public Task DeleteAsync(string key, CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            await client.DeleteObjectAsync(bucket, key, cancellationToken);
            return true;
        }, cancellationToken);

    public Task<StoredObjectPage> ListAsync(string? position, CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            var page = await client.ListObjectsV2Async(
                new ListObjectsV2Request { BucketName = bucket, ContinuationToken = position }, cancellationToken);

            // An object without a time counts as new, so that nothing is deleted by mistake.
            return new StoredObjectPage(
                [.. (page.S3Objects ?? []).Select(item => new StoredObject(
                    item.Key, item.LastModified?.ToUniversalTime() ?? DateTimeOffset.MaxValue))],
                page.IsTruncated == true ? page.NextContinuationToken : null);
        }, cancellationToken);

    public void Dispose() => client.Dispose();

    private static AmazonS3Client CreateClient(StorageOptions options)
    {
        var (accessKey, secretKey) = options.ReadKeys();
        return new AmazonS3Client(new BasicAWSCredentials(accessKey, secretKey), new AmazonS3Config
        {
            ServiceURL = options.ServiceUrl,
            AuthenticationRegion = Region,
            ForcePathStyle = true,
            ConnectTimeout = ConnectTimeout,
            Timeout = RequestTimeout,
            MaxErrorRetry = 1,
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
        });
    }

    private async Task<T> GuardAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        try
        {
            return await work();
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && error
            is AmazonServiceException or AmazonClientException or HttpRequestException or IOException
                or OperationCanceledException or TimeoutException)
        {
            LogOutage(logger, error);
            throw new RejectedException(RejectionKind.Unavailable, "storage.unavailable");
        }
    }

    [LoggerMessage(LogLevel.Error, "The object store could not be used.")]
    private static partial void LogOutage(ILogger logger, Exception error);

    [LoggerMessage(LogLevel.Error, "The object {Key} is missing in the object store.")]
    private static partial void LogMissing(ILogger logger, string key);
}
