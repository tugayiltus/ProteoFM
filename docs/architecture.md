# Architecture

C4 model, levels 1 and 2. Decisions behind this structure: `docs/adr/`. Only what exists today is shown.

## 1. System context

```mermaid
flowchart LR
  member["[Person]<br/>Member of an organization"]
  admin["[Person]<br/>Administrator of an organization"]
  operator["[Person]<br/>Server operator"]
  system["[Software System]<br/>ProteoFM"]
  idp["[External System]<br/>OpenID Connect provider"]
  ldap["[External System]<br/>LDAP directory"]
  mail["[External System]<br/>Mail server"]
  outer["[Person]<br/>Guest or person of a vendor"]
  connected["[External System]<br/>Connected systems and machines"]
  assist["[External System]<br/>Translation and assistance servers"]
  member -->|"Uses (HTTPS)"| system
  outer -->|"Link or portal (HTTPS)"| system
  admin -->|"Uses (HTTPS)"| system
  operator -->|"tools/server.sh"| system
  system -->|"Sign-in (HTTPS)"| idp
  system -->|"Sign-in (LDAPS or StartTLS)"| ldap
  system -->|"Sends (SMTP)"| mail
  connected -->|"Inbox, values (HTTPS, own key)"| system
  system -->|"Signed messages (HTTPS)"| connected
  system -->|"Asks (HTTPS)"| assist
```

| Element | Type | Responsibility |
| --- | --- | --- |
| Member | Person | Works in one or more organizations. |
| Administrator | Person | Sets up the sign-in connections of the organization. |
| Guest | Person | Sends a request through an opened link and follows it, without an account (ADR-0049). |
| Person of a vendor | Person | Works in the vendor portal only (ADR-0063). |
| Server operator | Person | Installs ProteoFM, creates organizations, verifies mail domains, approves outside addresses. |
| OpenID Connect provider | External system, optional | Confirms who a person is. Several can be on at the same time. |
| LDAP directory | External system, optional | Checks a user name and password. Several can be on at the same time. |
| Mail server | External system | Delivers password and confirmation mails. Development uses Mailpit instead. |
| Connected systems, machines | External system, optional | Send records, measured values and events with a key of their own, and receive signed messages (ADR-0076). |
| Translation, transcription and assistance servers | External system, optional | Chosen by an organization, off by default (ADR-0070, ADR-0080). |

A provider for text messages is not connected. Only an adapter for tests exists.

## 2. Containers

```mermaid
flowchart LR
  person["[Person]<br/>Browser"]
  subgraph system["ProteoFM"]
    gateway["[Container: Caddy]<br/>Gateway and web client"]
    api["[Container: ASP.NET Core]<br/>API"]
    worker["[Container: .NET]<br/>Worker"]
    migrate["[Job: .NET]<br/>Migrator"]
    db[("[Container: PostgreSQL]<br/>Database")]
    storage[("[Container: SeaweedFS]<br/>Files")]
    images["[Container: .NET]<br/>Image service"]
    scanner["[Container: ClamAV]<br/>File scanner"]
    updates["[Container: ClamAV]<br/>Signature updates"]
  end
  outside["[External System]<br/>Identity providers"]
  hosts["[External System]<br/>Approved servers"]
  mail["[External System]<br/>Mail server"]
  person -->|"HTTPS"| gateway
  gateway -->|"/api, HTTP"| api
  api -->|"SQL, role proteofm_api"| db
  worker -->|"SQL, role proteofm_worker"| db
  migrate -->|"SQL, role proteofm_owner"| db
  api -->|"HTTPS, LDAPS"| outside
  api -->|"S3"| storage
  api -->|"HTTP"| images
  worker -->|"SMTP"| mail
  worker -->|"S3"| storage
  worker -->|"Scan"| scanner
  worker -->|"HTTPS"| hosts
  updates -->|"Signatures, shared volume"| scanner
```

| Container | Technology | Responsibility | Source |
| --- | --- | --- | --- |
| Gateway | Caddy with a rate limit module | TLS, security headers, the web client, `/api`, limits per client address | `deploy/Caddyfile`, `deploy/gateway.Dockerfile` |
| Web client | React, Astryx | Runs in the browser. Served by the gateway as files. | `web/` |
| API | ASP.NET Core | Every request of the client, sessions, sign-in | `src/ProteoFM.Api` |
| Worker | .NET worker service | Delivers outbox events, sends mail, scans files, makes planned work, calls outside systems and assistance servers, reports the state of the outbox | `src/ProteoFM.Worker` |
| Migrator | .NET command line | Schema, database rights, first organization, operator commands. Runs and ends. | `src/ProteoFM.Migrator` |
| Database | PostgreSQL | All data, one database for all organizations | `deploy/postgres` |
| Files | SeaweedFS, S3 interface | Photos, documents, recordings and generated prints (ADR-0008, ADR-0015) | `deploy/compose.yaml` |
| Image service | ASP.NET Core, SkiaSharp | Decodes uploaded images and gives back pixels or a new image. Has no settings, secrets or volumes (ADR-0031). | `src/ProteoFM.Images` |
| File scanner | ClamAV | Looks for harmful content (ADR-0027) | `deploy/compose.yaml` |
| Signature updates | ClamAV | Fetches signatures. The scanner itself has no way out. | `deploy/compose.yaml` |

`src/ProteoFM.Modules` holds the business rules. API, worker and migrator refer to it and never to each other;
`DependencyTests` checks that. The image service refers to none of them. The API starts without the image service, and the
worker without the scanner: uploads of images are then refused, and new files stay closed.

## 3. Key flows

### A change and its side effects

```mermaid
sequenceDiagram
  participant B as Browser
  participant A as API
  participant D as Database
  participant W as Worker
  participant M as Mail server
  B->>A: PUT /api/v1/profile (version, X-CSRF-TOKEN)
  A->>D: One transaction: data, audit event, outbox event
  A-->>B: New version, or 409 version.conflict
  W->>D: Lease outbox events (SKIP LOCKED)
  W->>M: Mail, if the event needs one
  W->>D: Delivered, or try again later
```

### An uploaded file

```mermaid
sequenceDiagram
  participant B as Browser
  participant A as API
  participant I as Image service
  participant S as Storage
  participant W as Worker
  participant C as Scanner
  B->>A: Upload
  opt It is an image
    A->>I: Decode and encode again
  end
  A->>S: Store, state "waiting"
  W->>S: Read
  W->>C: Scan
  alt Clean
    W->>W: Release the file
  else Harmful
    W->>W: Refuse it, delete the content after 30 days
  end
  B->>A: Download, only after the release
```

### A record from an outside system

```mermaid
sequenceDiagram
  participant O as Outside system
  participant A as API
  participant D as Database
  participant P as Administrator
  O->>A: Record, with the key of the connection
  A->>D: Inbox message; a repeat changes nothing
  alt It is certain
    A->>D: Applied
  else It is uncertain or fails
    A->>D: Kept with a code, nothing changed
    P->>A: Repeats or dismisses it
  end
```

### Sign-in through a provider

```mermaid
sequenceDiagram
  participant B as Browser
  participant A as API
  participant P as Provider
  B->>A: Organization and email address
  A-->>B: The ways of sign-in for this address
  B->>A: GET /api/v1/auth/oidc/{providerId}/challenge
  A-->>B: Redirect to the provider
  B->>P: Signs in
  P-->>B: Redirect back with a code
  B->>A: GET /api/v1/auth/oidc/{providerId}/callback
  A->>P: Exchanges the code, checks the token
  alt The identity belongs to a member
    A-->>B: Session cookie
  else It is unknown
    A-->>B: Sign-in page with auth.identity_not_linked
    Note over A: Stores a request for the administrator
  end
```

## 4. Deployment

`deploy/compose.yaml` runs everything on one machine through `tools/server.sh`. Only the gateway publishes ports to
the network. The mailbox for development listens on `127.0.0.1`. Each pair of
services that talk to each other has its own inner network, so the database and the file storage have no way out, and
the API and the worker do not reach each other (ADR-0030). Settings and generated secrets are in `deploy/.secrets`, outside Git. There is no public installation.

## 5. Cross-cutting

- Identity and sessions: ADR-0001, ADR-0004.
- Separation of organizations: ADR-0003.
- Events, mail and repeats: ADR-0005, ADR-0009.
- Errors and the contract of the API: ADR-0012, `docs/reference/errors.md`.
- Measurements and logs: ADR-0013. A trace id connects a request, its audit events and its mails.
- Files: ADR-0015, ADR-0027, ADR-0031.
- Outside systems: ADR-0076. Assistance: ADR-0070, ADR-0080, ADR-0085, ADR-0086.
- Backup and restore: ADR-0033, `docs/backup-and-restore.md`.
- What the product leaves out: ADR-0082.
- Languages: ADR-0011, ADR-0032.
- Tests: ADR-0010, `docs/reference/test-ledger.md`.
- Data: `docs/reference/database.md`. Rights: `docs/reference/permissions.md`. Screens: `docs/reference/screens.md`.
