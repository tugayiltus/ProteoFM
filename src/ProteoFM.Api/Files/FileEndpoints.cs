using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Files;

/// <summary>The body of an upload is the file itself. Its name is in the query and its type in the header.</summary>
internal static class FileEndpoints
{
    internal const string AnyType = "application/octet-stream";

    // The service refuses the types it does not know, with a code that the pages can explain.
    internal const string EveryType = "*/*";

    public static void MapFiles(this IEndpointRouteBuilder organization)
    {
        var assetFiles = organization.MapGroup("/assets/{id:guid}/files");
        assetFiles.MapGet("", ListAsync).WithName("ListAssetFiles");
        assetFiles.MapPost("", UploadAsync).WithName("UploadAssetFile")
            .Accepts<Stream>(EveryType);
        var locationFiles = organization.MapGroup("/locations/{id:guid}/files");
        locationFiles.MapGet("", ListLocationFilesAsync).WithName("ListLocationFiles");
        locationFiles.MapPost("", UploadLocationFileAsync).WithName("UploadLocationFile")
            .Accepts<Stream>(EveryType);
        organization.MapPost("/requests/mine/{id:guid}/files", UploadPhotoAsync).WithName("UploadRequestPhoto")
            .Accepts<Stream>(EveryType);
        organization.MapPost("/request-catalog/files", UploadAnswerFileAsync).WithName("UploadRequestAnswerFile")
            .Accepts<Stream>(EveryType);
        var workFiles = organization.MapGroup("/work-orders/{id:guid}/files");
        workFiles.MapGet("", ListWorkFilesAsync).WithName("ListWorkOrderFiles");
        workFiles.MapPost("", UploadWorkFileAsync).WithName("UploadWorkOrderFile")
            .Accepts<Stream>(EveryType);
        var partFiles = organization.MapGroup("/parts/{id:guid}/files");
        partFiles.MapGet("", ListPartFilesAsync).WithName("ListPartFiles");
        partFiles.MapPost("", UploadPartFileAsync).WithName("UploadPartFile")
            .Accepts<Stream>(EveryType);
        var procedureFiles = organization.MapGroup("/procedures/{id:guid}/files");
        procedureFiles.MapGet("", ListProcedureFilesAsync).WithName("ListProcedureFiles");
        procedureFiles.MapPost("", UploadProcedureFileAsync).WithName("UploadProcedureFile")
            .Accepts<Stream>(EveryType);
        procedureFiles.MapDelete("/{fileId:guid}", DeleteProcedureFileAsync).WithName("DeleteProcedureFile");
        organization.MapPost("/certificates/{id:guid}/versions/{versionId:guid}/files", UploadCertificateFileAsync)
            .WithName("UploadCertificateFile").Accepts<Stream>(EveryType);
        organization.MapPost("/environment-obligations/{id:guid}/documents/{documentId:guid}/files", UploadEnvironmentFileAsync)
            .WithName("UploadEnvironmentFile").Accepts<Stream>(EveryType);
        var files = organization.MapGroup("/files/{id:guid}");
        files.MapGet("/content", ReadContentAsync).WithName("GetFileContent")
            .Produces<Stream>(StatusCodes.Status200OK, AnyType);
        files.MapGet("/thumbnail", ReadThumbnailAsync).WithName("GetFileThumbnail")
            .Produces<Stream>(StatusCodes.Status200OK, AnyType);
        files.MapDelete("", DeleteAsync).WithName("DeleteFile").AllowAfterTrial();
        organization.MapPost("/settings/logo", UploadLogoAsync).WithName("UploadOrganizationLogo")
            .Accepts<Stream>(EveryType);
        organization.MapGet("/settings/logo", ReadLogoAsync).WithName("GetOrganizationLogo")
            .Produces<Stream>(StatusCodes.Status200OK, AnyType);
    }

    private static async Task<Ok<Page<FileItem>>> ListAsync(
        Guid id, HttpContext http, FileService files, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await files.ListForAssetAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<FileItem>> UploadAsync(
        Guid id, string name, HttpContext http, FileService files, CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        var root = $"/api/v1/orgs/{session.TenantId}";
        var created = await files.AddToAssetAsync(
            session, id, ReadUpload(http.Request, name), ReadKey(http.Request, $"UploadAssetFile:{id}", name),
            $"{root}/assets/{id}/files", cancellationToken);
        return TypedResults.Created($"{root}/files/{created.Id}/content", created);
    }

    private static async Task<Ok<Page<FileItem>>> ListLocationFilesAsync(
        Guid id, HttpContext http, FileService files, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await files.ListForLocationAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<FileItem>> UploadLocationFileAsync(
        Guid id, string name, HttpContext http, FileService files, CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        var root = $"/api/v1/orgs/{session.TenantId}";
        var created = await files.AddToLocationAsync(
            session, id, ReadUpload(http.Request, name), ReadKey(http.Request, $"UploadLocationFile:{id}", name),
            $"{root}/locations/{id}/files", cancellationToken);
        return TypedResults.Created($"{root}/files/{created.Id}/content", created);
    }

    private static async Task<Ok<Page<FileItem>>> ListPartFilesAsync(
        Guid id, HttpContext http, FileService files, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await files.ListForPartAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<FileItem>> UploadPartFileAsync(
        Guid id, string name, HttpContext http, FileService files, CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        var root = $"/api/v1/orgs/{session.TenantId}";
        var created = await files.AddToPartAsync(
            session, id, ReadUpload(http.Request, name), ReadKey(http.Request, $"UploadPartFile:{id}", name),
            $"{root}/parts/{id}/files", cancellationToken);
        return TypedResults.Created($"{root}/files/{created.Id}/content", created);
    }

    private static async Task<Created<FileItem>> UploadPhotoAsync(
        Guid id, string name, HttpContext http, FileService files, CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        var root = $"/api/v1/orgs/{session.TenantId}";
        var created = await files.AddToRequestAsync(
            session, id, ReadUpload(http.Request, name), ReadKey(http.Request, $"UploadRequestPhoto:{id}", name),
            $"{root}/requests/mine/{id}", cancellationToken);
        return TypedResults.Created($"{root}/files/{created.Id}/content", created);
    }

    private static async Task<Created<FileItem>> UploadAnswerFileAsync(
        string name, HttpContext http, FileService files, CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        var collection = $"/api/v1/orgs/{session.TenantId}/files";
        var created = await files.AddForAnswerAsync(
            session, ReadUpload(http.Request, name), ReadKey(http.Request, "UploadRequestAnswerFile", name), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}/content", created);
    }

    private static async Task<Ok<Page<FileItem>>> ListWorkFilesAsync(
        Guid id, HttpContext http, FileService files, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await files.ListForWorkAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<FileItem>> UploadWorkFileAsync(
        Guid id, string name, HttpContext http, FileService files, CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        var root = $"/api/v1/orgs/{session.TenantId}";
        var created = await files.AddToWorkAsync(
            session, id, ReadUpload(http.Request, name), ReadKey(http.Request, $"UploadWorkOrderFile:{id}", name),
            $"{root}/work-orders/{id}/files", cancellationToken);
        return TypedResults.Created($"{root}/files/{created.Id}/content", created);
    }

    private static async Task<Ok<Page<FileItem>>> ListProcedureFilesAsync(
        Guid id, HttpContext http, FileService files, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await files.ListForProcedureAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<FileItem>> UploadProcedureFileAsync(
        Guid id, string name, HttpContext http, FileService files, CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        var root = $"/api/v1/orgs/{session.TenantId}";
        var created = await files.AddToProcedureAsync(
            session, id, ReadUpload(http.Request, name), ReadKey(http.Request, $"UploadProcedureFile:{id}", name),
            $"{root}/procedures/{id}/files", cancellationToken);
        return TypedResults.Created($"{root}/files/{created.Id}/content", created);
    }

    private static async Task<NoContent> DeleteProcedureFileAsync(
        Guid id, Guid fileId, HttpContext http, FileService files, CancellationToken cancellationToken)
    {
        await files.DeleteFromProcedureAsync(http.GetSession(), id, fileId, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Created<FileItem>> UploadCertificateFileAsync(
        Guid id, Guid versionId, string name, HttpContext http, FileService files, CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        var root = $"/api/v1/orgs/{session.TenantId}";
        var created = await files.AddToCertificateAsync(
            session, id, versionId, ReadUpload(http.Request, name),
            ReadKey(http.Request, $"UploadCertificateFile:{versionId}", name), $"{root}/certificates/{id}", cancellationToken);
        return TypedResults.Created($"{root}/files/{created.Id}/content", created);
    }

    private static async Task<Created<FileItem>> UploadEnvironmentFileAsync(
        Guid id, Guid documentId, string name, HttpContext http, FileService files, CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        var root = $"/api/v1/orgs/{session.TenantId}";
        var created = await files.AddToEnvironmentDocumentAsync(
            session, id, documentId, ReadUpload(http.Request, name),
            ReadKey(http.Request, $"UploadEnvironmentFile:{documentId}", name), $"{root}/environment-obligations/{id}",
            cancellationToken);
        return TypedResults.Created($"{root}/files/{created.Id}/content", created);
    }

    private static async Task<Created<FileItem>> UploadLogoAsync(
        string name, HttpContext http, FileService files, CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        var location = $"/api/v1/orgs/{session.TenantId}/settings/logo";
        return TypedResults.Created(location, await files.SetLogoAsync(
            session, ReadUpload(http.Request, name), ReadKey(http.Request, "UploadOrganizationLogo", name), location,
            cancellationToken));
    }

    private static async Task<FileStreamHttpResult> ReadContentAsync(
        Guid id, HttpContext http, FileService files, CancellationToken cancellationToken) =>
        Send(http, await files.OpenAsync(http.GetSession(), id, isThumbnail: false, cancellationToken));

    private static async Task<FileStreamHttpResult> ReadThumbnailAsync(
        Guid id, HttpContext http, FileService files, CancellationToken cancellationToken) =>
        Send(http, await files.OpenAsync(http.GetSession(), id, isThumbnail: true, cancellationToken));

    private static async Task<FileStreamHttpResult> ReadLogoAsync(
        HttpContext http, FileService files, CancellationToken cancellationToken) =>
        Send(http, await files.OpenLogoAsync(http.GetSession(), cancellationToken));

    private static async Task<NoContent> DeleteAsync(
        Guid id, HttpContext http, FileService files, CancellationToken cancellationToken)
    {
        await files.DeleteAsync(http.GetSession(), id, cancellationToken);
        return TypedResults.NoContent();
    }

    internal static Upload ReadUpload(HttpRequest request, string name)
    {
        // The service counts too, because a body can come without its length.
        return request.ContentLength > FileService.LargestSize
            ? throw new RejectedException(RejectionKind.TooLarge, "file.too_large")
            : new Upload(name, request.ContentType, request.Body);
    }

    // The key is checked against the description of the file. Its content is too large to read twice.
    internal static WriteKey? ReadKey(HttpRequest request, string operation, string name) =>
        WriteKeys.Read(request, operation, new { name, request.ContentType, request.ContentLength });

    /// <summary>
    /// Always a download, so a file never runs as a page of this address, and never kept by the browser, so every
    /// view asks for the rights again.
    /// </summary>
    internal static FileStreamHttpResult Send(HttpContext http, FileContent file)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.Stream(file.Content, file.ContentType, file.Name);
    }
}
