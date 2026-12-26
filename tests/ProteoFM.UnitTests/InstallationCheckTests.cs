using Microsoft.Extensions.Configuration;
using ProteoFM.Modules.Platform;

namespace ProteoFM.UnitTests;

public sealed class InstallationCheckTests
{
    private const string Random = "q7Zt4nVb2Xw9Ls6R";

    [Fact]
    public void ARealInstallationStarts()
    {
        InstallationCheck.Require(Configure(), answersRequests: true);
        InstallationCheck.Require(Configure(), answersRequests: false);
    }

    [Theory]
    [InlineData("COMPOSE_PROFILES", "mail-catcher", "COMPOSE_PROFILES")]
    [InlineData("Mail:Host", "mail", "Mail__Host")]
    [InlineData("Mail:Host", "Mailpit", "Mail__Host")]
    [InlineData("Mail:Host", "127.0.0.1", "Mail__Host")]
    [InlineData("Mail:Host", "smtp.example.com", "Mail__Host")]
    [InlineData("Mail:Security", "None", "Mail__Security")]
    [InlineData("Mail:From", "no-reply@proteofm.test", "Mail__From")]
    [InlineData("Mail:From", null, "Mail__From")]
    [InlineData("Mail:PublicUrl", "https://localhost:8443", "Mail__PublicUrl")]
    [InlineData("Mail:PublicUrl", "https://[::1]:8443", "Mail__PublicUrl")]
    [InlineData("Mail:PublicUrl", "https://fm.example.org", "Mail__PublicUrl")]
    [InlineData("Mail:PublicUrl", "http://fm.proteofm.net", "Mail__PublicUrl")]
    [InlineData("Mail:PublicUrl", null, "Mail__PublicUrl")]
    [InlineData("AllowedHosts", "localhost;localhost", "AllowedHosts")]
    [InlineData("AllowedHosts", "*", "AllowedHosts")]
    [InlineData("AllowedHosts", "fm.example.com;localhost", "AllowedHosts")]
    [InlineData("AllowedHosts", null, "AllowedHosts")]
    [InlineData("Database:Password", "postgres", "Database__PasswordFile")]
    [InlineData("Database:Password", "ChangeMeChangeMe", "Database__PasswordFile")]
    [InlineData("Storage:SecretKey", "minioadmin", "Storage__CredentialsFile")]
    [InlineData("Storage:SecretKey", "aaaaaaaaaaaaaaaa", "Storage__CredentialsFile")]
    [InlineData("Sms:Adapter", "Test", "Sms__Adapter")]
    public void ASettingOfTheExampleStopsTheStartAndIsNamedWithoutItsValue(string setting, string? value, string name)
    {
        var configuration = Configure(new KeyValuePair<string, string?>(setting, value));

        var error = Assert.Throws<InvalidOperationException>(
            () => InstallationCheck.Require(configuration, answersRequests: true));

        Assert.Contains($"\n- {name} ", error.Message, StringComparison.Ordinal);
        Assert.Single(error.Message.Split('\n').Skip(1));
        if (value is not null and not "*" and not "mail" and not "None")
        {
            Assert.DoesNotContain(value, error.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void EveryProblemIsNamedAtOnce()
    {
        var configuration = Configure(new("Mail:Security", "None"), new("AllowedHosts", "*"));

        var error = Assert.Throws<InvalidOperationException>(
            () => InstallationCheck.Require(configuration, answersRequests: true));

        Assert.Contains("Mail__Security", error.Message, StringComparison.Ordinal);
        Assert.Contains("AllowedHosts", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnInstallationWithoutMailStarts() =>
        InstallationCheck.Require(
            Configure(new("Mail:Host", null), new("Mail:From", null), new("Mail:PublicUrl", null)), answersRequests: true);

    [Fact]
    public void TheWorkerNeedsNoPublicName() =>
        InstallationCheck.Require(Configure(new KeyValuePair<string, string?>("AllowedHosts", null)), answersRequests: false);

    [Fact]
    public void OnlyTheExplicitSettingAllowsTheExample()
    {
        KeyValuePair<string, string?> mailBox = new("Mail:Host", "mail");

        InstallationCheck.Require(Configure(mailBox, new("Installation:Development", "true")), answersRequests: true);

        Assert.Throws<InvalidOperationException>(() => InstallationCheck.Require(
            Configure(mailBox, new("Installation:Development", "false")), answersRequests: true));
        Assert.Throws<InvalidOperationException>(() => InstallationCheck.Require(
            Configure(mailBox, new("ASPNETCORE_ENVIRONMENT", "Development")), answersRequests: true));
        Assert.Throws<InvalidOperationException>(() => InstallationCheck.Require(
            Configure(new KeyValuePair<string, string?>("Installation:Development", "maybe")), answersRequests: true));
    }

    private static IConfiguration Configure(params KeyValuePair<string, string?>[] changes)
    {
        var settings = new Dictionary<string, string?>
        {
            ["AllowedHosts"] = "fm.proteofm.net;localhost",
            ["Database:Password"] = Random,
            ["Mail:Host"] = "smtp.proteofm.net",
            ["Mail:From"] = "no-reply@proteofm.net",
            ["Mail:PublicUrl"] = "https://fm.proteofm.net",
            ["Storage:AccessKey"] = "proteofm",
            ["Storage:SecretKey"] = Random,
        };
        foreach (var (name, value) in changes)
        {
            settings[name] = value;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    }
}
