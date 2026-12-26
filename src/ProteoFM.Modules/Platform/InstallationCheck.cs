using System.Net;
using Microsoft.Extensions.Configuration;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Mail;
using ProteoFM.Modules.Sms;

namespace ProteoFM.Modules.Platform;

/// <summary>
/// Stops the start of an installation that still has settings of the example: a mail box for development, mail without
/// encryption, known passwords or names that belong to nobody. Only a setting of its own turns the check off, so no
/// installation becomes a real one by accident.
/// </summary>
public static class InstallationCheck
{
    private const string Development = "Installation:Development";
    private const string MailCatcher = "mail-catcher";
    private const string HealthCheckHost = "localhost";
    private const int ShortestSecret = 12;

    // The names of the development mail boxes in a Compose file.
    private static readonly string[] MailBoxes = ["mail", "mailpit", "mailhog", "mailcatcher"];

    // RFC 2606 and RFC 6761: nobody can own these names.
    private static readonly string[] ReservedNames =
        ["localhost", "test", "example", "invalid", "example.com", "example.net", "example.org"];

    private static readonly string[] KnownSecrets =
        ["administrator", "change-me-now", "changemechangeme", "minioadmin123", "passwordpassword", "postgrespassword"];

    /// <param name="configuration">The settings of the process.</param>
    /// <param name="answersRequests">True for the API, which has to know the public name of the installation.</param>
    /// <exception cref="InvalidOperationException">Names every setting to change, and never its value.</exception>
    public static void Require(IConfiguration configuration, bool answersRequests)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (IsDevelopment(configuration))
        {
            return;
        }

        List<string> problems = [.. FindMailProblems(configuration), .. FindSecretProblems(configuration)];
        if (configuration.GetSection(SmsOptions.Section).Get<SmsOptions>()?.Adapter == SmsAdapter.Test)
        {
            problems.Add("Sms__Adapter must not write the text messages into the mail box for development.");
        }

        if (answersRequests && !NamesItself(configuration["AllowedHosts"]))
        {
            problems.Add("AllowedHosts must hold the public name of the installation (PROTEOFM_DOMAIN).");
        }

        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                "These settings are not fit for a real installation. Change them, or set Installation__Development=true "
                + "on a computer that serves nobody else." + string.Concat(problems.Select(problem => $"\n- {problem}")));
        }
    }

    private static bool IsDevelopment(IConfiguration configuration) =>
        configuration[Development] is { Length: > 0 } value
        && (bool.TryParse(value, out var isDevelopment)
            ? isDevelopment
            : throw new InvalidOperationException("Installation__Development must be true or false."));

    private static IEnumerable<string> FindMailProblems(IConfiguration configuration)
    {
        if ((configuration["COMPOSE_PROFILES"] ?? string.Empty)
            .Split(',', StringSplitOptions.TrimEntries).Contains(MailCatcher, StringComparer.OrdinalIgnoreCase))
        {
            yield return "COMPOSE_PROFILES must not start the mail box for development.";
        }

        var mail = configuration.GetSection(MailOptions.Section).Get<MailOptions>() ?? new MailOptions();
        if (mail.Host is { Length: > 0 } host)
        {
            if (IsReserved(host) || MailBoxes.Contains(host, StringComparer.OrdinalIgnoreCase))
            {
                yield return "Mail__Host must be a real mail server.";
            }

            if (mail.Security == MailSecurity.None)
            {
                yield return "Mail__Security must be StartTls or Tls.";
            }

            if (mail.From is null || IsReserved(mail.From.Split('@')[^1]))
            {
                yield return "Mail__From must be an address of the organization that runs the installation.";
            }

            if (mail.PublicUrl is null)
            {
                yield return "Mail__PublicUrl is missing, so no message could hold a link.";
            }
        }

        if (mail.PublicUrl is { } address
            && (!address.IsAbsoluteUri || address.Scheme != Uri.UriSchemeHttps || IsReserved(address.IdnHost)))
        {
            yield return "Mail__PublicUrl must be the public address of the installation and start with https.";
        }
    }

    private static IEnumerable<string> FindSecretProblems(IConfiguration configuration)
    {
        if (IsWeak(configuration.GetSection(DatabaseOptions.Section).Get<DatabaseOptions>()?.ReadCredential()))
        {
            yield return $"Database__PasswordFile must hold a random password of at least {ShortestSecret} characters.";
        }

        if (IsWeak(configuration.GetSection(StorageOptions.Section).Get<StorageOptions>()?.ReadKeys().SecretKey))
        {
            yield return $"Storage__CredentialsFile must hold a random key of at least {ShortestSecret} characters.";
        }
    }

    private static bool IsWeak(string? value) =>
        value is null || value.Length < ShortestSecret || value.Distinct().Count() < ShortestSecret / 2
        || KnownSecrets.Contains(value, StringComparer.OrdinalIgnoreCase);

    // The health check inside the container asks for "localhost", so that name may stand beside the real one.
    private static bool NamesItself(string? allowed)
    {
        var names = (allowed ?? string.Empty)
            .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(name => !name.Equals(HealthCheckHost, StringComparison.OrdinalIgnoreCase)).ToList();
        return names.Count > 0 && names.TrueForAll(name => name != "*" && !IsReserved(name));
    }

    private static bool IsReserved(string host)
    {
        var name = host.Trim().TrimEnd('.');
        return (IPAddress.TryParse(name.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address))
            || Array.Exists(ReservedNames, reserved =>
                name.Equals(reserved, StringComparison.OrdinalIgnoreCase)
                || name.EndsWith($".{reserved}", StringComparison.OrdinalIgnoreCase));
    }
}
