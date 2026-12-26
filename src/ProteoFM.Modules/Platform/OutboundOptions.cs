namespace ProteoFM.Modules.Platform;

/// <summary>
/// Whether this installation may reach people and systems outside it. A restored copy starts paused (ADR-0033), so
/// that it never writes to people the original installation still serves.
/// </summary>
public sealed class OutboundOptions
{
    public const string Section = "Outbound";

    /// <summary>
    /// While this is true, events that would leave the installation wait in the outbox without using up attempts, and
    /// no identity provider is asked.
    /// </summary>
    public bool Paused { get; init; }
}
