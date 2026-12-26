using System.Text.Json.Serialization;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Modules.Procedures;

/// <param name="Search">Every word has to stand in the title, the description, the code or the names of the marks.</param>
/// <param name="SuggestFor">A title. Only forms with one of its words are listed, the best match first.</param>
public sealed record GalleryFilter(
    string? Search, string? SuggestFor, BusinessSector? Sector, string? SubSector, string? EquipmentKind, string? WorkKind);

/// <param name="Key">What the list is narrowed by.</param>
/// <param name="Name">The name in the language of the answer.</param>
public sealed record GalleryMark(string Key, string Name);

/// <param name="Code">Tells two forms with the same title apart, in every version of the application.</param>
/// <param name="Version">Has to come back with a copy.</param>
/// <param name="WorkKind">The key of a kind of work that every organization starts with.</param>
public sealed record GalleryItem(
    string Code, int Version, BusinessSector Sector, GalleryMark SubSector, GalleryMark EquipmentKind, string WorkKind,
    string Title, string Description);

/// <param name="Language">The language of the texts. A copy takes the same one when it is sent along.</param>
public sealed record GalleryDetail(GalleryItem Form, string Language, ProcedureDefinition Definition);

/// <param name="Code">The code of the new procedure, unique in the organization.</param>
/// <param name="Version">The version of the ready form that the person has seen.</param>
/// <param name="Title">The title of the new procedure. Without it the title of the ready form.</param>
/// <param name="Language">The language of the copy. Without it the language of the person.</param>
public sealed record GalleryCopy(string Code, [property: JsonRequired] int Version, string? Title, string? Language);

/// <summary>From which ready form a procedure was copied.</summary>
/// <param name="Code">The code of the ready form.</param>
/// <param name="Version">Its version at the moment of the copy.</param>
public sealed record ProcedureOrigin(string Code, int Version);
