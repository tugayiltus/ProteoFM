using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A person reads work that was written in another language (ADR-0070, G10-T). The source never changes.</summary>
[Collection(nameof(RunsAlone))]
public sealed class TranslationTests(DatabaseFixture database, MailFixture mail)
    : TranslationTestBase(database, mail), IClassFixture<MailFixture>
{
    private static readonly string[] Turkish = ["tr"];
    private static readonly (HttpStatusCode, string) Outdated = (HttpStatusCode.Conflict, "version.conflict");

    [Fact]
    public async Task WorkWrittenInTurkishIsReadInEnglish()
    {
        await TurnOnAsync();
        var work = await SaveWorkAsync(("title", "Pompa sızdırıyor"), ("description", "Zemin ıslak."));

        var first = await ReadOneAsync(Admin, "Work", work);
        Assert.Equal("Waiting", State(first));
        Assert.Equal("Pompa sızdırıyor", Field(first, "original", "title"));
        Assert.Empty(Provider.Calls);

        await DeliverAsync();
        var item = await ReadOneAsync(Admin, "Work", work);

        Assert.Equal("Machine", State(item));
        Assert.Equal("In English: Pompa sızdırıyor", Field(item, "texts", "title"));
        Assert.Equal("Zemin ıslak.", Field(item, "original", "description"));
        Assert.Equal(("en", "tr"), (TextOf(item, "language"), TextOf(item, "sourceLanguage")));
        Assert.Equal("Pompa sızdırıyor", TextOf(await WorkAsync(work), "title"));
        var call = Assert.Single(Provider.Calls);
        Assert.Equal(("tr", "en"), (call.Source, call.Target));
    }

    [Fact]
    public async Task ManyReadersAndReadingsMakeOneCall()
    {
        await TurnOnAsync();
        var work = await CreateWorkAsync();
        var planner = (await SignInAsync("planner", Role.Planner)).Client;

        await Task.WhenAll(ReadAsync(Admin, "Work", work), ReadAsync(planner, "Work", work));
        await DeliverAsync();
        await TranslateAsync(planner, "Work", work);

        Assert.Single(Provider.Calls);
        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task AReaderOfTheSourceLanguageReadsTheOriginal()
    {
        await TurnOnAsync();
        var work = await CreateWorkAsync();

        foreach (var language in new[] { "tr", "fr" })
        {
            Assert.Equal("Original", State(Assert.Single(await ReadAsync(Admin, "Work", work, language))));
        }

        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task AChangedSourceMakesTheOldTranslationInvalid()
    {
        await TurnOnAsync();
        var work = await CreateWorkAsync();
        await TranslateAsync(Admin, "Work", work);
        await Organization.ExecuteAsync("UPDATE org.work_orders SET title = 'Fan is loud' WHERE id = $1", work);

        var changed = await ReadOneAsync(Admin, "Work", work);
        Assert.Equal("Waiting", State(changed));
        Assert.Equal("Fan is loud", Field(changed, "original", "title"));

        Assert.Equal("In English: Fan is loud", Field(await TranslateAsync(Admin, "Work", work), "texts", "title"));
        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task ASourceThatChangedWhileItWaitedIsNotSent()
    {
        await TurnOnAsync();
        var work = await CreateWorkAsync();
        await ReadAsync(Admin, "Work", work);
        await Organization.ExecuteAsync("UPDATE org.work_orders SET title = 'Fan is loud' WHERE id = $1", work);

        await DeliverAsync();

        Assert.Empty(Provider.Calls);
        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task ANewGlossaryVersionTranslatesAgain()
    {
        await TurnOnAsync();
        var work = await SaveWorkAsync(("title", "Vana is stuck"));
        Assert.Equal("In English: Vana is stuck", Field(await TranslateAsync(Admin, "Work", work), "texts", "title"));

        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync(GlossaryPath, new
        {
            number = 0,
            terms = new[] { new { term = "vana", texts = new Dictionary<string, string> { ["en"] = "Valve" } } },
        })).Status);

        Assert.Equal("In English: Valve is stuck", Field(await TranslateAsync(Admin, "Work", work), "texts", "title"));
        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task CodesNamesUnitsAndNumbersStayAndDoNotLeave()
    {
        await TurnOnAsync();
        await Admin.AddFacilityAsync("OTHER");
        await Organization.ExecuteAsync(
            "UPDATE org.facilities SET name = 'Harbour House' WHERE tenant_id = $1 AND code = 'OTHER'", Organization.Id);
        const string Title = "Seal PMP-0042 in Harbour House at 3,5 bar";
        var work = await SaveWorkAsync(("title", Title));

        var item = await TranslateAsync(Admin, "Work", work);

        Assert.Equal($"In English: {Title}", Field(item, "texts", "title"));
        Assert.Contains("Seal [0] in [1] at [2]", Assert.Single(Provider.Calls).Texts);
    }

    [Fact]
    public async Task ATranslationThatLostANumberIsRefused()
    {
        await TurnOnAsync();
        Provider.Answer = _ => "The pump leaks.";
        var work = await SaveWorkAsync(("title", "Pump at 5 bar"));

        var item = await TranslateAsync(Admin, "Work", work);

        Assert.Equal(("Failed", "translation.changed_terms"), (State(item), TextOf(item, "code")));
        Assert.Equal("Pump at 5 bar", Field(item, "original", "title"));
        Assert.False(item.TryGetProperty("texts", out var texts) && texts.ValueKind == System.Text.Json.JsonValueKind.Object);
    }

    [Fact]
    public async Task AFailureKeepsTheOriginalAndCanBeTriedAgain()
    {
        await TurnOnAsync();
        Provider.Answer = _ => throw new HttpRequestException("The server is away.");
        var work = await CreateWorkAsync();
        await ReadAsync(Admin, "Work", work);

        await DeliverAsync();
        Assert.Equal("Waiting", State(await ReadOneAsync(Admin, "Work", work)));
        await DeliverAsync();
        await DeliverAsync();
        await DeliverAsync();
        var failed = await ReadOneAsync(Admin, "Work", work);

        Assert.Equal(("Failed", "translation.unavailable"), (State(failed), TextOf(failed, "code")));
        Assert.Equal("Pump leaks", Field(failed, "original", "title"));
        Assert.Equal(3, Provider.Calls.Count);

        Provider.Answer = text => text;
        var path = $"translations/{failed.GetProperty("translationId").GetGuid()}/retry";
        var version = failed.GetProperty("version").GetInt32();
        Assert.Equal(Outdated, (await Admin.PostAsync(path, new { version = version + 1 })).Refusal);
        Assert.Equal("Waiting", State((await Admin.PostAsync(path, new { version })).Body));
        Assert.Equal(Outdated, (await Admin.PostAsync(path, new { version })).Refusal);
        await DeliverAsync();
        Assert.Equal("Machine", State(await ReadOneAsync(Admin, "Work", work)));
    }

    [Fact]
    public async Task AHostThatIsNoLongerApprovedFailsAtOnce()
    {
        await TurnOnAsync();
        var work = await CreateWorkAsync();
        await ReadAsync(Admin, "Work", work);

        // This worker has the real provider and no approved host at all.
        await DeliverAsync(isFake: false);

        Assert.Equal("translation.unavailable", TextOf(await ReadOneAsync(Admin, "Work", work), "code"));
    }

    [Fact]
    public async Task ALostRightClosesTheStoredTranslationToo()
    {
        await TurnOnAsync();
        var tech = await SignInAsync("tech", Role.Technician);
        var work = await CreateWorkAsync(tech.Member);
        Provider.Answer = _ => "Nothing is left.";
        await Organization.ExecuteAsync("UPDATE org.work_orders SET title = 'Pump 7' WHERE id = $1", work);
        var item = await TranslateAsync(tech.Client, "Work", work);
        Assert.Equal("Failed", State(item));

        await AssignAsync(work, null);

        Assert.Empty(await ReadAsync(tech.Client, "Work", work));
        Assert.Equal(NotFound, (await tech.Client.PostAsync(
            $"translations/{item.GetProperty("translationId").GetGuid()}/retry",
            new { version = item.GetProperty("version").GetInt32() })).Refusal);
        Assert.Single(await ReadAsync(Admin, "Work", work));
    }

    [Fact]
    public async Task WhoAskedReadsTheRequestButNotTheReport()
    {
        await TurnOnAsync();
        var requester = (await SignInAsync("requester", Role.Requester)).Client;
        var stranger = (await SignInAsync("stranger", Role.Requester)).Client;
        var request = await RequestAsync(requester);
        await Organization.ExecuteAsync("UPDATE org.work_orders SET solution = 'New lamp' WHERE id = $1", request);

        Assert.Equal("In English: Lamp is dark", Field(await TranslateAsync(requester, "Work", request), "texts", "title"));
        Assert.Empty(await ReadAsync(requester, "Report", request));
        Assert.Empty(await ReadAsync(stranger, "Work", request));
        Assert.Equal("In English: New lamp", Field(await TranslateAsync(Admin, "Report", request), "texts", "solution"));
    }

    [Fact]
    public async Task ACommentAndATemplateAreTranslatedForWhoMayReadThem()
    {
        await TurnOnAsync();
        var tech = (await SignInAsync("tech", Role.Technician)).Client;
        var work = await CreateWorkAsync();
        Assert.Equal(HttpStatusCode.Created, (await CommentAsync(Admin, work)).Status);
        var comment = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.work_order_comments WHERE work_order_id = $1", work))!;
        var template = (await SaveTemplateAsync("Weekly round")).Id;

        Assert.Equal("In English: The seal is worn.", Field(await TranslateAsync(Admin, "Comment", comment), "texts", "text"));
        Assert.Equal("In English: Weekly round", Field(await TranslateAsync(Admin, "Template", template), "texts", "name"));
        Assert.Empty(await ReadAsync(tech, "Comment", comment));
        Assert.Empty(await ReadAsync(tech, "Template", template));
    }

    [Fact]
    public async Task ANoticeShowsTheTitleOfItsWorkToItsReceiverOnly()
    {
        await TurnOnAsync();
        var tech = await SignInAsync("tech", Role.Technician);
        await CreateWorkAsync(tech.Member);
        await DeliverAsync();
        var notice = (Guid)(await Organization.ExecuteAsync(
            "SELECT n.id FROM org.notifications n JOIN identity.users u ON u.id = n.user_id "
            + "WHERE n.tenant_id = $1 AND u.email = $2", Organization.Id, tech.Email))!;

        var item = await TranslateAsync(tech.Client, "Notice", notice);

        Assert.Equal(("Notice", notice), (TextOf(item, "kind"), item.GetProperty("id").GetGuid()));
        Assert.Equal("In English: Pump leaks", Field(item, "texts", "title"));
        Assert.Empty(await ReadAsync(Admin, "Notice", notice));
    }

    [Fact]
    public async Task TheLanguageOfTheReaderCountsWhenNoneIsNamed()
    {
        await TurnOnAsync(("sourceLanguage", "en"), ("targetLanguages", Turkish));
        var work = await CreateWorkAsync();
        await Organization.ExecuteAsync("UPDATE identity.users SET locale = 'tr' WHERE email = $1", Organization.AdminEmail);

        var answer = await Admin.PostAsync("translations/read", new { items = new[] { new { kind = "Work", id = work } } });

        Assert.Equal("tr", TextOf(Assert.Single(answer.Body.EnumerateArray()), "language"));
    }

    [Fact]
    public async Task OneQuestionHasALimit()
    {
        var items = Enumerable.Range(0, 51).Select(_ => new { kind = "Work", id = Guid.NewGuid() });

        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PostAsync("translations/read", new { items })).Status);
    }

    [Theory]
    [InlineData("DELETE FROM org.translations WHERE source_id = $1")]
    [InlineData("UPDATE org.work_orders SET solution = 'New belt' WHERE id = $1")]
    [InlineData("UPDATE org.work_orders SET submitted_by = gen_random_uuid() WHERE id = $1")]
    public async Task WhatChangesDuringTheCallIsNotStored(string change)
    {
        await TurnOnAsync();
        var work = await CreateWorkAsync();
        await Organization.ExecuteAsync("UPDATE org.work_orders SET solution = 'New lamp' WHERE id = $1", work);
        Provider.Meanwhile = () => Organization.ExecuteAsync(change, work);

        await ReadAsync(Admin, "Report", work);
        await DeliverAsync();

        Assert.Single(Provider.Calls);
        Assert.Equal(0, await CountAsync());
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND processed_at IS NULL", Organization.Id));
    }

    [Fact]
    public async Task ADeletedTranslationIsNotSent()
    {
        await TurnOnAsync();
        await ReadAsync(Admin, "Work", await CreateWorkAsync());
        await Organization.ExecuteAsync("DELETE FROM org.translations WHERE tenant_id = $1", Organization.Id);

        await DeliverAsync();

        Assert.Empty(Provider.Calls);
        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task ASignThatTheServerPutsBeforeANumberIsRefused()
    {
        await TurnOnAsync();
        var work = await SaveWorkAsync(("title", "Pompa 12 bar"));
        Provider.Answer = text => text.Replace("[", "-[", StringComparison.Ordinal);

        Assert.Equal("Failed", State(await TranslateAsync(Admin, "Work", work)));
    }
}
