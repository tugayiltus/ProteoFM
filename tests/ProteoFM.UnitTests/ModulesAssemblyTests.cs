using ProteoFM.Modules;

namespace ProteoFM.UnitTests;

public sealed class ModulesAssemblyTests
{
    [Fact]
    public void ModulesAssemblyUsesProductName() =>
        Assert.Equal("ProteoFM.Modules", typeof(ModulesAssembly).Assembly.GetName().Name);
}
