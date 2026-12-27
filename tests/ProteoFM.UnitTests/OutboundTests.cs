using System.Runtime.CompilerServices;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Identity.Federation;
using ProteoFM.Modules.Mail;
using ProteoFM.Modules.Platform;

namespace ProteoFM.UnitTests;

public sealed class OutboundTests
{
    // These consumers change the database or the storage and nothing else.
    private static readonly string[] Inside =
    [
        "compliance-document", "file-content-removal", "last-control-opening", "notification", "profile-delivery-log",
        "workflow-rule",
    ];

    /// <summary>
    /// A new consumer fails here until somebody decides: either its event is in <see cref="OutboundEvents"/> and waits
    /// in a restored copy, or the consumer is in the list above.
    /// </summary>
    [Fact]
    public void EveryConsumerIsKnownToStayInsideOrIsHeldWhilePaused()
    {
        var consumers = typeof(IOutboxConsumer).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IOutboxConsumer)))
            .Select(type => (IOutboxConsumer)RuntimeHelpers.GetUninitializedObject(type))
            .ToList();

        Assert.Equal(
            Inside,
            consumers.Where(consumer => !OutboundEvents.Types.Contains(consumer.EventType))
                .Select(consumer => consumer.Name).Order(StringComparer.Ordinal));
        Assert.Equal(
            OutboundEvents.Types.Order(StringComparer.Ordinal),
            consumers.Where(consumer => !Inside.Contains(consumer.Name))
                .Select(consumer => consumer.EventType).Order(StringComparer.Ordinal));
    }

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
}
