using System.ComponentModel.DataAnnotations;

namespace ProteoFM.Modules.Mail;

public enum MailSecurity
{
    StartTls,
    Tls,

    /// <summary>No encryption. For a mail server on the same machine or in a test.</summary>
    None,
}

/// <summary>The SMTP server. An installation works without one, but then no mail leaves the outbox.</summary>
public sealed class MailOptions
{
    public const string Section = "Mail";
    private const int SubmissionPort = 587;

    public string? Host { get; set; }

    [Range(1, 65535)]
    public int Port { get; set; } = SubmissionPort;

    public MailSecurity Security { get; set; } = MailSecurity.StartTls;

    public string? UserName { get; set; }

    public string? Password { get; set; }

    public string? From { get; set; }

    /// <summary>The address of the web client, which links in messages point to.</summary>
    public Uri? PublicUrl { get; set; }

    /// <summary>
    /// Creates a link to a page of the web client. Browsers do not send the part behind the hash sign, so a secret in
    /// it stays out of server logs and referrers.
    /// </summary>
    public string CreateLink(string page, string fragment) => $"{CreateAddress(page)}#{fragment}";

    /// <summary>Creates a link to the notifications of the signed-in person.</summary>
    public string CreateNotificationsLink() => CreateAddress("/notifications");

    /// <summary>Creates a link to the sign-in page that already names the organization.</summary>
    public string CreateSignInLink(string organization) =>
        CreateAddress($"/sign-in?organization={Uri.EscapeDataString(organization)}");

    /// <summary>Creates the address behind a printed label. Its code is no secret.</summary>
    public string CreateLabelLink(string code) => CreateAddress($"/q/{code}");

    /// <summary>Creates a link to a piece of work. The page checks the rights of whoever opens it.</summary>
    public string CreateWorkOrderLink(Guid id) => CreateAddress($"/work-orders/{id}");

    /// <summary>Creates a link to a finding. The page checks the rights of whoever opens it.</summary>
    public string CreateFindingLink(Guid id) => CreateAddress($"/findings/{id}");

    /// <summary>Creates a link to the leaves: the own ones, or those that wait for a decision.</summary>
    public string CreateLeaveLink(bool isOwn) => CreateAddress(isOwn ? "/workforce?tab=own" : "/workforce?tab=leave");

    /// <summary>Creates a link to a conversation. The page checks the rights of whoever opens it.</summary>
    public string CreateConversationLink(Guid id) => CreateAddress($"/messages/{id}");

    /// <summary>Creates a link to a round of cleaning. The page checks the rights of whoever opens it.</summary>
    public string CreateCleaningRoundLink(Guid id) => CreateAddress($"/cleaning/rounds/{id}");

    /// <summary>Creates a link to a patrol. The page checks the rights of whoever opens it.</summary>
    public string CreatePatrolLink(Guid id) => CreateAddress($"/security/patrols/{id}");

    /// <summary>Creates a link to a security incident. The page checks the rights of whoever opens it.</summary>
    public string CreateIncidentLink(Guid id) => CreateAddress($"/security/incidents/{id}");

    /// <summary>Creates a link to a request in the portal of the person who asked.</summary>
    public string CreateRequestLink(Guid id) => CreateAddress($"/portal/requests/{id}");

    /// <summary>
    /// Creates a link to a planned report. Its id is no secret: the page opens for the signed-in recipient only.
    /// </summary>
    public string CreateReportRunLink(Guid id) => CreateAddress($"/reports/runs/{id}");

    private string CreateAddress(string page) =>
        PublicUrl is { } address
            ? new Uri(address, page).AbsoluteUri
            : throw new InvalidOperationException("Mail:PublicUrl is not configured.");
}
