using System.Net;

using Npgsql;

using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>The server alone says when an inspection is complete, and keeps it as it was handed in.</summary>
public sealed class InspectionHandInTests(DatabaseFixture database, StorageFixture storage)
    : InspectionFileTestBase(database, storage), IClassFixture<StorageFixture>
{
    [Fact]
    public async Task AFailedItemNeedsItsPhoto()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField()));

        var empty = await StepAsync(Technician.Client, id, "submit");
        await AnswerAsync(id, YesNo(Seal, false), Seal);
        var refused = await StepAsync(Technician.Client, id, "submit");
        var piece = await AddAsync(id, Seal);
        var handedIn = await StepAsync(Technician.Client, id, "submit");

        Assert.Equal(Incomplete, empty.Refusal);
        Assert.Equal("Missing", FaultOf(empty));
        Assert.Equal(Incomplete, refused.Refusal);
        Assert.Equal("PhotoMissing", FaultOf(refused));
        Assert.Equal(HttpStatusCode.OK, handedIn.Status);
        var item = handedIn.Body.GetProperty("item");
        Assert.Equal("HandedIn", TextOf(item, "status"));
        Assert.Equal(0m, item.GetProperty("score").GetDecimal());
        Assert.True(item.GetProperty("isNonconforming").GetBoolean());
        Assert.True(item.GetProperty("handedInAt").GetDateTimeOffset() >= item.GetProperty("startedAt").GetDateTimeOffset());
        Assert.Equal(IdOf(piece), IdOf(EvidenceOf(handedIn.Body).Single()));
    }

    [Fact]
    public async Task AMissingSignatureKeepsItOpen()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField(), MediaField("signature", Signature, isRequired: true)));
        await AnswerAsync(id, YesNo(Seal, true), Seal);

        var missing = await StepAsync(Technician.Client, id, "submit");
        var piece = IdOf(await AddAsync(id, Signature));
        var undeclared = await StepAsync(Technician.Client, id, "submit");
        var stillOpen = TextOf((await ReadInspectionAsync(id)).GetProperty("item"), "status");
        await SignAsync(Technician.Client, id, piece, 1);

        Assert.Equal(Incomplete, missing.Refusal);
        Assert.Equal(Incomplete, undeclared.Refusal);
        Assert.Equal("Open", stillOpen);
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(Technician.Client, id, "submit")).Status);
    }

    [Fact]
    public async Task NothingChangesAfterwards()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField()));
        await AnswerAsync(id, YesNo(Seal, true), Seal);
        var piece = IdOf(await AddAsync(id, Seal));
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(Technician.Client, id, "submit")).Status);
        var before = (await ReadInspectionAsync(id)).GetRawText();

        Assert.Equal(NotOpen, (await AnswerAsync(Technician.Client, id, Seal, 1, YesNo(Seal, false))).Refusal);
        Assert.Equal(NotOpen, (await SendAsync(Technician.Client, id, Seal, TestImages.Photo())).Refusal);
        Assert.Equal(NotOpen, (await Technician.Client.DeleteAsync($"{Inspections}/{id}/evidence/{piece}")).Refusal);
        Assert.Equal(NotOpen, (await StepAsync(Technician.Client, id, "submit")).Refusal);
        Assert.Equal(NotOpen, (await CancelAsync(Admin, id)).Refusal);
        Assert.Equal(before, (await ReadInspectionAsync(id)).GetRawText());
    }

    [Fact]
    public async Task TheDatabaseKeepsItToo()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField()));
        await AnswerAsync(id, YesNo(Seal, true), Seal);
        await AddAsync(id, Seal);
        await StepAsync(Technician.Client, id, "submit");

        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await RunAsync("SELECT set_config('app.tenant_id', $1, true)", Organization.Id.ToString());
        Assert.Equal(0, await RunAsync("UPDATE org.inspections SET version = version + 1 WHERE id = $1", id));
        Assert.Equal(0, await RunAsync(
            "UPDATE org.inspection_evidence SET note = 'x', version = version + 1 WHERE inspection_id = $1", id));
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(
            "INSERT INTO org.inspection_answers (tenant_id, inspection_id, field_id, version, answered_by, answered_at) "
            + "SELECT tenant_id, inspection_id, field_id, version + 1, answered_by, now() FROM org.inspection_answers "
            + "WHERE inspection_id = $1",
            id));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refusal.SqlState);

        async Task<int> RunAsync(string sql, object value)
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.Add(new NpgsqlParameter { Value = value });
            return await command.ExecuteNonQueryAsync(Token);
        }
    }

    [Fact]
    public async Task WorkIsDeliveredAfterItsForm()
    {
        var procedure = await PublishedWithAsync(FilterField());
        var work = await StartedWorkAsync(procedure);
        var id = (await BeginAsync(Technician.Client, new { workOrderId = work })).Id;
        await AnswerAsync(id, YesNo(Seal, true), Seal);

        var handedIn = await StepAsync(Technician.Client, id, "submit");
        await ActAsync(Technician.Client, work, "complete");

        Assert.Equal(100m, handedIn.Body.GetProperty("item").GetProperty("score").GetDecimal());
    }

    /// <summary>What the refusal says about the filter.</summary>
    private static string? FaultOf(Answer refused) =>
        refused.Body.GetProperty("errors").GetProperty(Seal.ToString()).EnumerateArray().Single().GetString();
}
