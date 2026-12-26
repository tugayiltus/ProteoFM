using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;

namespace ProteoFM.IntegrationTests;

/// <summary>The shared keys are never readable on the disk, and an upgrade keeps them.</summary>
public sealed class KeyRingTests : IDisposable
{
    private const string Purpose = "test";
    private const string Secret = "a value from before the upgrade";
    private readonly string directory = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private readonly KeyCertificate certificate = new();

    [Fact]
    public void ANewKeyIsNotReadableAndEveryProcessOpensIt()
    {
        var written = CreateProtector(certificate.Path).Protect(Secret);

        Assert.Equal(Secret, CreateProtector(certificate.Path).Unprotect(written));
        var file = File.ReadAllText(Assert.Single(Directory.GetFiles(directory)));
        Assert.Contains("encryptedSecret", file, StringComparison.Ordinal);
        Assert.DoesNotContain("<value>", file, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUpgradeEncryptsTheReadableKeyAndKeepsIt()
    {
        var written = CreateEarlierProtector().Protect(Secret);
        var path = Assert.Single(Directory.GetFiles(directory));
        var masterKey = File.ReadAllText(path).Split("<value>")[1].Split("</value>")[0];

        // The API and the worker start at the same time.
        Parallel.For(0, 4, _ => Assert.Equal(Secret, CreateProtector(certificate.Path).Unprotect(written)));

        Assert.Equal([path], Directory.GetFiles(directory));
        Assert.DoesNotContain(masterKey, File.ReadAllText(path), StringComparison.Ordinal);
        var stable = File.ReadAllText(path);
        Assert.Equal(Secret, CreateProtector(certificate.Path).Unprotect(written));
        Assert.Equal(stable, File.ReadAllText(path));
    }

    [Fact]
    public void AnotherCertificateStopsTheStartInsteadOfMakingNewKeys()
    {
        CreateProtector(certificate.Path).Protect(Secret);
        using var other = new KeyCertificate();

        var error = Assert.Throws<InvalidOperationException>(() => CreateProtector(other.Path));

        Assert.Contains("DataProtection:CertificateFile", error.Message, StringComparison.Ordinal);
        Assert.Single(Directory.GetFiles(directory));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("missing.pem")]
    [InlineData("empty.pem")]
    public void WithoutAUsableCertificateNothingStarts(string? name)
    {
        File.WriteAllText(Path.Combine(directory, "empty.pem"), string.Empty);

        var error = Assert.Throws<InvalidOperationException>(
            () => CreateProtector(name is null ? null : Path.Combine(directory, name)));

        Assert.Contains("DataProtection:CertificateFile", error.Message, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        certificate.Dispose();
        Directory.Delete(directory, recursive: true);
    }

    private IDataProtector CreateProtector(string? certificatePath)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
        [
            new("DataProtection:KeysPath", directory),
            new("DataProtection:CertificateFile", certificatePath),
        ]).Build();
        var services = new ServiceCollection().AddSharedKeys(configuration);
        services.AddDataProtection().SetApplicationName(nameof(KeyRingTests));
        return services.BuildServiceProvider().GetDataProtector(Purpose);
    }

    // The same registration as in the versions that kept the keys readable.
    private IDataProtector CreateEarlierProtector()
    {
        var services = new ServiceCollection();
        services.AddDataProtection().SetApplicationName(nameof(KeyRingTests))
            .PersistKeysToFileSystem(new DirectoryInfo(directory));
        return services.BuildServiceProvider().GetDataProtector(Purpose);
    }
}
