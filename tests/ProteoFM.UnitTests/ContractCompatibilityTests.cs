using System.Text.Json;

namespace ProteoFM.UnitTests;

public sealed class ContractCompatibilityTests
{
    private const string Contract = """
        {
          "paths": {
            "/items": {
              "get": {
                "parameters": [
                  { "name": "search", "in": "query", "schema": { "type": "string" } },
                  { "name": "state", "in": "query", "schema": { "$ref": "#/components/schemas/State" } }
                ],
                "responses": { "200": { "content": { "application/json": {
                  "schema": { "type": "array", "items": { "$ref": "#/components/schemas/Item" } } } } } }
              },
              "post": {
                "requestBody": { "required": true, "content": { "application/json": {
                  "schema": { "$ref": "#/components/schemas/NewItem" } } } },
                "responses": { "201": { "content": { "application/json": {
                  "schema": { "$ref": "#/components/schemas/Item" } } } }, "204": { } }
              }
            },
            "/items/{id}": {
              "delete": {
                "parameters": [{ "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }],
                "responses": { "204": { } }
              }
            }
          },
          "components": { "schemas": {
            "State": { "enum": ["Open", "Closed"] },
            "Person": { "type": "object", "required": ["name"], "properties": { "name": { "type": "string" } } },
            "Item": {
              "type": "object",
              "required": ["count", "owner", "state"],
              "properties": {
                "count": { "type": "integer", "format": "int32" },
                "owner": { "oneOf": [{ "type": "null" }, { "$ref": "#/components/schemas/Person" }] },
                "state": { "$ref": "#/components/schemas/State" },
                "parts": { "type": "array", "items": { "$ref": "#/components/schemas/Item" } }
              }
            },
            "NewItem": {
              "type": "object",
              "required": ["title"],
              "properties": { "title": { "type": "string" }, "note": { "type": ["null", "string"] } }
            }
          } }
        }
        """;

    /// <summary>
    /// <c>openapi.json</c> is the contract of the running API; <c>ApiContractTests</c> holds the two together. The
    /// baseline is a plain copy of it. After a break that was decided on purpose, and only then, renew it in the same
    /// commit with <c>cp web/src/api/openapi.json tests/openapi-baseline.json</c> and name the break in the message.
    /// Additions need no new copy, but only a new copy protects them.
    /// </summary>
    [Fact]
    public async Task TheContractKeepsWhatClientsKnow()
    {
        var changes = ContractChanges.Find(await ReadAsync("openapi-baseline.json"), await ReadAsync("openapi.json"));

        Assert.True(changes.Count == 0, "Clients that are in use would break:\n" + string.Join('\n', changes));
    }

    [Theory]
    [InlineData("\"/items/{id}\"", "\"/things/{id}\"", "/items/{id}: the path is gone")]
    [InlineData("\"delete\"", "\"patch\"", "DELETE /items/{id}: the operation is gone")]
    [InlineData("\"name\": \"search\"", "\"name\": \"text\"", "GET /items, query parameter search: the parameter is gone")]
    [InlineData(
        "\"name\": \"search\",", "\"name\": \"search\", \"required\": true,",
        "GET /items, query parameter search: the parameter is required now")]
    [InlineData(
        "\"parameters\": [{ \"name\": \"id\"",
        "\"parameters\": [{ \"name\": \"version\", \"in\": \"query\", \"required\": true, \"schema\": {} }, { \"name\": \"id\"",
        "DELETE /items/{id}, query parameter version: the parameter is required now")]
    [InlineData(
        "\"in\": \"query\", \"schema\": { \"type\": \"string\" }", "\"in\": \"query\", \"schema\": { \"type\": \"integer\" }",
        "GET /items, query parameter search: the type changed from string to integer")]
    [InlineData("\"Open\", \"Closed\"", "\"Open\", \"Done\"", "GET /items, query parameter state, State: the value Closed is gone")]
    [InlineData("\"count\": {", "\"number\": {", "GET /items, response 200[], Item.count: the field is gone")]
    [InlineData(
        "\"count\", \"owner\", \"state\"", "\"owner\", \"state\"",
        "GET /items, response 200[], Item.count: the field can be missing now")]
    [InlineData(
        "\"int32\"", "\"int64\"",
        "GET /items, response 200[], Item.count: the type changed from integer (int32) to integer (int64)")]
    [InlineData(
        "{ \"oneOf\": [{ \"type\": \"null\" }, { \"$ref\": \"#/components/schemas/Person\" }] }",
        "{ \"$ref\": \"#/components/schemas/Person\" }",
        "GET /items, response 200[], Item.owner: the type changed from null or object to object")]
    [InlineData(
        "\"properties\": { \"name\": { \"type\": \"string\" } }", "\"properties\": { \"name\": { \"type\": \"number\" } }",
        "GET /items, response 200[], Item.owner, Person.name: the type changed from string to number")]
    [InlineData(
        "[\"title\"]", "[\"title\", \"note\"]", "POST /items, request, NewItem.note: the field is required now")]
    [InlineData("\"note\": {", "\"remark\": {", "POST /items, request, NewItem.note: the field is gone")]
    [InlineData("\"201\"", "\"200\"", "POST /items, response 201: the response is gone")]
    [InlineData(
        "\"requestBody\": { \"required\": true, \"content\": { \"application/json\"",
        "\"requestBody\": { \"required\": true, \"content\": { \"text/csv\"",
        "POST /items, request: application/json is gone")]
    public void ABreakIsNamed(string part, string replacement, string expected) =>
        Assert.Contains(expected, ChangesAfter(part, replacement));

    [Fact]
    public void ABodyThatIsRequiredNowIsNamed()
    {
        var optional = Changed("\"requestBody\": { \"required\": true,", "\"requestBody\": {");

        Assert.Equal(["POST /items, request: the body is required now"], ContractChanges.Find(optional, Parse(Contract)));
    }

    [Theory]
    [InlineData("\"/items/{id}\"", "\"/things\": { \"get\": { \"responses\": { \"200\": { } } } }, \"/items/{id}\"")]
    [InlineData("\"delete\"", "\"get\": { \"responses\": { \"200\": { } } }, \"delete\"")]
    [InlineData("{ \"name\": \"search\"", "{ \"name\": \"page\", \"in\": \"query\", \"schema\": { \"type\": \"integer\" } }, { \"name\": \"search\"")]
    [InlineData("\"Open\", \"Closed\"", "\"Open\", \"Paused\", \"Closed\"")]
    [InlineData("\"count\": {", "\"color\": { \"type\": \"string\" }, \"count\": {")]
    [InlineData("\"count\", \"owner\", \"state\"", "\"count\", \"owner\", \"state\", \"parts\"")]
    [InlineData("\"note\": {", "\"color\": { \"type\": \"string\" }, \"note\": {")]
    [InlineData("\"201\": {", "\"200\": { }, \"201\": {")]
    public void AnAdditionIsNoBreak(string part, string replacement) => Assert.Empty(ChangesAfter(part, replacement));

    [Fact]
    public void TheSameNumberOfPathsAndFieldsHidesNothing()
    {
        var changed = Parse(Contract
            .Replace("\"/items/{id}\"", "\"/things/{id}\"", StringComparison.Ordinal)
            .Replace("\"note\": {", "\"remark\": {", StringComparison.Ordinal));

        Assert.Equal(
            ["POST /items, request, NewItem.note: the field is gone", "/items/{id}: the path is gone"],
            ContractChanges.Find(Parse(Contract), changed));
    }

    private static IReadOnlyList<string> ChangesAfter(string part, string replacement) =>
        ContractChanges.Find(Parse(Contract), Changed(part, replacement));

    private static JsonElement Changed(string part, string replacement)
    {
        Assert.Contains(part, Contract, StringComparison.Ordinal);
        return Parse(Contract.Replace(part, replacement, StringComparison.Ordinal));
    }

    private static JsonElement Parse(string text) => JsonSerializer.Deserialize<JsonElement>(text);

    private static async Task<JsonElement> ReadAsync(string name) => Parse(
        await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, name), TestContext.Current.CancellationToken));
}
