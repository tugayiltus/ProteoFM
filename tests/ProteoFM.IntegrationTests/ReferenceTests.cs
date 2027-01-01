using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Keeps <c>docs/reference</c> equal to the code. Run <c>tools/reference.sh</c> to write the files.</summary>
public sealed partial class ReferenceTests(DatabaseFixture database)
{
    private const string Notice = "Created by `tools/reference.sh`. Do not edit it by hand.";

    private const string ColumnsQuery =
        """
        SELECT n.nspname || '.' || c.relname,
               a.attname,
               format_type(a.atttypid, a.atttypmod),
               NOT a.attnotnull,
               EXISTS (SELECT 1 FROM pg_index i
                       WHERE i.indrelid = c.oid AND i.indisprimary AND a.attnum = ANY (i.indkey))
        FROM pg_class c
        JOIN pg_namespace n ON n.oid = c.relnamespace
        JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
        WHERE n.nspname IN ('platform', 'identity', 'org') AND c.relkind = 'r'
        ORDER BY n.nspname COLLATE "C", c.relname COLLATE "C", a.attnum
        """;

    private const string ForeignKeysQuery =
        """
        SELECT k.conrelid::regclass::text,
               k.confrelid::regclass::text,
               (SELECT string_agg(a.attname, ', ' ORDER BY x.position)
                FROM unnest(k.conkey) WITH ORDINALITY x (number, position)
                JOIN pg_attribute a ON a.attrelid = k.conrelid AND a.attnum = x.number)
        FROM pg_constraint k
        JOIN pg_namespace n ON n.oid = k.connamespace
        WHERE k.contype = 'f' AND n.nspname IN ('platform', 'identity', 'org')
        ORDER BY k.conrelid::regclass::text COLLATE "C", k.conname COLLATE "C"
        """;

    private const string RightsQuery =
        """
        SELECT coalesce(string_agg(p.name, ', ' ORDER BY p.position), 'nothing')
        FROM (VALUES (1, 'SELECT', 'read'), (2, 'INSERT', 'add'), (3, 'UPDATE', 'change')) p (position, privilege, name)
        WHERE has_any_column_privilege($1, $2, p.privilege)
        UNION ALL
        SELECT 'delete' WHERE has_table_privilege($1, $2, 'DELETE')
        """;

    private static readonly string[] TextsOfTheWebAppOnly = ["network", "unknown"];
    private static readonly string[] CodesForProvidersOnly = ["auth.logout_token_invalid"];
    private static readonly string[] SourceFolders = ["src/ProteoFM.Api", "src/ProteoFM.Modules"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DatabaseReferenceIsCurrent()
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.OwnerConnection);
        var columns = await ReadAsync(connection, ColumnsQuery, row => new Column(
            row.GetString(0), row.GetString(1), row.GetString(2), row.GetBoolean(3), row.GetBoolean(4)));
        var keys = await ReadAsync(connection, ForeignKeysQuery, row => new ForeignKey(
            row.GetString(0), row.GetString(1), row.GetString(2)));
        var notes = JsonSerializer.Deserialize<Dictionary<string, string>>(
            await File.ReadAllTextAsync(RepositoryFile.Locate("docs/reference/database-notes.json"), Token))!;
        var tables = columns.GroupBy(column => column.Table).ToList();
        var known = tables.Select(table => table.Key)
            .Concat(columns.Select(column => $"{column.Table}.{column.Name}")).ToHashSet();
        Assert.Empty(tables.Select(table => table.Key).Except(notes.Keys));
        Assert.Empty(notes.Keys.Except(known));

        var text = new StringBuilder("# Database\n\n").Append(Notice)
            .Append(" The notes come from `database-notes.json`.\n\n")
            .Append("All times are UTC. `version` counts changes and refuses an edit that is based on an old one. ")
            .Append("Forced row-level security limits every table to one organization or one person (ADR-0003). ")
            .Append("The tables belong to the role `proteofm_owner`, which only the migrator uses.\n\n")
            .Append("## Relationships\n\n```mermaid\nerDiagram\n");
        foreach (var (from, to) in keys.Select(key => (key.From, key.To)).Distinct())
        {
            text.Append(CultureInfo.InvariantCulture, $"  {Entity(to)} ||--o{{ {Entity(from)} : \"\"\n");
        }

        text.Append("```\n");
        foreach (var table in tables)
        {
            text.Append(CultureInfo.InvariantCulture, $"\n## {table.Key}\n\n{notes[table.Key]}\n\n")
                .Append(CultureInfo.InvariantCulture, $"API: {await RightsAsync(connection, "proteofm_api", table.Key)}. ")
                .Append(CultureInfo.InvariantCulture, $"Worker: {await RightsAsync(connection, "proteofm_worker", table.Key)}.\n\n")
                .Append("| Column | Type | Empty allowed | Note |\n| --- | --- | --- | --- |\n");
            foreach (var column in table)
            {
                var key = column.IsKey ? " (key)" : string.Empty;
                var note = notes.GetValueOrDefault($"{column.Table}.{column.Name}", string.Empty);
                text.Append(CultureInfo.InvariantCulture,
                    $"| `{column.Name}`{key} | {column.Type} | {(column.IsNullable ? "yes" : "no")} | {note} |\n");
            }

            foreach (var key in keys.Where(key => key.From == table.Key))
            {
                text.Append(CultureInfo.InvariantCulture, $"\n`{key.Columns}` refers to `{key.To}`.\n");
            }
        }

        await RepositoryFile.AssertCurrentAsync("docs/reference/database.md", text.ToString(), Token);
    }

    [Fact]
    public async Task PermissionReferenceIsCurrent()
    {
        var roles = Enum.GetValues<Role>();
        var text = new StringBuilder("# Roles and permissions\n\n").Append(Notice).Append("\n\n")
            .Append("A role is given for one facility or for the whole organization. ")
            .Append("Everything that is not marked is denied.\n\n")
            .Append(CultureInfo.InvariantCulture, $"| Permission | {string.Join(" | ", roles)} |\n")
            .Append(CultureInfo.InvariantCulture, $"| --- |{string.Concat(roles.Select(_ => " --- |"))}\n");
        foreach (var permission in Enum.GetValues<Permission>())
        {
            var marks = roles.Select(role =>
                AccessRules.IsAllowed([new Grant(role, FacilityId: null)], permission, facilityId: null) ? "yes" : "–");
            text.Append(CultureInfo.InvariantCulture, $"| `{permission}` | {string.Join(" | ", marks)} |\n");
        }

        await RepositoryFile.AssertCurrentAsync("docs/reference/permissions.md", text.ToString(), Token);
    }

    /// <summary>Every code of the API is in the error catalogue and has a text in the web app, and the reverse.</summary>
    [Fact]
    public async Task ErrorCatalogueIsComplete()
    {
        var catalogue = CatalogueRow()
            .Matches(await File.ReadAllTextAsync(RepositoryFile.Locate("docs/reference/errors.md"), Token))
            .ToDictionary(match => match.Groups["code"].Value, match => match.Groups["status"].Value);
        using var locale = JsonDocument.Parse(
            await File.ReadAllTextAsync(RepositoryFile.Locate("web/src/i18n/locales/en.json"), Token));
        var translated = locale.RootElement.GetProperty("problem").EnumerateObject()
            .Select(text => text.Name).Except(TextsOfTheWebAppOnly).Order(StringComparer.Ordinal);
        Assert.Equal(
            translated, catalogue.Keys.Except(CodesForProvidersOnly)
                .Select(code => code.Replace('.', '_')).Order(StringComparer.Ordinal));

        var statusOfKind = new Dictionary<string, string>
        {
            ["Invalid"] = "400",
            ["Forbidden"] = "403",
            ["NotFound"] = "404",
            ["Conflict"] = "409",
            ["Mismatch"] = "422",
            ["TooLarge"] = "413",
            ["Unavailable"] = "503",
            ["UnknownCaller"] = "401",
            ["TooFast"] = "429",
        };
        var sources = SourceFolders
            .SelectMany(folder => Directory.EnumerateFiles(
                RepositoryFile.Locate(folder), "*.cs", SearchOption.AllDirectories));
        var used = 0;
        foreach (var source in sources)
        {
            foreach (Match match in CodeInSource().Matches(await File.ReadAllTextAsync(source, Token)))
            {
                var status = match.Groups["status"] is { Success: true } number
                    ? number.Value : statusOfKind[match.Groups["kind"].Value];
                Assert.Contains(status, catalogue[match.Groups["code"].Value], StringComparison.Ordinal);
                used++;
            }
        }

        Assert.NotEqual(0, used);
    }

    [GeneratedRegex(@"^\| `(?<code>[a-z_.]+)` \| (?<status>[^|]+) \|", RegexOptions.Multiline)]
    private static partial Regex CatalogueRow();

    [GeneratedRegex(@"(RejectionKind\.(?<kind>\w+)|StatusCodes\.Status(?<status>\d+)\w+),\s*""(?<code>[a-z_.]+)""")]
    private static partial Regex CodeInSource();

    private static string Entity(string table) => table.Replace('.', '_');

    private static async Task<string> RightsAsync(NpgsqlConnection connection, string role, string table)
    {
        await using var command = new NpgsqlCommand(RightsQuery, connection);
        command.Parameters.AddWithValue(role);
        command.Parameters.AddWithValue(table);
        return string.Join(", ", await ReadAsync(command, row => row.GetString(0)));
    }

    private static async Task<List<T>> ReadAsync<T>(
        NpgsqlConnection connection, string query, Func<NpgsqlDataReader, T> read)
    {
        await using var command = new NpgsqlCommand(query, connection);
        return await ReadAsync(command, read);
    }

    private static async Task<List<T>> ReadAsync<T>(NpgsqlCommand command, Func<NpgsqlDataReader, T> read)
    {
        var rows = new List<T>();
        await using var reader = await command.ExecuteReaderAsync(Token);
        while (await reader.ReadAsync(Token))
        {
            rows.Add(read(reader));
        }

        return rows;
    }

    private sealed record Column(string Table, string Name, string Type, bool IsNullable, bool IsKey);

    private sealed record ForeignKey(string From, string To, string Columns);
}
