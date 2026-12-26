using System.Reflection;

namespace ProteoFM.ArchitectureTests;

public sealed class DependencyTests
{
    [Theory]
    [InlineData("ProteoFM.Modules", "")]
    [InlineData("ProteoFM.Images", "")]
    [InlineData("ProteoFM.Api", "ProteoFM.Modules")]
    [InlineData("ProteoFM.Worker", "ProteoFM.Modules")]
    [InlineData("ProteoFM.Migrator", "ProteoFM.Modules")]
    public void ProjectReferencesOnlyAllowedProductAssemblies(string assembly, string allowed)
    {
        var references = Assembly.Load(assembly).GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => name.StartsWith("ProteoFM.", StringComparison.Ordinal));

        Assert.All(references, name => Assert.Equal(allowed, name));
    }
}
