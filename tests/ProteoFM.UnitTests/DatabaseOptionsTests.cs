using Npgsql;
using ProteoFM.Modules.Data;

namespace ProteoFM.UnitTests;

public sealed class DatabaseOptionsTests
{
    [Fact]
    public void PasswordFileWinsAndLosesItsTrailingNewline()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "from-file\n");
            var options = Create();
            options.Password = "from-setting";
            options.PasswordFile = file;

            Assert.Equal("from-file", new NpgsqlConnectionStringBuilder(options.ToConnectionString()).Password);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void PasswordCannotInjectConnectionSettings()
    {
        const string Password = "a;Host=elsewhere;Username=postgres";
        var options = Create();
        options.Password = Password;

        var parsed = new NpgsqlConnectionStringBuilder(options.ToConnectionString());

        Assert.Equal("database", parsed.Host);
        Assert.Equal(Password, parsed.Password);
    }

    [Fact]
    public void MissingPasswordStopsTheProgram() =>
        Assert.Throws<InvalidOperationException>(() => Create().ToConnectionString());

    private static DatabaseOptions Create() => new() { Host = "database", Name = "proteofm", User = "proteofm_api" };
}
