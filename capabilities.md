# Capabilities

What ProteoFM can do today, and the rules behind it. Decisions are in `docs/adr`, tests in
`docs/reference/test-ledger.md`.

## Overview

- **Purpose:** one place for requests, work orders, maintenance and assets of teams with many sites.
- **Users:** members and administrators of organizations, people of their vendors, guests with a link, and the operator of
  the server.
- **Hosts:** none in public. A local installation answers at `https://localhost:8443`.
- **State:** built and tested with test servers. No real organization, outside product, sensor or model has been connected.
- **Not included:** native Android and iOS apps (second version), billing of the product, and the areas that
  `tests/out-of-scope.json` names (ADR-0082). A real provider for text messages is not connected: only a test adapter exists.

## Tech stack

| Component | Technology | Decision |
| --- | --- | --- |
| API, worker, migrator | .NET 10, ASP.NET Core, EF Core | One modular program with three hosts (ADR-0002) |
| Identity | ASP.NET Core Identity, OpenID Connect, LDAP | Inside the application (ADR-0001) |
| Database | PostgreSQL 17 with row level security | One database, separated by organization (ADR-0003) |
| Events and mail | Outbox table, MailKit | No message broker (ADR-0005, ADR-0009) |
| Web | React 19, TypeScript, Vite, Astryx, React Router, TanStack Query, i18next | ADR-0007, ADR-0011 |
| Gateway | Caddy 2 with a rate limit module | ADR-0006 |
| Files | SeaweedFS, S3 interface | Sent through the API (ADR-0008, ADR-0015) |
| File scanner | ClamAV | A file stays closed until it has passed (ADR-0027) |
| Images and PDF | SkiaSharp, bundled Noto Sans | Images in a container of their own (ADR-0016, ADR-0023, ADR-0031) |
| Labels | QRCoder, qr-scanner | A label gives no right (ADR-0017) |
| Live updates | Signals over one connection | The data itself comes from the API (ADR-0062) |
| Deployment | Docker Compose, `tools/server.sh` | One machine |
| Tests | xUnit v3, Testcontainers, Vitest, Playwright, axe | ADR-0010 |

## API

All paths stand under `/api/v1`. The contract is `web/src/api/openapi.json`, the client types come from it (ADR-0012).
Changes need the header `X-CSRF-TOKEN`. An `Idempotency-Key` makes a repeated request safe. Errors are problem details
with a `code`, see `docs/reference/errors.md`.

Everything of an organization stands under `orgs/{orgId}`, and each call checks the membership and the permission there.
The table names the main paths; the contract has all of them.

| Area | Paths | Who |
| --- | --- | --- |
| Start and sign-in | `antiforgery`, `me`, `auth/…` for passwords, providers, mails and the choice of the organization | Everybody, limited |
| Own account | `profile/…` with security, connected sign-ins and phone | The person |
| Ways into an organization | `invitations`, `join`, `registration`, `onboarding` | The invited or registering person |
| Guests | `guest/…` | Everybody with an open link |
| Labels | `labels/…` | Signed in |
| Outside systems, inwards | `integrations/…` | A connection with its own key |
| Organization | `members`, `invitations`, `join-links`, `settings`, `role-profiles`, `status-names`, `auth-providers`, `departments`, `teams`, `personal-data-requests` | Administrators |
| Places and assets | `locations`, `assets`, `asset-categories`, `labels`, `imports`, `asset-transfers` | By permission |
| Requests | `requests`, `request-catalog`, `request-definitions`, `request-routing`, `approvals`, `guest-links` | By permission; own requests always |
| Work | `work-orders`, `work-order-templates`, `work-types`, `field-rules`, `sla`, `escalation-rule-sets`, `automation-rules`, `work-permits` | By permission and limit to work types |
| Maintenance | `maintenance-plans`, `meters`, `procedures`, `procedure-gallery`, `manuals`, `controls`, `calibrations`, `certificates` | By permission |
| Inspections and quality | `inspections`, `inspection-programs`, `inspection-rounds`, `findings`, `quality-holds`, `result-links`, `cleaning`, `environment-obligations` | By permission |
| People | `workforce`, `shifts`, `skills`, `bookings`, `leave-requests`, `service-zones`, `service-calls`, `visits`, `conversations`, `location-sharing-policy` | By permission |
| Parts and purchasing | `parts`, `warehouses`, `stock`, `purchase-requests`, `supplier-offers`, `purchase-orders`, `purchase-receipts`, `vendors`, `vendor-portal` | By permission; a vendor only its portal |
| Money | `costs`, `cost-rates`, `budgets`, `annual-budgets`, `budget-scenarios`, `ledger-lines` | By permission |
| Security of the site | `security/…` for patrols, incidents, visitors and handover | `HandleIncidents`, `ManageVisitors` and related permissions |
| Reports | `dashboard`, `dashboards`, `report-catalogue`, `report-schedules`, `reports`, `saved-filters` | `ViewReports` and the permission of the content |
| Machines and measured values | `measurements`, `channels`, `energy`, `machine-events`, `machine-codes`, `machine-devices`, `production-records`, `risks`, `interval-proposals`, `failure-analyses` | By permission |
| Outside systems, set-up | `integrations`, `outside-people` | `ManageIntegrations` |
| Assistance | `translations`, `transcripts`, `suggestions`, `insights`, `manual-suggestions` | By permission, off by default |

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
| Location, asset | The tree of places, and the machines and equipment in it with their labels |
| Work order | A request and the work that comes from it, one record with one number (ADR-0018) |
| Service period | One run of the clock against a published target (ADR-0019) |
| Maintenance plan, period | A plan in revisions, and one work order for each period (ADR-0035) |
| Procedure, version, binding | A form in versions, and the version that a piece of work keeps (ADR-0036, ADR-0038) |
| Inspection, answer, finding | Answers kept as revisions, and what has to be corrected (ADR-0042, ADR-0045) |
| Booking, shift, leave, qualification | Who can work when and on what (ADR-0052, ADR-0061) |
| Part, warehouse, movement | Stock as a ledger; the amount follows from the movements (ADR-0059) |
| Vendor, purchase order, receipt | Orders in versions and one booking for each receipt (ADR-0067) |
| Expense, budget | Each cost once (ADR-0068, ADR-0075) |
| File | Purpose, state of the scan, and what it belongs to |
| Connection, inbox message | An outside system with its key, and what it has sent (ADR-0076) |

## Rights

Eight roles: `OrgAdmin`, `FacilityAdmin`, `Planner`, `Technician`, `Requester`, `StoreKeeper`, `Purchaser` and
`SecurityGuard`, each for one site or the whole organization. An organization can add roles of its own, but they never hold
the right to manage members or settings (ADR-0065). Everything not granted is denied. The matrix is
`docs/reference/permissions.md`. A limit to work types narrows what a person sees everywhere (ADR-0054). People of a vendor
are members with a limit (ADR-0063). The database refuses to lose the last local administrator of an organization.

## Screens

Fields, states and tests of each screen: `docs/reference/screens.md`. Light and dark follow the system. Everything
works from 320 px and with the keyboard. All texts exist in English, Turkish, German, French and Spanish (ADR-0032).

## Features

### Requests and work

- **Request catalog:** services by site with fields of their own, sensitive categories, routing and approval steps
  (ADR-0037, ADR-0043). A person can also ask without a catalog.
- **Guests** send a request through an opened link and follow it with a random key (ADR-0049).
- **Work orders:** entry, templates, assignment to a person or a queue, start, pause, time, review, close and return. Field
  rules by work type demand photos, answers or a signature, and the server checks them (ADR-0046).
- **Service targets** in working time, with escalation by level (ADR-0019, ADR-0020).
- **Own names and rules:** names of states, and automation rules in versions (ADR-0065).
- **Permits:** dangerous work begins only under a started permit, and nobody decides about the own work (ADR-0069).

### Maintenance, inspections and quality

- **Plans** by calendar and by meter. One period makes one work order (ADR-0035, ADR-0050).
- **Procedures** in versions with 15 kinds of fields, and a gallery of ready forms (ADR-0036, ADR-0041).
- **Inspections and rounds** with evidence, signature and a printed result. A second person verifies a correction
  (ADR-0042, ADR-0044, ADR-0045).
- **Controls, certificates and calibrations** beside maintenance (ADR-0055). **Results** can hold a batch (ADR-0060).
- **Cleaning rounds** (ADR-0053) and **environmental obligations** with limits that another person approves (ADR-0071).
- **Downtime and reliability:** MTBF, MTTR and availability; a downtime counts once (ADR-0051).

### People and sites

- **Work schedule:** shifts, skills, zones, qualifications, leave and bookings. Leave moves no work by itself (ADR-0052,
  ADR-0061).
- **Field service:** calls, a day plan and visits with one position for each action (ADR-0056).
- **Location sharing** only by the person, during a shift, after consent (ADR-0074).
- **Messages** between two members or in a department. After a lost connection the client gets what it missed (ADR-0062).
- **Security of the site:** patrols, incidents, visitors and handover (ADR-0066).

### Parts, vendors and money

- **Stock** as a ledger, reservations for work and serial numbers in use once (ADR-0059, ADR-0072).
- **Purchasing:** requests, offers, orders in versions and partial receipts (ADR-0067). A vendor follows its orders and jobs
  in a portal.
- **Costs and budgets:** each expense once, budgets of a year with scenarios (ADR-0068, ADR-0075). An asset moves to
  another site when both sites accept.

### Reports

- **Report catalog** with 44 reports, own dashboards, and planned reports that send a link instead of a file (ADR-0073).
- **Operation views** that count only the works that they can list and offer the steps that the reader may take
  (ADR-0077, ADR-0078).
- **Exports** as CSV, XLSX and PDF.

### Outside systems, machines and assistance

- **Connections** with a key, scopes and sites. What comes in waits in an inbox. Signed messages go out (ADR-0076). Cost
  lines leave line by line, and absence days come in (ADR-0081).
- **Measurements** with limits and one open alarm. A gap is never zero (ADR-0057, ADR-0079). Single values are kept for 90
  days, sums of a quarter of an hour for five years.
- **Machine events:** only a code that a planner confirmed opens a downtime (ADR-0083).
- **Risks** are explained by their factors, and only a person changes an interval (ADR-0084). A sensor pilot is measured on
  a later part of the history (ADR-0087).
- **Assistance,** off by default: translations (ADR-0070), transcripts and drafts (ADR-0080), explanations (ADR-0085) and
  steps from the manual of exactly the model (ADR-0086). Each uses a server that the organization names.

### Set-up

- **Import** of places and assets from CSV with a preview, all rows or none (ADR-0026).
- **Registration** and **free trial** with sample data, both off by default (ADR-0029, ADR-0039).
- **Personal data:** requests for correction and deletion (ADR-0025).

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
- **A code for a phone number** holds for 10 minutes and five tries (ADR-0034).
- **A notification** stores no text and checks the right again each time (ADR-0021).
- **A refused file** is deleted after 30 days, visitors after 30 days as well.

## Operation

- `tools/server.sh` installs, starts, stops and creates organizations. A second start changes nothing.
- `tools/server.sh demo` creates two invented organizations.
- The logs report requests, failures and the age of the outbox (ADR-0013). They hold no personal data.
- `tools/backup.sh` and `tools/restore.sh` make and restore encrypted, signed backups (ADR-0033). See
  `docs/backup-and-restore.md`.
- **Not there yet:** a public certificate that has been tried, monitoring outside the logs, more than one machine.

<!-- DOC-BASELINE: last commit whose features are described here -->
_Documentation baseline: current as of commit f025e7de (2027-01-01). Newer changes: `git log --oneline f025e7de..HEAD`_
