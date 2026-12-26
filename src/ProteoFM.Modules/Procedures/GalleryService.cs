using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Procedures;

/// <summary>
/// Shows the ready forms and copies them into the library. Whoever reads the library reads them, and whoever writes the
/// library copies them.
/// </summary>
public sealed class GalleryService(ProcedureGallery gallery, ProcedureService procedures)
{
    public async Task<Page<GalleryItem>> ListAsync(
        ActiveSession active, GalleryFilter filter, string? language, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        await procedures.RequireReaderAsync(active, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("search", filter.Search, Lengths.Name);
        errors.CheckOptionalText("suggestFor", filter.SuggestFor, Lengths.Name);
        errors.CheckOptionalLanguage("language", language);
        RejectedException.ThrowIfAny(errors);
        return gallery.List(filter, active.LanguageFor(language), page);
    }

    public async Task<GalleryDetail> GetAsync(
        ActiveSession active, string code, string? language, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        await procedures.RequireReaderAsync(active, cancellationToken);
        var form = gallery.Get(code);
        var chosen = active.LanguageFor(language);
        return new GalleryDetail(
            ProcedureGallery.Describe(form, chosen), chosen, form.Texts[chosen].Procedure.Definition);
    }

    /// <summary>
    /// Says what the ready form asks for after these answers. Stores nothing. The answer holds no text, so it is the same in
    /// every language.
    /// </summary>
    public async Task<ProcedureEvaluation> PreviewAsync(
        ActiveSession active, string code, ProcedurePreview preview, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        await procedures.RequireReaderAsync(active, cancellationToken);
        var form = gallery.Get(code);
        return ProcedureEvaluator.Evaluate(
            form.Texts[Languages.Default].Procedure, ProcedureService.AnswersOf(preview));
    }

    public async Task<ProcedureItem> CopyAsync(
        ActiveSession active, string code, GalleryCopy copy, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        await procedures.RequireWriterAsync(active, cancellationToken);
        return await procedures.CopyReadyFormAsync(active, gallery.Get(code), copy, key, collection, cancellationToken);
    }
}
