using ProteoFM.Modules.Data;
using ProteoFM.Modules.Integrations;

namespace ProteoFM.Modules.Telemetry;

/// <summary>
/// For an outside system: brings the values of its channels, and checks them without keeping anything. The answer names no
/// machine and holds nothing that a machine could carry out.
/// </summary>
public sealed class SampleService(ProteoDbContext context, IntegrationAccess access, SampleIntake intake, MeterFeed feed)
{
    /// <summary>
    /// Keeps the good samples of a batch and names the reason for every other one. Batches of one organization wait for each
    /// other, so the same sample in two of them is found.
    /// </summary>
    public Task<SampleAnswer> ReceiveAsync(string? key, NewSamples request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return access.WriteAsync(key, IntegrationScope.SendSamples, async (connector, token) =>
        {
            var (channels, judged) = await JudgeAsync(connector, request, token);
            context.AddRange(judged.Added);
            await context.SaveChangesAsync(token);
            await feed.FeedAsync(connector, channels.SelectMany(rows => rows), judged.Added, token);
            return judged.Answer;
        }, cancellationToken);
    }

    /// <summary>Tells what would happen to a batch. It changes nothing.</summary>
    public Task<SampleAnswer> CheckAsync(string? key, NewSamples request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return access.ReadAsync(
            key, IntegrationScope.SendSamples,
            async (connector, token) => (await JudgeAsync(connector, request, token)).Judged.Answer, cancellationToken);
    }

    private async Task<(ILookup<string, KnownChannel> Channels, JudgedSamples Judged)> JudgeAsync(
        Connector connector, NewSamples request, CancellationToken cancellationToken)
    {
        request.Check();
        var channels = await intake.FindChannelsAsync(
            connector.SourceSystem, connector.FacilityIds, request, cancellationToken);
        return (channels, await intake.JudgeAsync(channels, request, cancellationToken));
    }
}
