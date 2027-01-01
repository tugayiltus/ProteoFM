using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// The energy report over twelve channels that send a value every minute for ninety days, as long as samples are kept.
/// The limit of time is a guard against a plan that reads far too much, not a target. The measured figures go to the file
/// that <c>MEASUREMENTS</c> names, so that the log of a green run shows them.
/// Runs alone, because sweeps of other tests take the samples of every organization, and because they would slow it down.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class SampleSpeedTests(DatabaseFixture database) : ChannelTestBase(database)
{
    private const int Channels = 12;
    private const int Days = 90;
    private const int DaysOfReport = 7;
    private const int MinutesOfADay = 24 * 60;
    private const int MinutesOfReport = DaysOfReport * MinutesOfADay;
    private const int Minute = 60;

    // The counter of channel n goes up by n in each minute, so every channel has its own figure.
    private const string Fill =
        """
        INSERT INTO org.samples (tenant_id, channel_id, observed_at, value, quality, received_at)
        SELECT $1, given.id, $3::timestamptz + make_interval(mins => step), step * given.place, 'Good',
            $3::timestamptz + make_interval(mins => step)
        FROM unnest($2::uuid[]) WITH ORDINALITY AS given (id, place)
        CROSS JOIN generate_series(0, $4::int) AS step
        """;

    private static readonly TimeSpan TimeToFill = TimeSpan.FromMinutes(3);

    [Fact]
    public async Task TheSumsOfAWeekComeWellInsideTheTimeLimitOfACommand()
    {
        var today = Today;
        var (assets, channels) = await AddChannelsAsync();
        await using var owner = await DatabaseFixture.OpenAsync(Database.SuperuserConnection);
        try
        {
            Assert.Equal(
                Channels * ((Days * MinutesOfADay) + 1),
                await RunAsync(
                    owner, Fill, Organization.Id, channels, At(today.AddDays(-Days), 0).UtcDateTime, Days * MinutesOfADay));
            await RunAsync(owner, "ANALYZE org.samples");

            using var commands = new CommandWatcher("org.samples AS sample");
            var watch = Stopwatch.StartNew();
            var energy = await EnergyAsync(today.AddDays(-DaysOfReport), today.AddDays(-1));
            watch.Stop();

            AssertFigures(energy, assets);
            var command = Assert.Single(commands.Seen);
            var (rows, milliseconds) = await ExplainAsync(command);
            await TellAsync(string.Create(
                CultureInfo.InvariantCulture,
                $"Sums of samples: {Channels} channels, {Days} days, a value a minute; report of {DaysOfReport} days. "
                + $"Answer of the API {watch.ElapsedMilliseconds} ms, statement {milliseconds:F0} ms, "
                + $"{rows:F0} rows of org.samples read."));

            // The report itself needs the rows of its days, so fewer would mean that the plan was read wrongly.
            Assert.True(rows >= Channels * MinutesOfReport, $"{rows} rows");
            var limit = TimeSpan.FromSeconds(new NpgsqlConnectionStringBuilder(Database.ApiConnection).CommandTimeout / 2.0);
            Assert.True(watch.Elapsed < limit, $"{watch.Elapsed} is not inside {limit}.");
        }
        finally
        {
            await RunAsync(owner, "DELETE FROM org.samples WHERE tenant_id = $1", Organization.Id);
        }
    }

    private async Task<(Guid[] Assets, Guid[] Channels)> AddChannelsAsync()
    {
        var (assets, channels) = (new Guid[Channels], new Guid[Channels]);
        for (var index = 0; index < Channels; index++)
        {
            assets[index] = await AddAssetAsync($"LINE-{index + 1}");
            channels[index] = await AddChannelAsync(
                ChannelOf(await AddEnergyMeterAsync(assets[index]), $"line-{index + 1}", expected: Minute));
        }

        return (assets, channels);
    }

    private static void AssertFigures(JsonElement energy, Guid[] assets)
    {
        var rows = energy.GetProperty("assets").EnumerateArray()
            .ToDictionary(row => row.GetProperty("asset").GetProperty("id").GetGuid());
        Assert.Equal(Channels, rows.Count);
        for (var index = 0; index < Channels; index++)
        {
            AssertComplete(rows[assets[index]], MinutesOfReport * (index + 1));
        }

        AssertComplete(
            Assert.Single(energy.GetProperty("facilities").EnumerateArray()), MinutesOfReport * Channels * (Channels + 1) / 2);
    }

    private static void AssertComplete(JsonElement row, int use)
    {
        Assert.Equal((use, 0m), (NumberOf(row, "use"), NumberOf(row, "useInGaps")));
        Assert.Equal(0, row.GetProperty("gapSeconds").GetInt64());
        Assert.True(row.GetProperty("isComplete").GetBoolean());
    }

    private static async Task<int> RunAsync(NpgsqlConnection connection, string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection) { CommandTimeout = (int)TimeToFill.TotalSeconds };
        foreach (var value in values)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        return await command.ExecuteNonQueryAsync(Token);
    }

    /// <summary>Runs the statement of the product again, with its values and as the role of the API, and reads its plan.</summary>
    private async Task<(double Rows, double Milliseconds)> ExplainAsync(SeenCommand seen)
    {
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        var user = (Guid)(await Organization.ExecuteAsync(
            "SELECT user_id FROM identity.memberships WHERE tenant_id = $1 LIMIT 1", Organization.Id))!;
        await RunAsync(
            connection,
            "SELECT set_config('app.tenant_id', $1, true), set_config('app.user_id', $2, true), set_config('app.vendor_id', '', true)",
            $"{Organization.Id}", $"{user}");
        await using var command = new NpgsqlCommand($"EXPLAIN (ANALYZE, FORMAT JSON) {seen.Text}", connection, transaction);
        command.Parameters.AddRange(seen.Parameters.ToArray());
        using var plan = JsonDocument.Parse((string)(await command.ExecuteScalarAsync(Token))!);
        var root = plan.RootElement[0];
        return (RowsRead(root.GetProperty("Plan")), root.GetProperty("Execution Time").GetDouble());
    }

    /// <summary>What the scans of the samples gave and what they threw away, in each of their loops.</summary>
    private static double RowsRead(JsonElement node)
    {
        var below = node.TryGetProperty("Plans", out var children) ? children.EnumerateArray().Sum(RowsRead) : 0;
        if (!node.TryGetProperty("Relation Name", out var table) || table.GetString() != "samples")
        {
            return below;
        }

        string[] parts = ["Actual Rows", "Rows Removed by Filter", "Rows Removed by Index Recheck"];
        var rows = parts.Sum(part => node.TryGetProperty(part, out var count) ? count.GetDouble() : 0);
        return below + (rows * node.GetProperty("Actual Loops").GetDouble());
    }

    private static async Task TellAsync(string line)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        if (Environment.GetEnvironmentVariable("MEASUREMENTS") is { Length: > 0 } file)
        {
            await File.AppendAllTextAsync(file, line + Environment.NewLine, Token);
        }
    }

    private sealed record SeenCommand(string Text, IReadOnlyList<NpgsqlParameter> Parameters);

    /// <summary>Keeps the statements that the product sends to the database and that hold a text.</summary>
    private sealed class CommandWatcher : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private const string Source = "Microsoft.EntityFrameworkCore";

        private readonly string _text;
        private readonly List<IDisposable> _subscriptions = [];

        public CommandWatcher(string text)
        {
            _text = text;
            _subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));
        }

        public List<SeenCommand> Seen { get; } = [];

        public void OnNext(DiagnosticListener value)
        {
            if (value.Name == Source)
            {
                _subscriptions.Add(value.Subscribe(this));
            }
        }

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value.Key == RelationalEventId.CommandExecuted.Name
                && value.Value is CommandExecutedEventData { Command: var command }
                && command.CommandText.Contains(_text, StringComparison.Ordinal))
            {
                Seen.Add(new SeenCommand(command.CommandText, [.. Copies(command)]));
            }
        }

        public void OnCompleted()
        {
            // Listeners live as long as the process.
        }

        public void OnError(Exception error) => throw new InvalidOperationException("The statements cannot be watched.", error);

        public void Dispose()
        {
            foreach (var subscription in _subscriptions)
            {
                subscription.Dispose();
            }
        }

        private static IEnumerable<NpgsqlParameter> Copies(DbCommand command) =>
            command.Parameters.Cast<NpgsqlParameter>().Select(parameter => parameter.Clone());
    }
}
