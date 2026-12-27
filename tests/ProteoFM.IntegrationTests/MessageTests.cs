using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class MessageTests(DatabaseFixture database) : MessagingTestBase(database)
{
    private static readonly (HttpStatusCode, string) Repeated = (HttpStatusCode.Conflict, "idempotency.replayed");
    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    [Fact]
    public async Task TwoPeopleWriteToEachOther()
    {
        var id = await OpenAsync(Ada, Ben);
        Assert.Empty(ItemsOf(await Ben.Client.ReadAsync("conversations")));
        await WriteAsync(Ada, id, "Are you there?");

        var waiting = Assert.Single(ItemsOf(await Ben.Client.ReadAsync("conversations")));
        Assert.Equal(id, waiting.GetProperty("id").GetGuid());
        Assert.Equal(("Direct", Ada.Email), (TextOf(waiting, "kind"), TextOf(waiting, "name")));
        Assert.Equal(1, waiting.GetProperty("unreadCount").GetInt32());

        await ReadUpToAsync(Ben, id, 1);
        await WriteAsync(Ben, id, "Yes.");

        // The same pair has one conversation, whoever opens it.
        Assert.Equal(id, await OpenAsync(Ben, Ada));
        var history = await HistoryAsync(Ada, id);
        Assert.Equal(["Are you there?", "Yes."], history.Select(message => TextOf(message, "text")));
        Assert.Equal([Ada.Email, Ben.Email], history.Select(message => TextOf(message, "authorName")));
        Assert.Equal([true, false], history.Select(message => message.GetProperty("isOwn").GetBoolean()));
        var read = await Ben.Client.ReadAsync($"conversations/{id}");
        Assert.Equal((0, 2L), (read.GetProperty("unreadCount").GetInt32(), read.GetProperty("readSequence").GetInt64()));
        Assert.Equal(1, (await Ada.Client.ReadAsync($"conversations/{id}")).GetProperty("unreadCount").GetInt32());
    }

    [Fact]
    public async Task ADepartmentHasOneConversationForItsMembers()
    {
        var (department, id) = await OpenDepartmentAsync(Ada, Ben);

        var again = await Ben.Client.PostAsync("conversations", new { departmentId = department });
        Assert.Equal(id, again.Id);
        Assert.Equal(("Department", "Heating"), (TextOf(again.Body, "kind"), TextOf(again.Body, "name")));
        Assert.Equal(department, Assert.Single(
            (await Ben.Client.ReadAsync("conversations/departments")).EnumerateArray()).GetProperty("id").GetGuid());

        var outside = await SignInAsync("outside", Role.Planner);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await outside.Client.PostAsync("conversations", new { departmentId = department })).Status);
        await AssertClosedAsync(outside, id);
    }

    [Fact]
    public async Task TheSearchLooksIntoTheNamesOnly()
    {
        var (_, group) = await OpenDepartmentAsync(Ada, Ben);
        var direct = await OpenAsync(Ada, Ben);
        await WriteAsync(Ada, group, "Something about lifts.");
        await WriteAsync(Ada, direct);

        Assert.Equal([group], await FindAsync("heat"));
        Assert.Equal([direct], await FindAsync(Ben.Email.ToUpperInvariant()));
        Assert.Empty(await FindAsync("lifts"));

        // The own name stands in every conversation, so it finds none.
        Assert.Empty(await FindAsync(Ada.Email));
        Assert.Empty(await FindAsync("%"));

        async Task<IEnumerable<Guid>> FindAsync(string search) =>
            ItemsOf(await Ada.Client.ReadAsync($"conversations?search={Uri.EscapeDataString(search)}"))
                .Select(row => row.GetProperty("id").GetGuid());
    }

    /// <summary>The numbers have no gap, so whoever joins or takes over reads everything from the first one on.</summary>
    [Fact]
    public async Task WhoJoinsADepartmentReadsWhatWasWrittenBefore()
    {
        var (department, id) = await OpenDepartmentAsync(Ada);
        await WriteAsync(Ada, id);
        await AssertClosedAsync(Ben, id);

        await SetDepartmentAsync(department, Ben);

        Assert.Equal(Words, TextOf(Assert.Single(await HistoryAsync(Ben, id)), "text"));
        await AssertClosedAsync(Ada, id);
    }

    [Fact]
    public async Task ARepeatWithTheSameKeyMakesNoSecondMessage()
    {
        var id = await OpenAsync(Ada, Ben);
        var key = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(Ada, id, key: key)).Status);

        Assert.Equal(Repeated, (await SendAsync(Ada, id, key: key)).Refusal);
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "idempotency.mismatch"),
            (await SendAsync(Ada, id, "Something else.", key: key)).Refusal);
        Assert.Equal(
            (HttpStatusCode.BadRequest, "idempotency.key_invalid"),
            (await Ada.Client.PostAsync($"conversations/{id}/messages", new { text = Words })).Refusal);

        Assert.Equal([1L], NumbersOf(await HistoryAsync(Ben, id)));
        Assert.Equal(1L, await CountAsync("SELECT count(*) FROM org.messages WHERE tenant_id = $1"));
        Assert.Equal(1L, await CountAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = 'message.sent'"));
        Assert.Equal(1L, await CountAsync(
            "SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND position('message:' in payload::text) > 0"));
    }

    [Fact]
    public async Task TwoRepeatsAtTheSameMomentMakeOneMessage()
    {
        var id = await OpenAsync(Ada, Ben);
        var key = Guid.NewGuid().ToString();

        var answers = await Task.WhenAll(SendAsync(Ada, id, key: key), SendAsync(Ada, id, key: key));

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], answers.Select(answer => answer.Status).Order());
        Assert.Equal([1L], NumbersOf(await HistoryAsync(Ben, id)));
    }

    [Fact]
    public async Task MessagesOfTheSameMomentLeaveNoGap()
    {
        const int Each = 6;
        var id = await OpenAsync(Ada, Ben);

        var sent = await Task.WhenAll(Enumerable.Range(0, Each).SelectMany(
            turn => new[] { WriteAsync(Ada, id, $"Ada {turn}"), WriteAsync(Ben, id, $"Ben {turn}") }));

        var expected = Enumerable.Range(1, 2 * Each).Select(number => (long)number).ToList();
        Assert.Equal(expected, sent.Order());
        Assert.Equal(expected, NumbersOf(await HistoryAsync(Ada, id)));
    }

    [Fact]
    public async Task WhatFollowsANumberIsExactlyWhatWasMissed()
    {
        var id = await OpenAsync(Ada, Ben);
        for (var number = 1; number <= 7; number++)
        {
            await WriteAsync(Ada, id, $"{number}");
        }

        var first = await Ben.Client.ReadAsync($"conversations/{id}/messages?after=3&limit=2");
        Assert.Equal([4L, 5L], NumbersOf(ItemsOf(first)));
        Assert.Equal((7L, true), (first.GetProperty("lastSequence").GetInt64(), first.GetProperty("hasMore").GetBoolean()));
        var rest = await Ben.Client.ReadAsync($"conversations/{id}/messages?after=5&limit=2");
        Assert.Equal([6L, 7L], NumbersOf(ItemsOf(rest)));
        Assert.False(rest.GetProperty("hasMore").GetBoolean());
        Assert.Empty(await HistoryAsync(Ben, id, "?after=7"));

        // The other way, for somebody who scrolls up.
        Assert.Equal([2L, 3L], NumbersOf(await HistoryAsync(Ben, id, "?before=4&limit=2")));
        Assert.Equal([6L, 7L], NumbersOf(await HistoryAsync(Ben, id, "?limit=2")));
        foreach (var wrong in new[] { "after=-1", "before=0", "after=1&before=3", "limit=0", "limit=101" })
        {
            Assert.Equal(
                (HttpStatusCode.BadRequest, "validation.failed"),
                (await Ben.Client.GetAsync($"conversations/{id}/messages?{wrong}")).Refusal);
        }
    }

    [Fact]
    public async Task TheMarkOfWhatWasReadOnlyMovesForward()
    {
        var id = await OpenAsync(Ada, Ben);
        await WriteAsync(Ada, id);
        await WriteAsync(Ada, id);
        await ReadUpToAsync(Ben, id, 2);
        await ReadUpToAsync(Ben, id, 1);

        Assert.Equal(2L, (await Ben.Client.ReadAsync($"conversations/{id}")).GetProperty("readSequence").GetInt64());
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await Ben.Client.PutAsync($"conversations/{id}/read", new { sequence = 3 })).Status);
    }

    [Fact]
    public async Task CommentsAndMessagesStayApart()
    {
        var work = await CreateWorkAsync(Ada.Member);
        var id = await OpenAsync(Ada, Ben);
        Assert.Equal(HttpStatusCode.Created, (await CommentAsync(Ada.Client, work, "Only a comment.")).Status);
        await WriteAsync(Ada, id, "Only a message.", work: work);

        Assert.Equal(["Only a message."], (await HistoryAsync(Ada, id)).Select(message => TextOf(message, "text")));
        var comments = (await Ada.Client.GetAsync($"work-orders/{work}/comments")).Body.GetRawText();
        Assert.Contains("Only a comment.", comments, StringComparison.Ordinal);
        Assert.DoesNotContain("Only a message.", comments, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "Only a message.", (await Ada.Client.GetAsync($"work-orders/{work}/history")).Body.GetRawText(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALinkToWorkGivesNoAccess()
    {
        var work = await CreateWorkAsync(Ada.Member);
        var (_, id) = await OpenDepartmentAsync(Ada, Ben);
        await WriteAsync(Ada, id, work: work);

        var own = Assert.Single(await HistoryAsync(Ada, id)).GetProperty("work");
        Assert.Equal((work, "Pump leaks"), (own.GetProperty("id").GetGuid(), TextOf(own, "title")));
        var seen = Assert.Single(await HistoryAsync(Ben, id));
        Assert.All(
            ["id", "number", "title"],
            name => Assert.Equal(JsonValueKind.Null, seen.GetProperty("work").GetProperty(name).ValueKind));
        Assert.DoesNotContain(work.ToString(), seen.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(NotFound, (await Ben.Client.GetAsync($"work-orders/{work}")).Refusal);
        Assert.Equal(NotFound, (await Ben.Client.GetAsync($"work-orders/{work}/comments")).Refusal);

        // Whoever does not see the work cannot find out by a link whether it exists.
        foreach (var hidden in new[] { work, Guid.NewGuid() })
        {
            Assert.Equal(
                (HttpStatusCode.UnprocessableEntity, "message.wrong_work"),
                (await SendAsync(Ben, id, work: hidden)).Refusal);
        }

        // The link follows the right of this moment, also after a handover.
        await AssignAsync(work, Ben.Member);
        Assert.Equal("Pump leaks", TextOf(Assert.Single(await HistoryAsync(Ben, id)).GetProperty("work"), "title"));
    }

    [Fact]
    public async Task ALimitToKindsOfWorkHidesLinkedWorkAndStopsNoMessage()
    {
        var work = await CreateWorkAsync(Ben.Member);
        var id = await OpenAsync(Ada, Ben);
        await WriteAsync(Ben, id, work: work);
        Assert.Equal("Pump leaks", TextOf(Assert.Single(await HistoryAsync(Ben, id)).GetProperty("work"), "title"));

        await LimitAsync(Ben.Member, "calibration");

        var seen = Assert.Single(await HistoryAsync(Ben, id));
        Assert.All(
            ["id", "number", "title"],
            name => Assert.Equal(JsonValueKind.Null, seen.GetProperty("work").GetProperty(name).ValueKind));
        Assert.DoesNotContain(work.ToString(), seen.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "message.wrong_work"), (await SendAsync(Ben, id, work: work)).Refusal);

        // The limit is about work, not about who may write to whom.
        await WriteAsync(Ben, id);
        await WriteAsync(Ada, id);
        Assert.Equal(3, (await HistoryAsync(Ben, id)).Count);
    }

    [Fact]
    public async Task OnlyTheTwoPeopleSeeTheirConversation()
    {
        var id = await OpenAsync(Ada, Ben);
        await WriteAsync(Ada, id);
        var stranger = await SignInAsync("stranger", Role.Planner);
        var admin = new Person(Admin, await Admin.MemberAsync(Organization.AdminEmail), Organization.AdminEmail);

        await AssertClosedAsync(stranger, id);
        await AssertClosedAsync(admin, id);
    }

    [Fact]
    public async Task WhoOnlyAsksHasNoMessages()
    {
        var requester = await SignInAsync("requester", Role.Requester);

        foreach (var path in new[] { "conversations", "conversations/people", "conversations/departments", "messages/live" })
        {
            Assert.Equal(Forbidden, (await requester.Client.GetAsync(path)).Refusal);
        }

        Assert.Equal(
            Forbidden, (await requester.Client.PostAsync("conversations", new { personId = Ada.Member })).Refusal);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await Ada.Client.PostAsync("conversations", new { personId = requester.Member })).Status);
        Assert.DoesNotContain(
            ItemsOf(await Ada.Client.ReadAsync("conversations/people")),
            person => person.GetProperty("id").GetGuid() == requester.Member);
    }

    [Fact]
    public async Task AMentionIsForSomebodyInTheConversation()
    {
        var stranger = await SignInAsync("stranger", Role.Technician);
        var id = await OpenAsync(Ada, Ben);

        foreach (var wrong in new[] { stranger.Member, Ada.Member, Guid.NewGuid() })
        {
            Assert.Equal(
                (HttpStatusCode.UnprocessableEntity, "message.wrong_mention"),
                (await SendAsync(Ada, id, mentions: [wrong])).Refusal);
        }

        // Nothing of what was refused has used a number.
        Assert.Equal(1L, await WriteAsync(Ada, id, mentions: [Ben.Member]));
        var seen = Assert.Single(await HistoryAsync(Ben, id));
        Assert.Equal([Ben.Email], seen.GetProperty("mentions").EnumerateArray().Select(name => name.GetString()));
        Assert.True(seen.GetProperty("mentionsReader").GetBoolean());
        Assert.False(Assert.Single(await HistoryAsync(Ada, id)).GetProperty("mentionsReader").GetBoolean());
    }

    [Fact]
    public async Task AMessageHasTextOfALimitedLength()
    {
        var id = await OpenAsync(Ada, Ben);

        foreach (var wrong in new[] { null, "   ", new string('x', 2001) })
        {
            var refused = await SendAsync(Ada, id, wrong);
            Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
            Assert.Equal(["text"], refused.Fields);
        }

        Assert.Equal(1L, await WriteAsync(Ada, id, new string('x', 2000)));
    }

    private async Task<long> CountAsync(string sql) => (long)(await Organization.ExecuteAsync(sql, Organization.Id))!;
}
