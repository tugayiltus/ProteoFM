using System.Net;
using System.Text.Json;

using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The open inspections that lack a signature or evidence.</summary>
public sealed class InspectionQueueTests(DatabaseFixture database, StorageFixture storage)
    : InspectionFileTestBase(database, storage), IClassFixture<StorageFixture>
{
    private const string Queues = "inspection-queues";

    [Fact]
    public async Task EachGapHasItsQueue()
    {
        var procedure = await PublishedWithAsync(FilterField(), MediaField("signature", Signature, isRequired: true));
        var unanswered = await OwnAsync(procedure);
        var unsigned = await OwnAsync(procedure);
        await AnswerAsync(unsigned, YesNo(Seal, true), Seal);
        var withoutPhoto = await OwnAsync(procedure);
        await AnswerAsync(withoutPhoto, YesNo(Seal, false), Seal);

        Assert.Equal([unsigned], await IdsAsync(Admin, "WaitingSignature"));
        Assert.Equal([withoutPhoto], await IdsAsync(Admin, "MissingEvidence"));

        // With its photo it waits for the signature like the other one.
        await AddAsync(withoutPhoto, Seal);
        Assert.Equal([unsigned, withoutPhoto], await IdsAsync(Admin, $"WaitingSignature?procedureId={procedure}"));
        Assert.Equal([withoutPhoto], await IdsAsync(Admin, "WaitingSignature?page=2&pageSize=1"));
        Assert.Empty(await IdsAsync(Admin, "MissingEvidence"));

        // A signature completes one, and a cancelled one waits for nothing.
        var piece = IdOf(await AddAsync(unsigned, Signature));
        var signed = await SignAsync(Technician.Client, unsigned, piece, 1);
        Assert.True(signed.Status == HttpStatusCode.OK, $"sign: {signed.Status} {signed.Body}");
        Assert.Equal(HttpStatusCode.OK, (await CancelAsync(Admin, withoutPhoto)).Status);
        Assert.Empty(await IdsAsync(Admin, "WaitingSignature"));
        Assert.Equal("Open", TextOf((await ReadInspectionAsync(unanswered)).GetProperty("item"), "status"));
    }

    [Fact]
    public async Task ARefusedFileIsMissingEvidence()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField()));
        await AnswerAsync(id, YesNo(Seal, false), Seal);
        var piece = await AddAsync(id, Seal);
        Assert.Empty(await IdsAsync(Admin, "MissingEvidence"));

        await RefuseFileAsync(piece);

        Assert.Equal([id], await IdsAsync(Admin, "MissingEvidence"));
    }

    [Fact]
    public async Task AnUnsignedFormIsNotConforming()
    {
        var id = await OwnAsync(
            await PublishedWithAsync(FilterField(), MediaField("signature", Signature, isRequired: true)));
        await AnswerAsync(id, YesNo(Seal, true), Seal);

        var refused = await StepAsync(Technician.Client, id, "submit");

        Assert.Equal(Incomplete, refused.Refusal);
        Assert.Equal("Missing", FaultOf(refused, Signature));
        var item = (await ReadInspectionAsync(id)).GetProperty("item");
        Assert.Equal("Open", TextOf(item, "status"));
        Assert.NotEqual(JsonValueKind.True, item.GetProperty("isConforming").ValueKind);
        Assert.Equal([id], await IdsAsync(Admin, "WaitingSignature"));
    }

    [Fact]
    public async Task OthersSeeNoGap()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField()));
        await AnswerAsync(id, YesNo(Seal, false), Seal);
        var colleague = await SignInAsync("colleague", Role.Technician);
        var requester = await SignInAsync("ask", Role.Requester);

        Assert.Equal([id], await IdsAsync(Technician.Client, "MissingEvidence"));
        Assert.Empty(await IdsAsync(colleague.Client, "MissingEvidence"));
        Assert.Empty(await IdsAsync(Admin, $"MissingEvidence?facilityId={Guid.CreateVersion7()}"));
        Assert.Equal(HttpStatusCode.Forbidden, (await requester.Client.GetAsync($"{Queues}/MissingEvidence")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.GetAsync($"{Queues}/99")).Status);
    }

    private static async Task<IReadOnlyList<Guid>> IdsAsync(OrganizationClient person, string queue) =>
        [.. ItemsOf(await person.ReadAsync($"{Queues}/{queue}")).Select(IdOf)];
}
