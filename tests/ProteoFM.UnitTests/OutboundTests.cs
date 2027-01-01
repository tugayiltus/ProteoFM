using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Identity.Federation;
using ProteoFM.Modules.Mail;
using ProteoFM.Modules.Platform;

namespace ProteoFM.UnitTests;

public sealed partial class OutboundTests
{
    // These consumers change the database or the storage and nothing else.
    private static readonly string[] Inside =
    [
        "compliance-document", "file-content-removal", "last-control-opening", "notification", "profile-delivery-log",
        "workflow-rule",
    ];

    // The code that opens a connection to another machine, without the one to the database. The parts of the installation
    // (scanner, image service, file storage) and the systems that the operator approves: identity providers, the mail
    // server, the translation service and the receivers of events. The servers for recordings and drafts are the ones that
    // an administrator turned on for the organization (ADR-0080).
    private static readonly string[] Connections =
    [
        "ProteoFM.Api/Auth/OidcSchemes.cs", "ProteoFM.Modules/Assistance/DraftProvider.cs",
        "ProteoFM.Modules/Assistance/TranscriptionProvider.cs", "ProteoFM.Modules/Files/ClamAvScanner.cs",
        "ProteoFM.Modules/Files/ImageServiceClient.cs", "ProteoFM.Modules/Files/ObjectStorage.cs",
        "ProteoFM.Modules/Identity/Federation/ApprovedDestinations.cs", "ProteoFM.Modules/Identity/Federation/LdapDirectory.cs",
        "ProteoFM.Modules/Identity/Federation/OidcMetadata.cs", "ProteoFM.Modules/Integrations/PublicAddresses.cs",
        "ProteoFM.Modules/Integrations/WebhookClient.cs", "ProteoFM.Modules/Mail/SmtpMailSender.cs",
        "ProteoFM.Modules/ModuleServices.cs", "ProteoFM.Modules/Translations/TranslationProvider.cs",
    ];

    /// <summary>
    /// A new consumer fails here until somebody decides: either its event is in <see cref="OutboundEvents"/> and waits
    /// in a restored copy, or the consumer is in the list above.
    /// </summary>
    [Fact]
    public void EveryConsumerIsKnownToStayInsideOrIsHeldWhilePaused()
    {
        var consumers = Consumers();

        Assert.Equal(
            Inside,
            consumers.Where(consumer => !OutboundEvents.Types.Contains(consumer.EventType))
                .Select(consumer => consumer.Name).Order(StringComparer.Ordinal));
        Assert.Equal(
            OutboundEvents.Types.Order(StringComparer.Ordinal),
            consumers.Where(consumer => !Inside.Contains(consumer.Name))
                .Select(consumer => consumer.EventType).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// A new file fails here until somebody decides whom it may call. What is out of scope calls nobody (ADR-0082).
    /// </summary>
    [Fact]
    public void OnlyKnownCodeOpensAConnection()
    {
        var sources = Path.Combine(RepositoryRoot(), "src");
        var found = Directory.EnumerateFiles(sources, "*.cs", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(sources, file).Replace('\\', '/'))
            .Where(file => !file.Contains("/obj/", StringComparison.Ordinal) && !file.Contains("/bin/", StringComparison.Ordinal))
            .Where(file => OpensConnection().IsMatch(File.ReadAllText(Path.Combine(sources, file))));

        Assert.Equal(Connections, found.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void NoEventOrConsumerServesAnAreaThatIsOutOfScope() => Assert.Empty(OutOfScope.Find(
        Consumers().SelectMany(consumer => new[] { consumer.Name, consumer.EventType }).Concat(OutboundEvents.Types)));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PausedInstallationReachesNoIdentityProvider(bool paused)
    {
        var destinations = new ApprovedDestinations(
            Options.Create(new FederationOptions { ApprovedHosts = ["login.example.com"] }),
            Options.Create(new OutboundOptions { Paused = paused }));

        Assert.Equal(!paused, destinations.Allows(new Uri("https://login.example.com/")));
    }

    private static List<IOutboxConsumer> Consumers() =>
    [
        .. typeof(IOutboxConsumer).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IOutboxConsumer)))
            .Select(type => (IOutboxConsumer)RuntimeHelpers.GetUninitializedObject(type)),
    ];

    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "ProteoFM.slnx")))
        {
            folder = folder.Parent!;
        }

        return folder.FullName;
    }

    [GeneratedRegex(
        @"HttpClient|HttpMessageInvoker|HttpDocumentRetriever|SocketsHttpHandler|WebRequest|ClientWebSocket|GrpcChannel|"
        + @"TcpClient|UdpClient|\bSocket\(|NetworkStream|SslStream|SmtpClient|LdapConnection|AmazonS3Client")]
    private static partial Regex OpensConnection();
}
