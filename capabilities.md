# Capabilities

What ProteoFM can do today, and the rules behind it. Decisions are in `docs/adr`, tests in
`docs/reference/test-ledger.md`.

## Overview

- **Purpose:** one place for requests, work orders, maintenance and assets of teams with many sites. Today only the
  foundation exists: organizations, sign-in, profile and operation.
- **Users:** members and administrators of organizations, and the operator of the server.
- **Hosts:** none in public. A local installation answers at `https://localhost:8443`.
- **Not included:** self-registration, phone verification, file uploads, all modules for daily work, native apps.

## Tech stack

| Component | Technology | Decision |
| --- | --- | --- |
| API, worker, migrator | .NET 10, ASP.NET Core, EF Core | One modular program with three hosts (ADR-0002) |
| Identity | ASP.NET Core Identity, OpenID Connect, LDAP | Inside the application (ADR-0001) |
| Database | PostgreSQL 17 with row level security | One database, separated by organization (ADR-0003) |
| Events and mail | Outbox table, MailKit | No message broker (ADR-0005, ADR-0009) |
| Web | React 19, TypeScript, Vite, Astryx, React Router, TanStack Query, i18next | ADR-0007, ADR-0011 |
| Gateway | Caddy 2 with a rate limit module | ADR-0006 |
| Files | SeaweedFS | Runs, unused until the first upload feature (ADR-0008) |
| Deployment | Docker Compose, `tools/server.sh` | One machine |
| Tests | xUnit v3, Testcontainers, Vitest, Playwright, axe | ADR-0010 |

## API

All paths stand under `/api/v1`. The contract is `web/src/api/openapi.json`, the client types come from it (ADR-0012).
Changes need the header `X-CSRF-TOKEN`. An `Idempotency-Key` makes a repeated request safe. Errors are problem details
with a `code`, see `docs/reference/errors.md`.

| Area | Paths | Who |
| --- | --- | --- |
| Start | `GET antiforgery` | Everybody |
| Current person | `GET me` | Signed in |
| Password sign-in | `POST auth/local/sign-in`, `auth/sign-out` | Everybody |
| Providers | `POST auth/providers/discover`, `POST auth/ldap/{providerId}/sign-in`, `GET auth/oidc/{providerId}/challenge` and `callback`, `POST auth/oidc/{providerId}/logout` | Everybody |
| Message of a provider | `POST auth/oidc/{providerId}/backchannel-logout` | The provider, with a signed token |
| Mails | `POST auth/password/forgot` and `reset`, `POST auth/email/request-confirmation` and `confirm` | Everybody, limited |
| Organization | `POST auth/organization` | Signed in |
| Profile | `GET` and `PUT profile` | Signed in, own profile |
| Security | `GET profile/security`, `PUT profile/password`, `POST profile/mfa/{setup, enable, disable, recovery-codes}` | Own account |
| Connected sign-ins | `GET profile/identities`, `POST profile/identities/{providerId}` and `/ldap`, `DELETE profile/identities/{identityId}` | Own account |
| Sign-in connections | `orgs/{orgId}/auth-providers` with test, enable, disable, end-sessions, events, domains, identities | `ManageOrgSettings` |
| Waiting people | `orgs/{orgId}/link-requests` with approve and reject | `ManageOrgSettings` |

## Data

Tables, columns and rights: `docs/reference/database.md`. The main ones:

| Entity | Holds |
| --- | --- |
| Tenant, facility | An organization with its language and time zone, and its sites |
| User, membership, role assignment | A person, the organizations of that person, and roles for a facility or the whole organization |
| Session | One sign-in, with its limits and its provider |
| Provider, provider domain | A connection with settings, revision and test result; the mail domains that lead to it |
| External identity, link request | The connection between a member and an account at a provider; the wish for one |
| Audit event | Who did what and when, with a trace id |
| Outbox event, delivery | Side effects that still have to happen |
| Idempotency record | The answer to a request that may come again |

## Rights

Five roles: `OrgAdmin`, `FacilityAdmin`, `Planner`, `Technician`, `Requester`. Everything not granted is denied. The
matrix is `docs/reference/permissions.md`. Many of its rights wait for the modules that use them. The database refuses
to lose the last local administrator of an organization.

## Screens

Fields, states and tests of each screen: `docs/reference/screens.md`. Light and dark follow the system. Everything
works from 360 px and with the keyboard.

## Rules worth knowing

- **Sign-in never tells which part was wrong**, nor whether an account exists. Mail requests always get the same answer.
- **Five wrong passwords** lock an account for 15 minutes.
- **A session** ends after 8 hours without use, after 10 hours, after a password change elsewhere, when the membership
  ends, or when an administrator ends it. The installation can change both limits. An organization can set shorter ones
  for a provider.
- **A provider** can be turned on only after a passed test of its current settings. A change turns it off. A failed
  password is never tried at another provider.
- **An unknown person** from a provider gets no account. A request waits 24 hours for the administrator.
- **Two people who save the same thing:** the second gets `version.conflict` and sees the newer values.
- **An outbox event** is tried eight times with growing pauses. After that it is a dead letter, which the operator can
  start again. Two workers never deliver the same event at the same time.
- **Mailed links** work once and for one hour, and at most one mail goes out every five minutes.

## Operation

- `tools/server.sh` installs, starts, stops and creates organizations. A second start changes nothing.
- `tools/server.sh demo` creates two invented organizations.
- The logs report requests, failures and the age of the outbox (ADR-0013). They hold no personal data.
- **Not there yet:** backup and restore (card C3), a public certificate that has been tried, monitoring outside the logs.

<!-- DOC-BASELINE: last commit whose features are described here -->
_Documentation baseline: current as of commit 4f35cf4 (2026-12-25). Newer changes: `git log --oneline 4f35cf4..HEAD`_
