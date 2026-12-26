using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.UnitTests;

public sealed class RoutingDecisionTests
{
    private static readonly Guid One = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();
    private static readonly Guid Field = Guid.NewGuid();
    private static readonly HashSet<Guid> Nothing = [];

    private static readonly RoutingResult ToOne = new(new Assignment(null, One, null));
    private static readonly RoutingResult ToOther = new(new Assignment(null, Other, null));

    /// <summary>Pairs of conditions with the same rank, and whether one request could fit both.</summary>
    public static TheoryData<RoutingConditions, RoutingConditions, bool> Pairs => new()
    {
        { new(), new(), true },
        { new(CategoryId: One), new(CategoryId: One), true },
        { new(CategoryId: One), new(CategoryId: Other), false },
        { new(FacilityId: One), new(FacilityId: Other), false },
        { new(AssetId: One), new(AssetId: Other), false },
        { new(DefinitionId: One), new(DefinitionId: Other), false },
        { new(FacilityId: One), new(CategoryId: One), true },
        { new(DepartmentId: One), new(DepartmentId: Other), true },
        { WithAnswer(new(Field, OptionId: One)), WithAnswer(new(Field, OptionId: Other)), false },
        { WithAnswer(new(Field, Yes: true)), WithAnswer(new(Field, Yes: false)), false },
        { WithAnswer(new(Field, Yes: true)), WithAnswer(new(Field, Yes: true)), true },
        { WithAnswer(new(Field, Yes: true)), WithAnswer(new(Guid.NewGuid(), Yes: false)), true },
    };

    [Theory]
    [MemberData(nameof(Pairs))]
    public void RulesContradictWhenOneRequestFitsBoth(RoutingConditions first, RoutingConditions second, bool canMeet)
    {
        var rules = new[] { Rule(first, ToOne), Rule(second, ToOther) };

        var found = RoutingDecision.FindContradiction(rules, Nothing);

        Assert.Equal(canMeet ? (rules[0], rules[1]) : null, found);
    }

    [Fact]
    public void AQuestionWithSeveralAnswersCanMeetTwoOptions()
    {
        var rules = new[]
        {
            Rule(WithAnswer(new(Field, OptionId: One)), ToOne), Rule(WithAnswer(new(Field, OptionId: Other)), ToOther),
        };

        Assert.NotNull(RoutingDecision.FindContradiction(rules, new HashSet<Guid> { Field }));
    }

    [Fact]
    public void AnotherOrderAnotherRankOrTheSameResultIsNoContradiction()
    {
        var approvers = new[] { new RoutingApprover(One, 60) };
        var same = new[] { new RoutingApprover(One, 60) };

        Assert.Null(RoutingDecision.FindContradiction([Rule(new(), ToOne), Rule(new(), ToOther, order: 2)], Nothing));
        Assert.Null(RoutingDecision.FindContradiction([Rule(new(), ToOne), Rule(new(CategoryId: One), ToOther)], Nothing));
        Assert.Null(RoutingDecision.FindContradiction(
            [Rule(new(), ToOne with { Approvers = approvers }), Rule(new(), ToOne with { Approvers = same })], Nothing));
        Assert.NotNull(RoutingDecision.FindContradiction(
            [Rule(new(), ToOne with { Approvers = approvers }), Rule(new(), ToOne)], Nothing));
        Assert.NotNull(RoutingDecision.FindContradiction(
            [Rule(new(), ToOne with { EstimateMinutes = 30 }), Rule(new(), ToOne)], Nothing));
    }

    private static RoutingConditions WithAnswer(RoutingAnswer answer) => new(DefinitionId: One, Answers: [answer]);

    private static RoutingRule Rule(RoutingConditions conditions, RoutingResult result, int order = 1) =>
        new(Guid.NewGuid(), "Rule", order, conditions, result);
}
