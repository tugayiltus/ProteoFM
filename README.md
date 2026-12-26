# ProteoFM

**From a service request to a verified repair.**

ProteoFM is an open-source facility management project for teams working across multiple sites. The planned workflow
connects the original request, technician time, parts, inspection evidence and final cost to one work order and its
asset history.

> **Status:** greenfield development. The foundation works: organizations, sign-in and profile. Requests, work orders,
> assets and maintenance are **not built yet**. There is no release, no hosted service and no final logo. Native
> Android and iOS follow the integration milestone.

![The overview page of the demo organization](docs/images/overview.png)

## What works today

| Area | State | What it does |
| --- | --- | --- |
| Organizations | Works | Many organizations in one installation, separated in the database itself |
| Sign-in | Works | Password with a second factor; several OpenID Connect providers and LDAP directories side by side. Tested with test servers, not with a live Entra ID or Active Directory. |
| Profile and security | Works | Name, language, time zone, password, recovery codes, connected sign-ins |
| Languages | Works | English, Turkish, German, French, Spanish. Not yet read by native speakers. |
| Requests, work orders, assets | Planned, phase 1 | |
| Maintenance, inspections, field work | Planned, phase 2 | |
| Parts, purchasing, cost, reports | Planned, phase 3 | |
| Integrations, sensors, analysis | Planned, phase 4 | |
| Android and iOS | Planned, phase 5 | |

The [test ledger](docs/reference/test-ledger.md) lists every planned card and the tests behind every finished one.

## Quick start

You need Docker with Compose, `bash`, `openssl`, `python3`, about 4 GB of free memory and the free ports 8080, 8443
and 8025. Tested on macOS with Colima; Linux has not been tested yet.

```bash
tools/server.sh start   # settings, secrets, images, database schema, all services
tools/server.sh demo    # two invented organizations; tells where their password is
```

The first start builds the images and takes a few minutes. It ends with `ProteoFM is ready: https://localhost:8443`.
Open that address and accept the certificate, which comes from an authority of this installation
(`tools/server.sh certificate` prints it). Sign in with the organization `demo-north`, the address
`admin@demo-north.test` and the password from `deploy/.secrets/demo_password`. You see the page above. Mails arrive
at `http://127.0.0.1:8025`.

| Step | Command |
| --- | --- |
| Restore packages and build for development | `tools/build.sh` |
| Start; also migrates the database | `tools/server.sh start` |
| Migrate only | `tools/server.sh migrator migrate` |
| Create an organization with its first administrator; asks for the password | `tools/server.sh migrator create-tenant --slug north --name "North" --facility-code HQ --facility-name "Head office" --admin-email ada@example.com --admin-name "Ada"` |
| Verify everything | `tools/verify.sh` |
| Stop; the data stays | `tools/server.sh stop` |
| Restart | `tools/server.sh restart` |

### Settings

`tools/server.sh setup` copies [`deploy/example.env`](deploy/example.env) to `deploy/.secrets/settings.env` and
generates the secrets next to it. Git ignores this folder. The file explains each line: address and ports, mail
server, approved identity providers. Keep a copy of the folder: without its passwords the database cannot be opened, and
without `key_ring` the second factors and the secrets of identity providers are lost.

The example is for one computer and says so with `Installation__Development=true`. For a real installation, remove that
line and set the public name and a mail server with encryption. The API and the worker refuse to start while a setting
of the example is left, and their log names it. When an installation from before this rule should stay on the example
settings, add the line. After an upgrade use `tools/server.sh start`, which also generates new secrets.

## Technology

| Layer | Technology | Responsibility |
| --- | --- | --- |
| Web | React 19, TypeScript, Vite, Astryx | Interface in five languages, from phone to desktop |
| Gateway | Caddy 2 | TLS, security headers, request limits, the web files |
| API and modules | .NET 10, ASP.NET Core, Entity Framework Core | Business rules, rights, sessions |
| Data | PostgreSQL 17 | Records, separation of organizations, outbox |
| Files | SeaweedFS (S3 interface) | Prepared for attachments, not used yet |
| Worker | .NET 10 | Events and mail, with repeats |
| Migrator | .NET 10 | Database schema and operator commands |
| Development only | xUnit, Testcontainers, Vitest, Playwright, Mailpit | Tests and a mailbox that sends nothing outside |

```mermaid
flowchart LR
  browser[Browser] --> gateway[Caddy]
  gateway --> web[Web files]
  gateway --> api[API]
  api --> db[(PostgreSQL)]
  worker[Worker] --> db
  worker --> mail[Mail server]
  migrator[Migrator] --> db
```

## Repository

| Path | Content |
| --- | --- |
| `src/ProteoFM.Modules` | Business rules: identity, organizations, mail, shared platform |
| `src/ProteoFM.Api`, `ProteoFM.Worker`, `ProteoFM.Migrator` | The three programs |
| `web/` | Web client |
| `tests/` | Tests of the server; those of the client are in `web/` |
| `deploy/` | Images, Compose file, sample settings |
| `tools/` | Every command of the project |
| `branding/` | Name, descriptions and logo drafts |
| `docs/` | Decisions, references, guides |

## Development

You need the .NET SDK 10.0.404 and Node 26. The solution is `ProteoFM.slnx`.

| Script | Purpose |
| --- | --- |
| `tools/build.sh` | Restores and builds the server and the client |
| `tools/lint.sh` | Format and lint, without a single warning |
| `tools/test.sh unit\|integration\|ldap\|web\|browser` | One kind of tests |
| `tools/verify.sh` | The gate before every commit: all of the above, a complete installation and two from nothing |
| `tools/test-clean-install.sh` | Installs the last commit twice from nothing, with the commands above |
| `tools/add-migration.sh <Name>` | A new database migration |
| `tools/api-types.sh`, `tools/reference.sh` | Rewrite the generated contract and references |

Warnings are errors, and rules are never switched off.

## Documentation

- Guide for users: [English](docs/user-guides/en/getting-started.md), [Türkçe](docs/user-guides/tr/getting-started.md),
  [Deutsch](docs/user-guides/de/getting-started.md), [Français](docs/user-guides/fr/getting-started.md),
  [Español](docs/user-guides/es/getting-started.md)
- [Capabilities](capabilities.md), [architecture](docs/architecture.md), [decisions](docs/adr/README.md)
- [API contract](web/src/api/openapi.json), [errors](docs/reference/errors.md),
  [permissions](docs/reference/permissions.md), [database](docs/reference/database.md),
  [screens](docs/reference/screens.md)
- [Contributing](CONTRIBUTING.md), [security](SECURITY.md)

## Support and license

Until the first release there is no support. Report security problems as described in [SECURITY.md](SECURITY.md).

The license has not been chosen yet. Until a `LICENSE` file is added, no right to use, copy or distribute is given.
Third-party packages keep their own licenses.

Owner: Tugay İLTUŞ.
