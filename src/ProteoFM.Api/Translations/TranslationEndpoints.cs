using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Translations;

namespace ProteoFM.Api.Translations;

internal static class TranslationEndpoints
{
    public static void MapTranslations(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/settings/translations", ReadSettingsAsync).WithName("GetTranslationSettings");
        organization.MapPut("/settings/translations", UpdateSettingsAsync).WithName("UpdateTranslationSettings");
        organization.MapGet("/settings/translations/glossary", ReadGlossaryAsync).WithName("GetTranslationGlossary");
        organization.MapPost("/settings/translations/glossary", PublishGlossaryAsync).WithName("PublishTranslationGlossary");
        organization.MapPost("/translations/read", ReadAsync).WithName("ReadTranslations").AllowAfterTrial();
        organization.MapPost("/translations/{translationId:guid}/retry", RetryAsync).WithName("RetryTranslation");
        organization.MapGet("/translations/review", ListForReviewAsync).WithName("ListTranslationsForReview");
        organization.MapPost("/translations/{translationId:guid}/approve", ApproveAsync).WithName("ApproveTranslation");
    }

    private static async Task<Ok<TranslationSettingsItem>> ReadSettingsAsync(
        HttpContext http, TranslationSettingsService settings, CancellationToken cancellationToken) =>
        TypedResults.Ok(await settings.ReadAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<TranslationSettingsItem>> UpdateSettingsAsync(
        TranslationSettingsChange request, HttpContext http, TranslationSettingsService settings,
        CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        return TypedResults.Ok(await settings.UpdateAsync(
            session, request, WriteKeys.Read(http.Request, "UpdateTranslationSettings", request),
            $"/api/v1/orgs/{session.TenantId}/settings/translations", cancellationToken));
    }

    private static async Task<Ok<Glossary>> ReadGlossaryAsync(
        HttpContext http, TranslationSettingsService settings, CancellationToken cancellationToken) =>
        TypedResults.Ok(await settings.ReadGlossaryAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<Glossary>> PublishGlossaryAsync(
        GlossaryChange request, HttpContext http, TranslationSettingsService settings, CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        return TypedResults.Ok(await settings.PublishGlossaryAsync(
            session, request, WriteKeys.Read(http.Request, "PublishTranslationGlossary", request),
            $"/api/v1/orgs/{session.TenantId}/settings/translations/glossary", cancellationToken));
    }

    private static async Task<Ok<IReadOnlyList<TranslationItem>>> ReadAsync(
        TranslationReading request, HttpContext http, TranslationService translations, CancellationToken cancellationToken) =>
        TypedResults.Ok(await translations.ReadAsync(http.GetSession(), request, cancellationToken));

    private static async Task<Ok<TranslationItem>> RetryAsync(
        Guid translationId, VersionBody request, HttpContext http, TranslationService translations,
        CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        return TypedResults.Ok(await translations.RetryAsync(
            session, translationId, request.Version,
            WriteKeys.Read(http.Request, $"RetryTranslation:{translationId}", request),
            $"/api/v1/orgs/{session.TenantId}/translations/read", cancellationToken));
    }

    private static async Task<Ok<IReadOnlyList<TranslationItem>>> ListForReviewAsync(
        HttpContext http, TranslationService translations, CancellationToken cancellationToken) =>
        TypedResults.Ok(await translations.ListForReviewAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<TranslationItem>> ApproveAsync(
        Guid translationId, TranslationApproval request, HttpContext http, TranslationService translations,
        CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        return TypedResults.Ok(await translations.ApproveAsync(
            session, translationId, request, WriteKeys.Read(http.Request, $"ApproveTranslation:{translationId}", request),
            $"/api/v1/orgs/{session.TenantId}/translations/review", cancellationToken));
    }
}
