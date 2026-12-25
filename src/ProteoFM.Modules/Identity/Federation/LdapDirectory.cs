using System.Diagnostics.CodeAnalysis;
using System.Collections.Concurrent;
using System.DirectoryServices.Protocols;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ProteoFM.Modules.Identity.Federation;

/// <param name="Code">Names the problem, or is null when the provider can be used.</param>
/// <param name="AuthorityKey">Identifies the directory itself, whichever server answered.</param>
/// <param name="Sample">The sample person, if the directory knows exactly one with this login.</param>
internal sealed record LdapTestResult(string? Code, string? AuthorityKey, ProvenIdentity? Sample);

/// <summary>
/// Checks people against an LDAP directory. The client library blocks its thread, so each provider gets only a few
/// threads at a time. A directory that hangs cannot stop the sign-ins of others.
/// </summary>
public sealed partial class LdapDirectory(
    IOptions<FederationOptions> options, ApprovedDestinations destinations, ILogger<LdapDirectory> logger)
{
    private const int ParallelPerProvider = 8;
    private const int InvalidCredentials = 49;

    // Smaller codes are answers of the server. The library uses this one and larger or negative ones for itself.
    private const int FirstLibraryError = 81;
    private const int MatchLimit = 2;
    private const string AnyEntry = "(objectClass=*)";
    private const string MailAttribute = "mail";
    private const string DisplayNameAttribute = "displayName";
    private const string CommonNameAttribute = "cn";
    private const string NamingContextsAttribute = "namingContexts";
    private const string Unreachable = "unreachable";
    private const string NotApproved = "destination_not_approved";
    private const string TlsFailed = "tls_failed";
    private const string ClientRejected = "client_rejected";
    private const int StartTlsAttempts = 5;
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan TotalTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan StartTlsPause = TimeSpan.FromMilliseconds(50);
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> slots = new();

    /// <param name="mayTry">
    /// Decides by the subject whether a password of this person may be tried. A directory treats different
    /// spellings of a login as equal, so only the entry that it found tells who is meant.
    /// </param>
    /// <returns>The person, or null when the directory does not accept the login and the password.</returns>
    /// <exception cref="LdapUnavailableException">No server of the directory could answer.</exception>
    internal Task<ProvenIdentity?> VerifyAsync(
        FederatedProvider provider, string secret, string login, string password, Func<string, bool> mayTry,
        CancellationToken cancellationToken)
    {
        var settings = provider.Settings.Ldap!;

        return RunAsync(provider, secret, (connection, server) =>
        {
            var person = FindPerson(connection, settings, login) is { } found
                && ReadSubject(found, settings.SubjectAttribute) is { } subject && mayTry(subject)
                    ? found
                    : null;

            // An unknown login costs the same work as a wrong password, so the time does not tell them apart.
            var name = person?.DistinguishedName ?? $"{CommonNameAttribute}={Guid.NewGuid()},{settings.BaseDn}";
            using var own = Connect(server, settings);
            return Accepts(own, name, password) && person is not null ? Describe(person, settings) : null;
        }, cancellationToken);
    }

    internal async Task<LdapTestResult> TestAsync(
        FederatedProvider provider, string secret, string? sampleLogin, CancellationToken cancellationToken)
    {
        var settings = provider.Settings.Ldap!;
        try
        {
            return await RunAsync(provider, secret, (connection, _) =>
            {
                if (ReadEntry(connection, settings.BaseDn, CommonNameAttribute) is null)
                {
                    return new LdapTestResult("base_not_found", null, null);
                }

                if (ReadAuthority(connection, settings) is not { } authority)
                {
                    return new LdapTestResult("authority_missing", null, null);
                }

                var sample = string.IsNullOrWhiteSpace(sampleLogin)
                    ? null
                    : FindPerson(connection, settings, sampleLogin.Trim());
                return new LdapTestResult(
                    null, $"ldap:{authority}", sample is null ? null : Describe(sample, settings));
            }, cancellationToken);
        }
        catch (LdapUnavailableException problem)
        {
            return new LdapTestResult(problem.Code, null, null);
        }
    }

    /// <summary>Makes text safe inside a search filter (RFC 4515).</summary>
    internal static string Escape(string text)
    {
        var escaped = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (character is '\\' or '*' or '(' or ')' or < ' ')
            {
                escaped.Append(CultureInfo.InvariantCulture, $"\\{(int)character:x2}");
            }
            else
            {
                escaped.Append(character);
            }
        }

        return escaped.ToString();
    }

    private static SearchResultEntry? FindPerson(LdapConnection connection, LdapSettings settings, string login)
    {
        var request = new SearchRequest(
            settings.BaseDn, $"({settings.LoginAttribute}={Escape(login)})", SearchScope.Subtree,
            NameOf(settings.SubjectAttribute), MailAttribute, DisplayNameAttribute, CommonNameAttribute)
        {
            // Two are enough to see that the login is ambiguous.
            SizeLimit = MatchLimit,
            TimeLimit = AnswerTimeout,
        };
        try
        {
            var found = ((SearchResponse)connection.SendRequest(request, AnswerTimeout)).Entries;
            return found.Count == 1 ? found[0] : null;
        }
        catch (DirectoryOperationException problem)
            when (problem.Response?.ResultCode == ResultCode.SizeLimitExceeded)
        {
            return null;
        }
    }

    private static SearchResultEntry? ReadEntry(LdapConnection connection, string name, string attribute)
    {
        try
        {
            var request = new SearchRequest(name, AnyEntry, SearchScope.Base, attribute);
            var found = ((SearchResponse)connection.SendRequest(request, AnswerTimeout)).Entries;
            return found.Count == 1 ? found[0] : null;
        }
        catch (DirectoryOperationException problem)
            when (problem.Response?.ResultCode is ResultCode.NoSuchObject or ResultCode.InvalidDNSyntax)
        {
            return null;
        }
    }

    // The top entry identifies the directory. A narrower search base must not turn known people into strangers.
    private static string? ReadAuthority(LdapConnection connection, LdapSettings settings)
    {
        var top = ReadTexts(ReadEntry(connection, string.Empty, NamingContextsAttribute), NamingContextsAttribute)
            .Where(name => name.Length > 0 && (settings.BaseDn.Equals(name, StringComparison.OrdinalIgnoreCase)
                || settings.BaseDn.EndsWith($",{name}", StringComparison.OrdinalIgnoreCase)))
            .MaxBy(name => name.Length);
        return top is null
            ? null
            : ReadSubject(ReadEntry(connection, top, NameOf(settings.SubjectAttribute)), settings.SubjectAttribute);
    }

    private static ProvenIdentity Describe(SearchResultEntry person, LdapSettings settings) => new(
        ReadSubject(person, settings.SubjectAttribute) ?? string.Empty,
        ReadTexts(person, MailAttribute).FirstOrDefault(),
        ReadTexts(person, DisplayNameAttribute).Concat(ReadTexts(person, CommonNameAttribute)).FirstOrDefault(),
        UpstreamSessionId: null);

    private static string? ReadSubject(SearchResultEntry? entry, LdapSubjectKey attribute)
    {
        if (attribute == LdapSubjectKey.EntryUuid)
        {
            return Guid.TryParse(ReadTexts(entry, NameOf(attribute)).FirstOrDefault(), out var id) ? $"{id}" : null;
        }

        return entry?.Attributes[NameOf(attribute)]?.GetValues(typeof(byte[])) is [byte[] { Length: 16 } bytes]
            ? $"{new Guid(bytes)}"
            : null;
    }

    private static IEnumerable<string> ReadTexts(SearchResultEntry? entry, string attribute) =>
        entry?.Attributes[attribute]?.GetValues(typeof(string)).OfType<string>() ?? [];

    private static string NameOf(LdapSubjectKey attribute) =>
        attribute == LdapSubjectKey.EntryUuid ? "entryUUID" : "objectGUID";

    /// <returns>False when the server refuses the password. Every other problem is an exception.</returns>
    /// <summary>
    /// A directory may answer a bind without a password with success, although nobody has proved anything. The
    /// LDAP library ends a password at the first zero character, so such a password could arrive empty.
    /// </summary>
    internal static bool IsPassword([NotNullWhen(true)] string? password) =>
        !string.IsNullOrWhiteSpace(password) && !password.Contains('\0', StringComparison.Ordinal);

    private static bool Accepts(LdapConnection connection, string name, string password)
    {
        if (!IsPassword(password))
        {
            return false;
        }

        try
        {
            connection.Bind(new NetworkCredential(name, password));
            return true;
        }
        catch (LdapException problem) when (problem.ErrorCode == InvalidCredentials)
        {
            return false;
        }
    }

    /// <summary>Tells whether the server itself refused, which proves that the connection works.</summary>
    private static bool IsAnswer(DirectoryException problem) => problem is DirectoryOperationException
        or LdapException { ErrorCode: > 0 and < FirstLibraryError };

    private static async Task<bool> IsReachableAsync(
        (string Host, int Port) server, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(ConnectTimeout);
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(server.Host, server.Port, limit.Token);
            return true;
        }
        catch (Exception problem) when (problem is SocketException
            || (problem is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "LDAP provider {ProviderId}: {Problem} at {Server} ({Detail}).")]
    private static partial void LogProblem(
        ILogger logger, Guid providerId, string problem, string server, string detail);

    private LdapConnection Connect((string Host, int Port) server, LdapSettings settings)
    {
        var connection = new LdapConnection(
            new LdapDirectoryIdentifier(server.Host, server.Port, fullyQualifiedDnsHostName: true, connectionless: false))
        {
            AuthType = AuthType.Basic,
            AutoBind = false,
            Timeout = AnswerTimeout,
        };
        try
        {
            var session = connection.SessionOptions;
            session.ProtocolVersion = 3;

            // A referral could lead the bind to a server that nobody approved.
            session.ReferralChasing = ReferralChasingOptions.None;
            // Windows has no such setting and always uses its own certificate store.
            if (!OperatingSystem.IsWindows() && options.Value.TrustedCertificatesPath is { Length: > 0 } authorities)
            {
                session.TrustedCertificatesDirectory = authorities;
                session.StartNewTlsSessionContext();
            }

            if (settings.Security == LdapSecurity.Ldaps)
            {
                session.SecureSocketLayer = true;
            }
            else
            {
                // The library opens the connection with the first request, and StartTLS needs an open one.
                ReadEntry(connection, string.Empty, NamingContextsAttribute);
                StartTls(session);
            }

            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>
    /// OpenLDAP answers a search shortly before it closes it, and refuses StartTLS with "operations error" until then.
    /// Nothing secret was sent yet, so asking again is safe.
    /// </summary>
    private static void StartTls(LdapSessionOptions session)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                session.StartTransportLayerSecurity(null);
                return;
            }
            catch (TlsOperationException problem) when (attempt < StartTlsAttempts
                && problem.Response?.ResultCode == ResultCode.OperationsError)
            {
                Thread.Sleep(StartTlsPause);
            }
        }
    }

    /// <summary>Runs work on the first server that is reachable, proves itself and accepts the search account.</summary>
    private async Task<T> RunAsync<T>(
        FederatedProvider provider, string secret, Func<LdapConnection, (string Host, int Port), T> work,
        CancellationToken cancellationToken)
    {
        var slot = slots.GetOrAdd(provider.Id, _ => new SemaphoreSlim(ParallelPerProvider));
        if (!await slot.WaitAsync(AnswerTimeout, cancellationToken))
        {
            throw new LdapUnavailableException(Unreachable);
        }

        var running = RunOnServersAsync();
        try
        {
            return await running.WaitAsync(TotalTimeout, cancellationToken);
        }
        catch (TimeoutException)
        {
            LogProblem(logger, provider.Id, Unreachable, "all servers", "no answer in time");
            throw new LdapUnavailableException(Unreachable);
        }

        async Task<T> RunOnServersAsync()
        {
            try
            {
                var code = Unreachable;
                foreach (var name in provider.Settings.Ldap!.Servers)
                {
                    var server = ProviderValidation.ParseServer(name)!.Value;

                    // The settings were checked when they were saved, but an operator may have removed the host since.
                    if (!destinations.Allows(server.Host, server.Port))
                    {
                        LogProblem(logger, provider.Id, NotApproved, name, "not in Federation:ApprovedHosts");
                        code = NotApproved;
                        continue;
                    }

                    if (!await IsReachableAsync(server, cancellationToken))
                    {
                        LogProblem(logger, provider.Id, Unreachable, name, "no connection");
                        continue;
                    }

                    var (connection, problem) = await Task.Run(
                        () => Open(provider, name, server, secret), CancellationToken.None);
                    if (connection is null)
                    {
                        code = problem!;
                        continue;
                    }

                    // From here on the person's password may be on its way, so no other server gets a chance.
                    using (connection)
                    {
                        return await Task.Run(() => Use(provider, name, () => work(connection, server)), CancellationToken.None);
                    }
                }

                throw new LdapUnavailableException(code);
            }
            finally
            {
                // A thread that still hangs after the timeout keeps its slot until it really ends.
                slot.Release();
            }
        }
    }

    private (LdapConnection? Connection, string? Problem) Open(
        FederatedProvider provider, string name, (string Host, int Port) server, string secret)
    {
        LdapConnection? connection = null;
        try
        {
            connection = Connect(server, provider.Settings.Ldap!);
            if (Accepts(connection, provider.Settings.Ldap!.BindDn, secret))
            {
                return (connection, null);
            }

            connection.Dispose();
            LogProblem(logger, provider.Id, ClientRejected, name, "the search account was refused");
            throw new LdapUnavailableException(ClientRejected);
        }
        catch (DirectoryException problem) when (IsAnswer(problem))
        {
            connection?.Dispose();
            LogProblem(logger, provider.Id, ClientRejected, name, problem.Message);
            throw new LdapUnavailableException(ClientRejected);
        }
        catch (DirectoryException problem)
        {
            // The server accepted a plain connection just before, so the encryption is what failed.
            connection?.Dispose();
            LogProblem(logger, provider.Id, TlsFailed, name, problem.Message);
            return (null, TlsFailed);
        }
    }

    private T Use<T>(FederatedProvider provider, string name, Func<T> work)
    {
        try
        {
            return work();
        }
        catch (DirectoryException problem)
        {
            LogProblem(logger, provider.Id, "directory_failed", name, problem.Message);
            throw new LdapUnavailableException("directory_failed");
        }
    }
}

/// <param name="code">The same codes as in the provider's test.</param>
internal sealed class LdapUnavailableException(string code) : Exception($"The directory cannot be used: {code}.")
{
    public string Code { get; } = code;
}
