using System.ComponentModel.DataAnnotations;

namespace ProteoFM.Modules.Integrations;

/// <summary>What the operator sets for outside systems.</summary>
public sealed class IntegrationOptions
{
    public const string Section = "Integrations";

    /// <summary>What one key can ask for in a minute, on each server.</summary>
    [Range(1, int.MaxValue)]
    public int RequestsPerMinute { get; set; } = 120;

    /// <summary>How many failed entries of one system may wait before new ones are held back.</summary>
    [Range(1, int.MaxValue)]
    public int MostFailedEvents { get; set; } = 100;

    /// <summary>After so many hours a stock figure of an outside system is shown as old.</summary>
    [Range(1, int.MaxValue)]
    public int StockIsOldAfterHours { get; set; } = 24;

    /// <summary>A file with made up records in place of a real system, one JSON object in each line. Without it nothing is asked.</summary>
    public string? FakeErpFile { get; set; }

    /// <summary>A file that is the ledger in place of a real system. Without it no cost leaves the product.</summary>
    public string? FakeLedgerFile { get; set; }

    /// <summary>The made up ledger takes no expense of this day or an earlier one.</summary>
    public DateOnly? FakeLedgerClosedUntil { get; set; }
}
