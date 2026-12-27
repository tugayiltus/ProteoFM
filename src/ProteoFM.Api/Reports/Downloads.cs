using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Modules.Reports;

namespace ProteoFM.Api.Reports;

internal static class Downloads
{
    /// <summary>Never kept by the browser, so every download asks for the rights again.</summary>
    public static FileContentHttpResult Download(this HttpContext http, ExportedFile file)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.File(file.Content, file.ContentType, file.Name);
    }
}
