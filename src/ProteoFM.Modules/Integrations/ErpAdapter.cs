using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace ProteoFM.Modules.Integrations;

/// <summary>Asks an outside system for its records. Each real system needs an adapter and an approval of its own.</summary>
public interface IErpAdapter
{
    /// <summary>False when no system is set, so there is nobody to ask.</summary>
    bool IsReady { get; }

    /// <summary>All records of one system, in its own order. The caller takes what the connection may send.</summary>
    IAsyncEnumerable<NewInboxEvent> ReadAsync(string sourceSystem, CancellationToken cancellationToken);
}

/// <param name="SourceSystem">The system that the record is said to come from.</param>
public sealed record FakeErpRecord(
    [property: JsonRequired] string SourceSystem, [property: JsonRequired] NewInboxEvent Event);

/// <summary>Reads made up records from a file of the operator. It reaches no other computer.</summary>
public sealed class FakeErpAdapter(IOptions<IntegrationOptions> options) : IErpAdapter
{
    public bool IsReady => options.Value.FakeErpFile is not null;

    public async IAsyncEnumerable<NewInboxEvent> ReadAsync(
        string sourceSystem, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var line in File.ReadLinesAsync(options.Value.FakeErpFile!, cancellationToken))
        {
            var record = JsonSerializer.Deserialize<FakeErpRecord>(line, NewInboxEvent.Format)
                ?? throw new JsonException("A line of the file holds no record.");
            if (record.SourceSystem == sourceSystem)
            {
                yield return record.Event;
            }
        }
    }
}
