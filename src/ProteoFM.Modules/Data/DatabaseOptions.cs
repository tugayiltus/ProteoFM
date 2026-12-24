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

    public string ToConnectionString()
    {
        var password = PasswordFile is null ? Password : File.ReadAllText(PasswordFile).Trim();
        return string.IsNullOrEmpty(password)
            ? throw new InvalidOperationException("Database:Password or Database:PasswordFile is required.")
            : new NpgsqlConnectionStringBuilder
            {
                Host = Host,
                Port = Port,
                Database = Name,
                Username = User,
                Password = password,
            }.ConnectionString;
    }
}
