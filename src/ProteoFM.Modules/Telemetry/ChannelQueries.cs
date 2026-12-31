using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Telemetry;

internal static class ChannelQueries
{
    /// <summary>The channel that counts for a meter now. Null while the meter has none.</summary>
    public static Task<Guid?> FindCountingAsync(
        this ProteoDbContext context, Guid meterId, CancellationToken cancellationToken) =>
        context.ChannelChoices.Where(row => row.MeterId == meterId).OrderByDescending(row => row.ValidFrom)
            .ThenByDescending(row => row.Id).Select(row => (Guid?)row.ChannelId).FirstOrDefaultAsync(cancellationToken);

    /// <summary>The channels that count for their meters now.</summary>
    public static IQueryable<Channel> CountingChannels(this ProteoDbContext context) =>
        context.Channels.Where(row => row.Id == context.ChannelChoices.Where(choice => choice.MeterId == row.MeterId)
            .OrderByDescending(choice => choice.ValidFrom).ThenByDescending(choice => choice.Id)
            .Select(choice => choice.ChannelId).FirstOrDefault());
}
