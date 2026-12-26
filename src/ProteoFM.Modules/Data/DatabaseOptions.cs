using System.ComponentModel.DataAnnotations;
using Npgsql;

namespace ProteoFM.Modules.Data;

/// <summary>Connection settings. The password comes from a file in every deployed environment.</summary>
public sealed class DatabaseOptions
{
    public const string Section = "Database";
    private const int DefaultPort = 5432;

    [Required]
    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = DefaultPort;

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public string User { get; set; } = string.Empty;

    public string? Password { get; set; }

    public string? PasswordFile { get; set; }

    /// <summary>Reads the password from its file, or from the settings when there is no file.</summary>
    internal string? ReadCredential() => PasswordFile is { } file ? File.ReadAllText(file).Trim() : Password;

    public string ToConnectionString()
    {
        var value = ReadCredential();
        return string.IsNullOrEmpty(value)
            ? throw new InvalidOperationException("Database:Password or Database:PasswordFile is required.")
            : new NpgsqlConnectionStringBuilder
            {
                Host = Host,
                Port = Port,
                Database = Name,
                Username = User,
                Password = value,
            }.ConnectionString;
    }
}
