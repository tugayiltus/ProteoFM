using ProteoFM.Modules.Procedures;
using static ProteoFM.UnitTests.ProcedureSamples;

namespace ProteoFM.UnitTests;

public sealed class TemplateLinksTests
{
    [Theory]
    [InlineData("1>2", "")]
    [InlineData("1>1", "1 1")]
    [InlineData("1>2 2>1", "1 2 1")]
    [InlineData("1>2 2>3 3>4 4>1", "1 2 3 4 1")]
    [InlineData("1>2 1>3 2>4 3>4", "")]
    [InlineData("1>2 2>3 3>1 1>3", "1 3 1")]
    [InlineData("1>2 2>3 3>2", "")]
    public void AFailedStepCannotLeadBackToItsTemplate(string links, string circle)
    {
        var parsed = links.Split(' ').Select(link => link.Split('>')).Select(ends => new TemplateLink(Parse(ends[0]), Parse(ends[1])));

        var found = TemplateLinks.FindCircle(parsed, Id(1));

        Assert.Equal(circle.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Parse), found);
    }

    private static Guid Parse(string number) => Id(int.Parse(number, System.Globalization.CultureInfo.InvariantCulture));
}
