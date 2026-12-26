# Security

## Supported versions

| Version | Fixes |
| --- | --- |
| `main` | Yes |
| Releases | None exist yet |

## Reporting a vulnerability

Do not open a public issue. Write to
the owner, Tugay İLTUŞ, tugayiltus@outlook.com. Name the affected part, the steps, the effect and the revision. Do not
include real personal data. You get an answer within 7 days.

## Posture

- **Sign-in.** ASP.NET Core Identity inside the application (ADR-0001). At least 12 characters, a lockout of 15
  minutes after repeated failures, second factor by authenticator app with single-use codes. The answer never tells
  whether an account exists.
- **Outside providers.** Several OpenID Connect providers and LDAP directories per organization. Only addresses that
  the server operator has approved are contacted. LDAP needs LDAPS or StartTLS with a verified certificate. Settings
  take effect only after a test of exactly that revision. A provider never grants membership, and its groups and roles
  give no rights here. Its secret is stored encrypted and never returned. An organization always keeps one local administrator who can sign in without providers.
- **Sessions.** Stored in the database (ADR-0004), at most 10 hours and 8 hours without use; an
  installation can change both limits, and a provider can only shorten them. The cookie is
  `HttpOnly`, `Secure` and `SameSite`. Every change needs an antiforgery token. A lost right works at once. If a
  provider offers no logout message, a session here can outlive the one there until these limits end it.
- **Separation of organizations.** Filters in the application and row level security in PostgreSQL (ADR-0003). The
  roles of API and worker own no tables and cannot go around the policies.
- **Transport and browser.** HTTPS only, strict transport security, a content security policy that allows scripts
  only from the site. Styles may be inline, because the design system needs it.
- **Limits.** Per client address at the gateway, per account in the API, 1 MB per request.
- **Secrets.** Generated at setup into `deploy/.secrets`, outside Git, and given to the containers as files. The logs
  hold no passwords, codes, mail addresses, link tokens, search texts or file names; tests check this. The shared keys
  for cookies, reset links and stored secrets are encrypted on the disk (ADR-0030).
- **Mail.** StartTLS or TLS with a verified certificate. If that fails, nothing is sent.
- **Start.** Without `Installation__Development=true` the API and the worker refuse the settings of the example, such as
  the mail box for development, mail without encryption or known passwords (ADR-0030).
- **Containers.** The gateway, API and worker do not run as root and have a read-only file system. Only the gateway is
  reachable from other machines. Each pair of services that talk to each other has its own network, and the database
  and the file storage have no way out.

Known limits: the project has had no independent security review and no test against live providers.

## Dependencies

Versions are pinned and lock files are committed. A build fails on a known vulnerability in a NuGet package. A new
version needs its own change and a green `tools/verify.sh`. Major versions never come along with another change.
