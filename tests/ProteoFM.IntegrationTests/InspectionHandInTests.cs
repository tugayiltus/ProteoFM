using System.Net;

using Npgsql;

using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>The server alone says when an inspection is complete, and keeps it as it was handed in.</summary>
[Collection(nameof(RunsAlone))]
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
        await Organization.PassFilesAsync();
        var handedIn = await StepAsync(Technician.Client, id, "submit");

        Assert.Equal(Incomplete, empty.Refusal);
        Assert.Equal("Missing", FaultOf(empty, Seal));
        Assert.Equal(Incomplete, refused.Refusal);
        Assert.Equal("PhotoMissing", FaultOf(refused, Seal));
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
        await Organization.PassFilesAsync();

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
        await Organization.PassFilesAsync();
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(Technician.Client, id, "submit")).Status);
        var before = (await ReadInspectionAsync(id)).GetRawText();

        Assert.Equal(NotOpen, (await AnswerAsync(Technician.Client, id, Seal, 1, YesNo(Seal, false))).Refusal);
        Assert.Equal(NotOpen, (await SendAsync(Technician.Client, id, Seal, TestImages.Photo())).Refusal);
        Assert.Equal(NotOpen, (await SendAsync(Technician.Client, id, Seal, TestImages.Photo(), original: piece)).Refusal);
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
        await Organization.PassFilesAsync();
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
        await DeliverAsync(work);

        Assert.Equal(100m, handedIn.Body.GetProperty("item").GetProperty("score").GetDecimal());
    }

    [Fact]
    public async Task ItWaitsForTheScan()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField(), MediaField("photo", Photo)));
        await AnswerAsync(id, YesNo(Seal, false), Seal);
        var needed = await AddAsync(id, Seal);
        await AddAsync(id, Photo);

        var early = await StepAsync(Technician.Client, id, "submit");
        await Organization.PassFilesAsync();
        await RefuseFileAsync(needed);
        var refused = await StepAsync(Technician.Client, id, "submit");
        await AddAsync(id, Seal);
        await Organization.ExecuteAsync(
            "UPDATE org.files SET scan_state = 'Failed' WHERE tenant_id = $1 AND scan_state = 'Waiting'", Organization.Id);
        var unfinished = await StepAsync(Technician.Client, id, "submit");
        await Organization.ExecuteAsync(
            "UPDATE org.files SET scan_state = 'Clean', action_due_at = NULL WHERE tenant_id = $1 AND scan_state = 'Failed'",
            Organization.Id);

        Assert.Equal(NotClean, early.Refusal);
        Assert.Equal("FileWaiting", FaultOf(early, Seal));
        Assert.Equal("FileWaiting", FaultOf(early, Photo));
        Assert.Equal(Incomplete, refused.Refusal);
        Assert.Equal("PhotoMissing", FaultOf(refused, Seal));
        Assert.Equal(NotClean, unfinished.Refusal);
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(Technician.Client, id, "submit")).Status);
    }

    [Fact]
    public async Task ARoundHasOneHandIn()
    {
        var work = await StartedWorkAsync(await PublishedWithAsync(FilterField()));
        await FilledAsync(work);

        var second = await Technician.Client.PostAsync(Inspections, new { workOrderId = work });
        await DeliverAsync(work);
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        await ActAsync(Admin, work, "return", version => new { version, reason = "Look again." });

        Assert.Equal((HttpStatusCode.Conflict, "inspection.already_handed_in"), second.Refusal);
        await FilledAsync(work);
        Assert.Equal(2L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.inspections WHERE work_order_id = $1 AND status = 'HandedIn'", work));
    }

    [Fact]
    public async Task ItsPlaceStaysWhenTheWorkMoves()
    {
        var first = await AddPlaceAsync("NORTH");
        var second = await AddPlaceAsync("SOUTH");
        var category = await Admin.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        var asset = await Admin.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category.Id,
            facilityId = Organization.FacilityId,
            locationId = first,
            criticality = "Low",
        });
        Assert.Equal(HttpStatusCode.Created, asset.Status);
        var work = await StartedWorkAsync(await PublishedWithAsync(FilterField()));
        const string Move = "UPDATE org.work_orders SET location_id = $2, asset_id = $3 WHERE id = $1";
        await Organization.ExecuteAsync(Move, work, first, asset.Id);
        var id = await FilledAsync(work);

        await Organization.ExecuteAsync(Move, work, second, DBNull.Value);

        var item = (await ReadInspectionAsync(id)).GetProperty("item");
        Assert.Equal("NORTH", item.GetProperty("path").EnumerateArray().Last().GetString());
        Assert.Equal(asset.Id, IdOf(item.GetProperty("asset")));
        Assert.Equal(first, await Organization.ExecuteAsync("SELECT location_id FROM org.inspections WHERE id = $1", id));
    }

    private async Task<Guid> AddPlaceAsync(string code)
    {
        var added = await Admin.PostAsync(
            "locations", new { kind = "Building", parentId = Organization.FacilityId, code, name = code });
        Assert.Equal(HttpStatusCode.Created, added.Status);
        return added.Id;
    }

    /// <summary>Begins the inspection of the work, answers its question and hands it in.</summary>
    private async Task<Guid> FilledAsync(Guid work)
    {
        var id = (await BeginAsync(Technician.Client, new { workOrderId = work })).Id;
        await AnswerAsync(id, YesNo(Seal, true), Seal);
        var handedIn = await StepAsync(Technician.Client, id, "submit");
        Assert.Equal(HttpStatusCode.OK, handedIn.Status);
        return id;
    }

    private Task<Answer> DeliverAsync(Guid work) =>
        ActAsync(Technician.Client, work, "submit", version => new { version, solution = "Done." });
}
