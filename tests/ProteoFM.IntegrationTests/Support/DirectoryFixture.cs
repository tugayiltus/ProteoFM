using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>
/// Three OpenLDAP servers. The API trusts the authority behind the certificates of the first two only. These
/// tests need Linux, because the LDAP client of macOS cannot use a private certificate authority.
/// </summary>
public sealed class DirectoryFixture : IAsyncLifetime
{
    public const string Category = "Ldap";
    private readonly string trusted = Directory.CreateTempSubdirectory("proteofm-ca-").FullName;

    private X509Certificate2 authority = null!;

    public DirectoryServer First { get; private set; } = null!;

    public DirectoryServer Second { get; private set; } = null!;

    public DirectoryServer Untrusted { get; private set; } = null!;

    /// <summary>What the API needs in order to reach the servers.</summary>
    public Dictionary<string, string?> Settings => new()
    {
        ["Federation:TrustedCertificatesPath"] = trusted,
        ["Federation:ApprovedHosts:10"] = First.SecureAddress,
        ["Federation:ApprovedHosts:11"] = First.PlainAddress,
        ["Federation:ApprovedHosts:12"] = Second.SecureAddress,
        ["Federation:ApprovedHosts:13"] = Untrusted.SecureAddress,
        ["Federation:ApprovedHosts:14"] = DirectoryServer.ClosedAddress,
        ["Federation:ApprovedHosts:15"] = First.MisnamedAddress,
        ["Federation:ApprovedHosts:16"] = Untrusted.PlainAddress,
    };

    public async ValueTask InitializeAsync()
    {
        authority = CreateAuthority("Trusted");
        using var stranger = CreateAuthority("Stranger");
        await File.WriteAllTextAsync(Path.Combine(trusted, "ca.pem"), authority.ExportCertificatePem());

        // OpenSSL finds an authority by a file name made from its subject.
        using var rehash = Process.Start("openssl", ["rehash", trusted]);
        await rehash.WaitForExitAsync();
        Assert.Equal(0, rehash.ExitCode);

        First = new DirectoryServer("first", authority);
        Second = new DirectoryServer("second", authority);
        Untrusted = new DirectoryServer("untrusted", stranger);
        await Task.WhenAll(First.StartAsync(), Second.StartAsync(), Untrusted.StartAsync());
    }

    public async ValueTask DisposeAsync()
    {
        await First.DisposeAsync();
        await Second.DisposeAsync();
        await Untrusted.DisposeAsync();
        authority.Dispose();
        Directory.Delete(trusted, recursive: true);
    }

    /// <summary>A further trusted server for a test that stops it.</summary>
    public DirectoryServer CreateServer(string name) => new(name, authority);

    private static X509Certificate2 CreateAuthority(string name)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(2));
    }
}

/// <summary>One OpenLDAP server with the people "pat" and "sam" and two people who share a mail address.</summary>
public sealed class DirectoryServer : IAsyncDisposable
{
    public const string PersonPassword = "Directory-pass-1";
    public const string SharedMail = "shared@directory.test";

    /// <summary>Nothing listens here.</summary>
    public const string ClosedAddress = "localhost:9";
    private const string Assets = "/container/service/slapd/assets";

    // Active Directory does this too: a name with an empty password gets success, but proves nothing.
    private const string AcceptBindWithoutPassword =
        """
        dn: cn=config
        changetype: modify
        add: olcAllows
        olcAllows: bind_anon_dn

        """;
    private const int SecurePort = 636;
    private const int PlainPort = 389;
    private readonly string name;
    private readonly IContainer container;

    public DirectoryServer(string name, X509Certificate2 authority)
    {
        ArgumentNullException.ThrowIfNull(authority);
        this.name = name;
        using var key = RSA.Create(2048);
        using var certificate = Issue(authority, key);
        container = new ContainerBuilder("osixia/openldap:1.5.0")
            .WithEnvironment("LDAP_DOMAIN", $"{name}.test")
            .WithEnvironment("LDAP_ADMIN_PASSWORD", BindPassword)
            .WithEnvironment("LDAP_TLS_VERIFY_CLIENT", "never")
            .WithResourceMapping(Pem(authority.ExportCertificatePem()), new FileInfo($"{Assets}/certs/ca.crt"))
            .WithResourceMapping(Pem(certificate.ExportCertificatePem()), new FileInfo($"{Assets}/certs/ldap.crt"))
            .WithResourceMapping(Pem(key.ExportPkcs8PrivateKeyPem()), new FileInfo($"{Assets}/certs/ldap.key"))
            .WithResourceMapping(
                Pem(AcceptBindWithoutPassword), new FileInfo($"{Assets}/config/bootstrap/ldif/custom/40-bind.ldif"))
            .WithResourceMapping(
                Pem(People()), new FileInfo($"{Assets}/config/bootstrap/ldif/custom/50-people.ldif"))
            .WithCommand("--copy-service")
            .WithPortBinding(SecurePort, true)
            .WithPortBinding(PlainPort, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(
                "sh", "-c",
                $"LDAPTLS_REQCERT=never ldapwhoami -x -H ldaps://localhost -D '{BindDn}' -w '{BindPassword}'"))
            .Build();
    }

    public string BaseDn => $"dc={name},dc=test";

    public string BindDn => $"cn=admin,{BaseDn}";

    public string BindPassword { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    // The LDAP library replaces "localhost" with the computer's own name before it checks the certificate.
    public string SecureAddress => $"127.0.0.1:{container.GetMappedPublicPort(SecurePort)}";

    /// <summary>Reaches the same server by an address that its certificate does not name.</summary>
    public string MisnamedAddress => $"127.0.0.2:{container.GetMappedPublicPort(SecurePort)}";

    public string PlainAddress => $"127.0.0.1:{container.GetMappedPublicPort(PlainPort)}";

    public Task StartAsync() => container.StartAsync();

    public Task StopAsync() => container.StopAsync();

    public ValueTask DisposeAsync() => container.DisposeAsync();

    /// <summary>Describes the server the way an administrator enters it.</summary>
    public object Describe(
        string[]? servers = null, string security = "Ldaps", string? secret = null, string? baseDn = null,
        string loginAttribute = "uid", string? bindDn = null) => new
        {
            kind = "Ldap",
            name = $"{name} directory",
            settings = new
            {
                ldap = new
                {
                    servers = servers ?? [SecureAddress],
                    security,
                    bindDn = bindDn ?? BindDn,
                    baseDn = baseDn ?? BaseDn,
                    loginAttribute,
                    subjectAttribute = "EntryUuid",
                },
            },
            secret = secret ?? BindPassword,
        };

    private static byte[] Pem(string text) => Encoding.UTF8.GetBytes(text);

    private static X509Certificate2 Issue(X509Certificate2 authority, RSA key)
    {
        var request = new CertificateRequest("CN=directory", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        return request.Create(
            authority, authority.NotBefore, authority.NotAfter.AddHours(-1), RandomNumberGenerator.GetBytes(8));
    }

    private string People() => string.Join('\n', new[]
        {
            ("pat", $"pat@{name}.test"), ("sam", $"sam@{name}.test"), ("twin1", SharedMail), ("twin2", SharedMail),
        }.Select(person => $"""
            dn: uid={person.Item1},{BaseDn}
            objectClass: inetOrgPerson
            uid: {person.Item1}
            cn: {person.Item1}
            sn: {person.Item1}
            displayName: {person.Item1} of {name}
            mail: {person.Item2}
            userPassword: {PersonPassword}

            """));
}
