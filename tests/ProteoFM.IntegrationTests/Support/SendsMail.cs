namespace ProteoFM.IntegrationTests.Support;

/// <summary>
/// Classes that start a worker while others run. Two workers would take each other's messages from the shared
/// database and send them to the wrong mailbox, so these classes share one mailbox and run one after another.
/// </summary>
[CollectionDefinition(nameof(SendsMail))]
public sealed class SendsMail : ICollectionFixture<MailFixture>;
