namespace ProteoFM.Modules.Mail;

/// <summary>
/// The connection to the mail server could not be encrypted, so nothing was sent. The outbox and the log keep only the
/// name of an exception, and this one tells the operator where to look.
/// </summary>
public sealed class MailEncryptionException(Exception cause) : Exception(
    "The mail server offers no encryption, or its certificate is not trusted. Check Mail:Host, Mail:Port and "
    + "Mail:Security. Nothing was sent.", cause);
