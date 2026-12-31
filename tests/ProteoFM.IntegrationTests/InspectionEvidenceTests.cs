using System.Net;
using System.Text.Json;

using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Photos, edited copies and signatures of an inspection.</summary>
public sealed class InspectionEvidenceTests(DatabaseFixture database, StorageFixture storage)
    : InspectionFileTestBase(database, storage), IClassFixture<StorageFixture>
{
    private static readonly (HttpStatusCode, string) Replayed = (HttpStatusCode.Conflict, "idempotency.replayed");

    [Fact]
    public async Task ARepeatMakesNoSecondPiece()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField(), MediaField("photo", Photo)));
        var key = Guid.NewGuid().ToString();

        var first = await SendAsync(Technician.Client, id, Photo, TestImages.Photo(), key);
        var repeated = await SendAsync(Technician.Client, id, Photo, TestImages.Photo(), key);

        Assert.Equal(HttpStatusCode.OK, first.Status);
        Assert.Equal(Replayed, repeated.Refusal);
        Assert.Single(EvidenceOf(await ReadInspectionAsync(id)));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.files WHERE tenant_id = $1 AND purpose = 'Inspection'", Organization.Id));
    }

    [Fact]
    public async Task ARepeatAfterTheHandInHearsThatItIsThere()
    {
        var id = await OwnAsync(await PublishedWithAsync(MediaField("photo", Photo)));
        var key = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(Technician.Client, id, Photo, TestImages.Photo(), key)).Status);
        await Organization.PassFilesAsync();
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(Technician.Client, id, "submit")).Status);

        Assert.Equal(Replayed, (await SendAsync(Technician.Client, id, Photo, TestImages.Photo(), key)).Refusal);
        Assert.Equal(NotOpen, (await SendAsync(Technician.Client, id, Photo, TestImages.Photo())).Refusal);
    }

    [Theory]
    [InlineData(200, null, false)]
    [InlineData(200, "removed_at = now(), removed_by = created_by", true)]
    [InlineData(200, "signer_role = 'X', declaration = 'X', signed_answers_version = 0, signed_at = now()", true)]
    [InlineData(1000, "removed_at = now(), removed_by = created_by", false)]
    public async Task OnlyPresentPiecesFillTheLimit(int present, string? change, bool isTaken)
    {
        var id = await OwnAsync(await PublishedWithAsync(
            FilterField(), MediaField("photo", Photo), MediaField("signature", Signature)));
        await AnswerAsync(id, YesNo(Seal, true), Seal);
        await Organization.ExecuteAsync(
            "INSERT INTO org.inspection_evidence (tenant_id, id, inspection_id, field_id, created_by, created_at, version) "
            + "SELECT tenant_id, gen_random_uuid(), id, $2, created_by, now(), 1 FROM org.inspections, generate_series(1, $3) "
            + "WHERE id = $1",
            id, Signature, present);
        if (change is not null)
        {
            await Organization.ExecuteAsync($"UPDATE org.inspection_evidence SET {change} WHERE inspection_id = $1", id);
        }

        var sent = await SendAsync(Technician.Client, id, Photo, TestImages.Photo());

        if (isTaken)
        {
            Assert.Equal(HttpStatusCode.OK, sent.Status);
        }
        else
        {
            Assert.Equal((HttpStatusCode.Conflict, "inspection.too_many_files"), sent.Refusal);
        }
    }

    [Fact]
    public async Task ANoteStandsWithItsPhoto()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField()));
        var piece = await AddAsync(id, Seal);
        var path = $"{Inspections}/{id}/evidence/{IdOf(piece)}";

        var noted = await Technician.Client.PutAsync(path, new { version = 1, note = "Dust on the left side." });
        var slower = await Technician.Client.PutAsync(path, new { version = 1, note = "Clean." });

        Assert.Equal(HttpStatusCode.OK, noted.Status);
        Assert.Equal("Dust on the left side.", TextOf(EvidenceOf(noted.Body).Single(), "note"));
        Assert.Equal(Outdated, slower.Refusal);
    }

    [Fact]
    public async Task ALaterAnswerEndsTheSignature()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField(), MediaField("signature", Signature, isRequired: true)));
        await AnswerAsync(id, YesNo(Seal, true), Seal);
        var first = IdOf(await AddAsync(id, Signature));

        Assert.Equal(Outdated, (await SignAsync(Technician.Client, id, first, 0)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await SignAsync(Technician.Client, id, first, 1)).Status);
        Assert.Equal(NotOpen, (await SignAsync(Technician.Client, id, first, 1)).Refusal);
        var changed = await AnswerAsync(
            Technician.Client, id, Seal, 1, new { type = "boolean", fieldId = Seal, value = true });
        var refused = await StepAsync(Technician.Client, id, "submit");

        var kept = EvidenceOf(changed.Body).Single().GetProperty("signature");
        Assert.False(kept.GetProperty("isCurrent").GetBoolean());
        Assert.Equal("Caretaker", TextOf(kept, "role"));
        Assert.Equal(Incomplete, refused.Refusal);

        var second = IdOf(await AddAsync(id, Signature));
        await SignAsync(Technician.Client, id, second, 2);
        await Organization.PassFilesAsync();
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(Technician.Client, id, "submit")).Status);
        Assert.Equal(2, EvidenceOf(await ReadInspectionAsync(id)).Count);
    }

    [Fact]
    public async Task TheViewOfInspectionsCountsSignaturesAndOnlyTheInspectionShowsThem()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField(), MediaField("signature", Signature, isRequired: true)));
        await AnswerAsync(id, YesNo(Seal, true), Seal);
        await SignAsync(Technician.Client, id, IdOf(await AddAsync(id, Signature)), 1);
        await Organization.PassFilesAsync();
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(Technician.Client, id, "submit")).Status);
        var reader = await SignInAsync("reader", Role.Requester);
        await GiveOwnRoleAsync(reader, "Reader", "ViewReports", "ViewWorkOrders");

        var answer = await Admin.TryOperationAsync("V08");

        var row = Assert.Single(new OperationSheet(answer.Body).Rows);
        Assert.Equal((id.ToString(), 1m), (row.Key, row.Value("Signatures")));
        Assert.DoesNotContain("Caretaker", answer.Body.GetRawText(), StringComparison.Ordinal);
        Assert.Empty((await reader.Client.OperationAsync("V08")).Rows);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.Client.GetAsync($"{Inspections}/{id}")).Status);
    }

    [Fact]
    public async Task ASignatureEndsWhenTheScanRefusesWhatItCovered()
    {
        var id = await OwnAsync(await PublishedWithAsync(
            FilterField(), MediaField("photo", Photo), MediaField("signature", Signature, isRequired: true)));
        await AnswerAsync(id, YesNo(Seal, true), Seal);
        var photo = await AddAsync(id, Photo);
        Assert.Equal(HttpStatusCode.OK, (await SignAsync(
            Technician.Client, id, IdOf(await AddAsync(id, Signature)), 2)).Status);
        await Organization.PassFilesAsync();
        Assert.True(await IsSignedAsync());

        await RefuseFileAsync(photo);

        Assert.False(await IsSignedAsync());
        var refused = await StepAsync(Technician.Client, id, "submit");
        Assert.Equal(Incomplete, refused.Refusal);
        Assert.Equal("Missing", FaultOf(refused, Signature));
        var second = IdOf(await AddAsync(id, Signature));
        var tooEarly = await SignAsync(Technician.Client, id, second, 2);
        Assert.Equal(NotClean, tooEarly.Refusal);
        Assert.Equal("FileRefused", FaultOf(tooEarly, Photo));

        await Technician.Client.DeleteAsync($"{Inspections}/{id}/evidence/{IdOf(photo)}");
        Assert.False(await IsSignedAsync());
        Assert.Equal(HttpStatusCode.OK, (await SignAsync(Technician.Client, id, second, 3)).Status);
        await Organization.ExecuteAsync(
            "UPDATE org.files SET scan_state = 'Clean', action_due_at = NULL WHERE tenant_id = $1 AND scan_state = 'Waiting'",
            Organization.Id);
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(Technician.Client, id, "submit")).Status);

        async Task<bool> IsSignedAsync() => EvidenceOf(await ReadInspectionAsync(id))
            .Select(piece => piece.GetProperty("signature")).Any(
                signature => signature.ValueKind == JsonValueKind.Object && signature.GetProperty("isCurrent").GetBoolean());
    }

    [Fact]
    public async Task AnEditedPhotoLeavesItsOriginal()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField(), MediaField("photo", Photo, isRequired: true)));
        var original = await AddAsync(id, Photo);
        var edited = await AddAsync(id, Photo, IdOf(original));
        await Organization.PassFilesAsync();
        var before = EvidenceOf(await ReadInspectionAsync(id))[0].GetProperty("file").GetRawText();
        Guid[] files = [.. new[] { original, edited }.Select(piece => IdOf(piece.GetProperty("file")))];

        Assert.Equal(
            [("Photo", false), ("MarkedPhoto", true)], EvidenceOf(await ReadInspectionAsync(id)).Select(ShownAs));

        var removed = await Technician.Client.DeleteAsync($"{Inspections}/{id}/evidence/{IdOf(edited)}");

        Assert.Equal(HttpStatusCode.OK, removed.Status);
        Assert.Equal(IdOf(original), edited.GetProperty("originalId").GetGuid());
        var left = EvidenceOf(await ReadInspectionAsync(id));
        Assert.Equal([IdOf(original), IdOf(edited)], left.Select(IdOf));
        Assert.Equal(before, left[0].GetProperty("file").GetRawText());
        Assert.Equal([("Photo", true), ("MarkedPhoto", false)], left.Select(ShownAs));

        // Both versions have the same readers: the technician and the planners, and nobody else.
        var requester = await SignInAsync("req", Role.Requester);
        foreach (var file in files)
        {
            var address = $"files/{file}/content";
            Assert.Equal(await Technician.Client.ReadBytesAsync(address), await Admin.ReadBytesAsync(address));
            Assert.Equal(HttpStatusCode.NotFound, (await requester.Client.GetAsync(address)).Status);
        }
    }

    /// <summary>Each marking is a copy of its own, with its author and its time. The newest one is shown.</summary>
    [Fact]
    public async Task AMarkedPhotoNeverChangesItsOriginal()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField(), MediaField("photo", Photo)));
        var original = await AddAsync(id, Photo);
        var first = await AddAsync(id, Photo, IdOf(original));
        var second = await AddAsync(id, Photo, IdOf(original));

        var kept = await Technician.Client.DeleteAsync($"{Inspections}/{id}/evidence/{IdOf(original)}");

        Assert.Equal((HttpStatusCode.Conflict, "inspection.original_in_use"), kept.Refusal);
        var pieces = EvidenceOf(await ReadInspectionAsync(id));
        Assert.Equal([("Photo", false), ("MarkedPhoto", false), ("MarkedPhoto", true)], pieces.Select(ShownAs));
        Assert.Equal(original.GetProperty("file").GetRawText(), pieces[0].GetProperty("file").GetRawText());
        Assert.All(pieces, piece =>
        {
            Assert.NotNull(TextOf(piece, "createdByName"));
            Assert.Equal(Jpeg, TextOf(piece.GetProperty("file"), "contentType"));
        });
        foreach (var piece in new[] { first, second, original })
        {
            var gone = await Technician.Client.DeleteAsync($"{Inspections}/{id}/evidence/{IdOf(piece)}");
            Assert.Equal(HttpStatusCode.OK, gone.Status);
        }
    }

    /// <summary>What was drawn is readable without the picture. It is named once, for a copy only, and is sound.</summary>
    [Fact]
    public async Task TheMarksOfACopyAreKeptAsData()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField(), MediaField("photo", Photo)));
        var original = IdOf(await AddAsync(id, Photo));
        var copy = IdOf(await AddAsync(id, Photo, original));
        object arrow = new { kind = "Arrow", color = "Red", x = 0.1, y = 0.2, toX = 0.5, toY = 1 };
        object words = new { kind = "Text", color = "White", x = 0.5, y = 0.5, words = "Leak" };
        object[] wrong =
        [
            new { kind = "Arrow", color = "Red", x = 0.1, y = 0.2 },
            new { kind = "Line", color = "Red", x = 0.1, y = 0.2, toX = 1.1, toY = 0.2 },
            new { kind = "Text", color = "Red", x = 0.1, y = 0.2, words = " " },
            new { kind = "Text", color = "Red", x = 0.1, y = 0.2, words = new string('x', 61) },
        ];

        foreach (var mark in wrong)
        {
            Assert.Equal(["marks"], (await NameAsync(copy, 1, mark)).Fields);
        }

        Assert.Equal(["marks"], (await NameAsync(original, 1, arrow)).Fields);
        Assert.Equal(HttpStatusCode.OK, (await NameAsync(copy, 1, arrow, words)).Status);
        Assert.Equal(["marks"], (await NameAsync(copy, 2, words)).Fields);
        var noted = await Technician.Client.PutAsync(
            $"{Inspections}/{id}/evidence/{copy}", new { version = 2, note = "At the valve" });

        Assert.Equal(HttpStatusCode.OK, noted.Status);
        var pieces = EvidenceOf(noted.Body);
        Assert.Empty(pieces[0].GetProperty("marks").EnumerateArray());
        var marks = pieces[1].GetProperty("marks").EnumerateArray().ToList();
        Assert.Equal(["Arrow", "Text"], marks.Select(mark => TextOf(mark, "kind")));
        Assert.Equal(0.5, marks[0].GetProperty("toX").GetDouble());
        Assert.Equal("Leak", TextOf(marks[1], "words"));

        Task<Answer> NameAsync(Guid piece, int version, params object[] marks) => Technician.Client.PutAsync(
            $"{Inspections}/{id}/evidence/{piece}", new { version, note = (string?)null, marks });
    }

    [Fact]
    public async Task AFileHasToFitItsQuestion()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField(), MediaField("photo", Photo)));
        var original = IdOf(await AddAsync(id, Photo));

        var document = await SendAsync(
            Technician.Client, id, Photo, "%PDF-1.7 harmless"u8.ToArray(), contentType: "application/pdf");
        var unknown = await SendAsync(Technician.Client, id, Noise, TestImages.Photo());
        var elsewhere = await SendAsync(Technician.Client, id, Seal, TestImages.Photo(), original: original);
        var planner = await SendAsync(Admin, id, Photo, TestImages.Photo());

        Assert.Equal((HttpStatusCode.BadRequest, "inspection.wrong_answer"), document.Refusal);
        Assert.Equal(NotFound, unknown.Refusal);
        Assert.Equal(HttpStatusCode.BadRequest, elsewhere.Status);
        Assert.Equal(Forbidden, planner.Refusal);
        Assert.Single(EvidenceOf(await ReadInspectionAsync(id)));
    }

    [Fact]
    public async Task APositionIsSentOnlyByWill()
    {
        var place = new Guid("00000200-0000-0000-0000-000000000005");
        var id = await OwnAsync(await PublishedWithAsync(
            new { type = "place", id = place, phase = "Work", label = "Where are you?", isRequired = true }));

        var refused = await StepAsync(Technician.Client, id, "submit");
        await AnswerAsync(id, new { type = "notApplicable", fieldId = place, reason = "I do not share it." }, place);

        Assert.Equal(Incomplete, refused.Refusal);
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(Technician.Client, id, "submit")).Status);
    }

    private static (string?, bool) ShownAs(JsonElement piece) =>
        (TextOf(piece, "category"), piece.GetProperty("isShown").GetBoolean());
}
