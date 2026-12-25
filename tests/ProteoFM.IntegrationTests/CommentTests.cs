using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class CommentTests(DatabaseFixture database) : WorkOrderTestBase(database)
{
    private static readonly (HttpStatusCode, string) WrongMention =
        (HttpStatusCode.UnprocessableEntity, "comment.wrong_mention");

    [Fact]
    public async Task WhoeverSeesTheWorkReadsAndWritesComments()
    {
        var tech = await SignInAsync("tech", Role.Technician);
        var other = await SignInAsync("other", Role.Technician);
        var id = await CreateWorkAsync(tech.Member);

        var first = await CommentAsync(tech.Client, id, "  The seal is worn.  ", tech.Member);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "comment.wrong_mention"), first.Refusal);
        Assert.Equal(HttpStatusCode.Created, (await CommentAsync(tech.Client, id, "  The seal is worn.  ")).Status);
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.Created, (await CommentAsync(Admin, id, "Order a new one.", tech.Member)).Status);

        var comments = ItemsOf(await tech.Client.ReadAsync($"work-orders/{id}/comments"));
        Assert.Equal(["Order a new one.", "The seal is worn."], comments.Select(row => TextOf(row, "text")));
        Assert.Equal(["Admin", tech.Email], comments.Select(row => TextOf(row, "authorName")));
        Assert.Equal([tech.Email], comments[0].GetProperty("mentions").EnumerateArray().Select(name => name.GetString()));
        Assert.Equal(NotFound, (await CommentAsync(other.Client, id)).Refusal);
        Assert.Equal(NotFound, (await other.Client.GetAsync($"work-orders/{id}/comments")).Refusal);
        Assert.Equal(NotFound, (await other.Client.GetAsync($"work-orders/{id}/mention-candidates")).Refusal);
    }

    [Theory]
    [InlineData("  ")]
    [InlineData(null)]
    public async Task AnEmptyCommentIsRefused(string? text)
    {
        var id = await CreateWorkAsync();

        var refused = await CommentAsync(Admin, id, text!);

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal(["text"], refused.Fields);
    }

    [Fact]
    public async Task ACommentHasAtMostTwoThousandCharacters()
    {
        var id = await CreateWorkAsync();

        Assert.Equal(HttpStatusCode.Created, (await CommentAsync(Admin, id, new string('a', 2000))).Status);
        Assert.Equal(["text"], (await CommentAsync(Admin, id, new string('a', 2001))).Fields);
    }

    [Fact]
    public async Task ARepeatedRequestWritesOneComment()
    {
        var id = await CreateWorkAsync();
        var body = new { text = "Once.", mentions = Array.Empty<Guid>() };
        var key = Guid.NewGuid().ToString();

        await Admin.PostAsync($"work-orders/{id}/comments", body, key);
        await Admin.PostAsync($"work-orders/{id}/comments", body, key);

        Assert.Single(ItemsOf(await Admin.ReadAsync($"work-orders/{id}/comments")));
    }

    [Fact]
    public async Task ACommentMentionsAtMostTwentyPeople()
    {
        var people = new List<Guid>();
        for (var number = 0; number < 21; number++)
        {
            people.Add(await Admin.AddMemberAsync($"planner{number}", Role.Planner));
        }

        var id = await CreateWorkAsync();

        var refused = await CommentAsync(Admin, id, "All of you.", [.. people]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "comment.too_many_mentions"), refused.Refusal);
        Assert.Empty(ItemsOf(await Admin.ReadAsync($"work-orders/{id}/comments")));
        Assert.Equal(
            HttpStatusCode.Created, (await CommentAsync(Admin, id, "Twenty.", [.. people.Take(20), people[0]])).Status);
    }

    [Fact]
    public async Task OnlyPeopleWhoSeeTheWorkCanBeMentioned()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        var assignee = await SignInAsync("assignee", Role.Technician);
        var inTeam = await SignInAsync("in-team", Role.Technician);
        var requesterInTeam = await SignInAsync("requester", Role.Requester);
        var former = await SignInAsync("former", Role.Planner);
        await Organization.DeactivateMemberAsync(former.Email);
        var elsewhere = await SignInAsync("elsewhere", Role.Planner);
        var annex = await Admin.AddFacilityAsync("ANNEX");
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $1 WHERE membership_id = $2", annex, elsewhere.Member);
        var team = await CreateTeamAsync(inTeam.Member, assignee.Member);
        var open = await CreateWorkAsync(team: team);
        var assigned = await CreateWorkAsync(assignee.Member, team);
        Person[] everybody = [planner, assignee, inTeam, requesterInTeam, elsewhere];

        foreach (var (id, expected) in new[]
        {
            (open, new[] { planner, assignee, inTeam }), (assigned, [planner, assignee]),
        })
        {
            var candidates = ItemsOf(await Admin.ReadAsync($"work-orders/{id}/mention-candidates"));
            Assert.Equal(
                expected.Select(person => person.Member).Order(),
                candidates.Select(row => row.GetProperty("id").GetGuid()).Order());

            // The list has its own rule. This proves that it names exactly the people who can open the work.
            var readers = new List<Guid>();
            foreach (var person in everybody)
            {
                if ((await person.Client.GetAsync($"work-orders/{id}")).Status == HttpStatusCode.OK)
                {
                    readers.Add(person.Member);
                }
            }

            Assert.Equal(expected.Select(person => person.Member).Order(), readers.Order());
        }

        Assert.Equal(WrongMention, (await CommentAsync(Admin, assigned, "You?", inTeam.Member)).Refusal);
        Assert.Equal(WrongMention, (await CommentAsync(Admin, open, "You?", planner.Member, former.Member)).Refusal);
        Assert.Equal(WrongMention, (await CommentAsync(Admin, open, "You?", Guid.NewGuid())).Refusal);
        var found = ItemsOf(await Admin.ReadAsync($"work-orders/{open}/mention-candidates?search=in-te"));
        Assert.Equal([inTeam.Email], found.Select(row => TextOf(row, "name")));
    }

    [Fact]
    public async Task ACommentNeverReachesThePortal()
    {
        const string Secret = "The tenant pays late.";
        var requester = await SignInAsync("requester", Role.Requester);
        var id = await RequestAsync(requester.Client);
        Assert.Equal(HttpStatusCode.Created, (await CommentAsync(Admin, id, Secret)).Status);

        var request = await requester.Client.GetAsync($"requests/mine/{id}");

        Assert.Equal(HttpStatusCode.OK, request.Status);
        Assert.DoesNotContain(Secret, request.Body.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("omment", request.Body.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, (await requester.Client.GetAsync($"work-orders/{id}/comments")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await CommentAsync(requester.Client, id)).Status);
    }
}
