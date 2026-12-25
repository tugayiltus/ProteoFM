using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Importing;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Importing;

/// <summary>Describes the form for the contract. The handler reads the form itself, to keep its limits.</summary>
/// <param name="File">The CSV file.</param>
/// <param name="Kind">What the rows are.</param>
/// <param name="FacilityId">The site that the rows belong to.</param>
/// <param name="Mapping">A JSON list of <c>header</c> and <c>field</c>. A field of null leaves the column out.</param>
internal sealed record ImportForm(IFormFile File, ImportKind Kind, Guid FacilityId, string? Mapping);

internal static class ImportEndpoints
{
    private const string Csv = "text/csv";
    private const string DefaultLanguage = "en";
    private const int BodyPartBytes = 64 * 1024;

    public static void MapImports(this IEndpointRouteBuilder organization)
    {
        var imports = organization.MapGroup("/imports");
        imports.MapGet("/templates/{kind}", GetTemplateAsync).WithName("GetImportTemplate")
            .Produces<string>(contentType: Csv);
        imports.MapPost("/preview", PreviewAsync).WithName("PreviewImport")
            .Accepts<ImportForm>("multipart/form-data")
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        imports.MapGet("/{id:guid}", GetAsync).WithName("GetImport");
        imports.MapGet("/{id:guid}/errors", GetErrorsAsync).WithName("GetImportErrors")
            .Produces<string>(contentType: Csv);
        imports.MapPost("/{id:guid}/apply", ApplyAsync).WithName("ApplyImport");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/imports";

    private static async Task<FileContentHttpResult> GetTemplateAsync(
        ImportKind kind, HttpContext http, ImportService imports, CancellationToken cancellationToken) =>
        Send(http, await imports.WriteTemplateAsync(http.GetSession(), kind, cancellationToken), $"{kind}.csv");

    private static async Task<Results<Created<ImportDetails>, Ok<ImportDetails>, ProblemHttpResult>> PreviewAsync(
        HttpContext http, ImportService imports, ImportFileLimit limit, IOptions<ImportOptions> options,
        CancellationToken cancellationToken)
    {
        var active = http.GetSession();
        if (!limit.TryEnter(active.UserId))
        {
            http.Response.Headers.RetryAfter =
                ImportFileLimit.Window.TotalSeconds.ToString(CultureInfo.InvariantCulture);
            return ApiProblem.Create(StatusCodes.Status429TooManyRequests, "rate_limited");
        }

        await imports.RequirePreviewAsync(active, cancellationToken);
        var file = await ReadFileAsync(http, options.Value, cancellationToken);
        var (details, isNew) = await imports.PreviewAsync(active, file, cancellationToken);
        return Answer(http, details, isNew);
    }

    private static async Task<Ok<ImportDetails>> GetAsync(
        Guid id, HttpContext http, ImportService imports, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await imports.ReadAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<FileContentHttpResult> GetErrorsAsync(
        Guid id, HttpContext http, ImportService imports, CancellationToken cancellationToken,
        string language = DefaultLanguage) =>
        Send(http, await imports.WriteErrorsAsync(http.GetSession(), id, language, cancellationToken), "errors.csv");

    private static async Task<Results<Created<ImportDetails>, Ok<ImportDetails>, ProblemHttpResult>> ApplyAsync(
        Guid id, VersionBody body, HttpContext http, ImportService imports, CancellationToken cancellationToken)
    {
        var (details, isNew) = await imports.ApplyAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"ApplyImport:{id}", body),
            Collection(http), cancellationToken);
        return Answer(http, details, isNew);
    }

    private static Results<Created<ImportDetails>, Ok<ImportDetails>, ProblemHttpResult> Answer(
        HttpContext http, ImportDetails details, bool isNew) => isNew
        ? TypedResults.Created($"{Collection(http)}/{details.Id}", details)
        : TypedResults.Ok(details);

    private static async Task<ImportFile> ReadFileAsync(
        HttpContext http, ImportOptions options, CancellationToken cancellationToken)
    {
        if (!http.Request.HasFormContentType)
        {
            throw Invalid();
        }

        if (http.Request.ContentLength > options.LargestRequestBytes)
        {
            throw TooLarge();
        }

        // A body can come without its length.
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = options.LargestRequestBytes;
        }

        http.Request.Body = await ReadBodyAsync(http.Request.Body, options.LargestRequestBytes, cancellationToken);
        IFormCollection form;
        try
        {
            // The file stays in memory, so that no copy with personal data is left on a disk.
            form = await http.Request.ReadFormAsync(
                new FormOptions
                {
                    MemoryBufferThreshold = options.LargestRequestBytes,
                    MultipartBodyLengthLimit = options.LargestRequestBytes,
                },
                cancellationToken);
        }
        catch (Exception error) when (error is InvalidDataException or IOException)
        {
            // The body has ended already, so an error of the stream means that the form is not complete.
            throw Invalid();
        }

        if (form.Files is not [{ Name: "file" } file])
        {
            throw Refuse("file");
        }

        if (file.Length > options.LargestFileBytes)
        {
            throw TooLarge();
        }

        var kind = Array.Find(
            Enum.GetValues<ImportKind>(),
            value => value.ToString().Equals(form["kind"], StringComparison.OrdinalIgnoreCase));
        if (!kind.ToString().Equals(form["kind"], StringComparison.OrdinalIgnoreCase))
        {
            throw Refuse("kind");
        }

        if (!Guid.TryParse(form["facilityId"], out var facilityId))
        {
            throw Refuse("facilityId");
        }

        using var content = new MemoryStream((int)file.Length);
        await file.CopyToAsync(content, cancellationToken);
        return new ImportFile(kind, facilityId, content.ToArray(), ReadChoices(form["mapping"]));
    }

    /// <summary>Counts what arrives, because neither the client nor every server says that a body is too long.</summary>
    private static async Task<MemoryStream> ReadBodyAsync(Stream body, int limit, CancellationToken cancellationToken)
    {
        var content = new MemoryStream();
        var part = new byte[BodyPartBytes];
        try
        {
            while (await body.ReadAsync(part, cancellationToken) is > 0 and var count)
            {
                if (content.Length + count > limit)
                {
                    throw TooLarge();
                }

                await content.WriteAsync(part.AsMemory(0, count), cancellationToken);
            }
        }
        catch (BadHttpRequestException error) when (error.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            throw TooLarge();
        }

        content.Position = 0;
        return content;
    }

    private static List<ColumnChoice> ReadChoices(string? mapping)
    {
        if (string.IsNullOrWhiteSpace(mapping))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<ColumnChoice>>(mapping, JsonSerializerOptions.Web)
                ?? throw Refuse("mapping");
        }
        catch (JsonException)
        {
            throw Refuse("mapping");
        }
    }

    private static RejectedException Refuse(string field) => new(RejectionKind.Invalid, "validation.failed")
    {
        Errors = new Dictionary<string, string[]> { [field] = ["not_supported"] },
    };

    private static RejectedException Invalid() => new(RejectionKind.Invalid, "import.file_invalid");

    private static RejectedException TooLarge() => new(RejectionKind.TooLarge, "import.file_too_large");

    /// <summary>Always a download that the browser does not keep.</summary>
    private static FileContentHttpResult Send(HttpContext http, byte[] content, string name)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.File(content, $"{Csv}; charset=utf-8", name);
    }
}
