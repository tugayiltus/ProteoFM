using System.Collections.Immutable;
using System.Text.Json.Serialization;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Procedures;

/// <param name="Code">Unique in the organization.</param>
/// <param name="SubSector">A free text that narrows the sector.</param>
/// <param name="AssetCategoryId">The kind of equipment that the procedure is made for.</param>
public sealed record NewProcedure(
    string Code, string Title, string? Description, BusinessSector? Sector, string? SubSector, Guid? AssetCategoryId,
    Guid? WorkTypeId);

/// <param name="Version">The version the change is based on.</param>
/// <param name="Code">Unique in the organization.</param>
/// <param name="SubSector">A free text that narrows the sector.</param>
/// <param name="AssetCategoryId">The kind of equipment that the procedure is made for.</param>
public sealed record ProcedureChange(
    [property: JsonRequired] int Version, string Code, string Title, string? Description, BusinessSector? Sector,
    string? SubSector, Guid? AssetCategoryId, Guid? WorkTypeId);

/// <param name="Code">Unique in the organization.</param>
/// <param name="Number">The published version to copy. Without it the draft is copied.</param>
public sealed record ProcedureCopy(string Code, string Title, int? Number);

/// <param name="Version">The version the change is based on.</param>
public sealed record ProcedureDraftChange(int Version, ProcedureDefinition Definition);

/// <param name="Answers">What a person could enter. Nothing of it is stored.</param>
public sealed record ProcedurePreview(ImmutableArray<ProcedureAnswer> Answers);

/// <summary>What the list of procedures is narrowed by.</summary>
/// <param name="IsPublished">Whether there is a published version. A person who only reads never sees one without.</param>
public sealed record ProcedureFilter(
    string? Search, BusinessSector? Sector, string? SubSector, Guid? AssetCategoryId, Guid? WorkTypeId, bool? IsActive,
    bool? IsPublished);

public sealed record ProcedureCategory(Guid Id, string Code, string Name);

/// <param name="IsActive">An archived procedure is not active. It stays as it is until it is brought back.</param>
/// <param name="PublishedNumber">The newest published version. Empty when there is none.</param>
/// <param name="Origin">Empty when it was not copied from a ready form.</param>
/// <param name="Version">Has to come back with the next change of the procedure or of its draft.</param>
public sealed record ProcedureItem(
    Guid Id, string Code, string Title, string Description, BusinessSector? Sector, string? SubSector,
    ProcedureCategory? AssetCategory, WorkTypeItem? WorkType, bool IsActive, int? PublishedNumber,
    ProcedureOrigin? Origin, int Version);

/// <summary>As much of a procedure as a person needs to begin an inspection with it.</summary>
/// <param name="Number">The newest published version.</param>
public sealed record InspectionProcedure(Guid Id, string Code, string Title, int Number);

/// <param name="Faults">What stands in the way of publishing.</param>
/// <param name="Version">Has to come back with the next change of the procedure or of its draft.</param>
public sealed record ProcedureDraft(
    ProcedureDefinition Definition, IReadOnlyList<ProcedureFault> Faults, int Version);

/// <param name="Title">The title at the moment of publishing.</param>
/// <param name="Description">The description at the moment of publishing.</param>
public sealed record PublishedProcedureItem(int Number, string Title, string Description, DateTimeOffset PublishedAt);

/// <param name="VersionId">Names this version when somebody asks for its translation.</param>
/// <param name="Title">The title at the moment of publishing.</param>
/// <param name="Description">The description at the moment of publishing.</param>
/// <param name="Files">The files that the fields refer to. Whoever reads the version can open them.</param>
public sealed record PublishedProcedureDetail(
    Guid VersionId, int Number, string Title, string Description, DateTimeOffset PublishedAt, ProcedureDefinition Definition,
    IReadOnlyList<FileItem> Files);
