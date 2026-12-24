# F0 Foundation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task.

**Goal:** A clean install that signs in a local administrator, isolates tenants and delivers an outbox event through API, worker and UI.

**Architecture:** Modular monolith (`ProteoFM.Modules`) hosted by separate API, worker and migrator processes on one PostgreSQL database. Forced RLS with transaction-local `app.tenant_id` and `app.user_id`; only the migrator role owns schema.

**Tech Stack:** .NET 10, EF Core, PostgreSQL 17, React 19, Astryx, Caddy, Docker Compose.

**Spec:** `ProteoFM-FINAL.md`, sections 01A (F0), 04, 05, 07, 08 and 03 (common rules, role matrix). Kept outside Git.

## Global Constraints

- Versions are those of section 04, pinned centrally and restored from a lockfile.
- Warnings are errors; nullable enabled; no suppressed gates.
- English source; user-facing text in en, tr, de, fr, es.
- API base `/api/v1/orgs/{orgId}`; errors are ProblemDetails.
- Stale version: 409. Idempotent replay: 409 `idempotency.replayed` with `Location`; changed body: 422 `idempotency.mismatch`; running: 409 `idempotency.in_progress`.
- Session limits: 10 hours absolute, 8 hours idle.
- Runtime roles neither own tables nor bypass RLS. No context means no rows.

## Review Focus

- A pooled connection reused after another tenant's transaction returns no rows (Task 2).
- `create-tenant` run twice, or concurrently, keeps the first password (Task 3).
- Turkish dotted and dotless I in e-mail lookups finds the same account (Task 4).
- A worker killed while holding a lease does not lose or duplicate an event (Task 5).
- An OIDC callback replayed or sent to another provider is refused (Task 6).

## Tasks

Each task starts with failing tests, ends with a passing gate, one review and a local commit.

- [x] **1. Scaffold.** `ProteoFM.slnx`, central pins, lockfiles, four `src` projects, unit, integration and architecture tests, `tools/{build,test,lint,verify}.sh`. Check: `tools/build.sh` exits 0; the architecture test fails when `Modules` references `Api`.
- [x] **2. Schema and isolation.** Initial migration: tenants, facilities, users, memberships, role assignments, auth providers, external identities, sessions, audit, idempotency, outbox; grants and RLS. `ITenantSession`. Check: direct SQL as the runtime role sees one tenant only, and none without context.
- [x] **3. Bootstrap.** Migrator commands `migrate`, `create-tenant`, `end-sessions`; password from protected standard input. Check: a repeat creates no rows and keeps the hash.
- [x] **4. Local identity and permissions.** Sign-in, sign-out, session tickets, lockout, CSRF, tenant switch, 19 x 5 role matrix. Check: matrix tests, expiry tests and revoked membership on the next request.
- [x] **5. Profile write, audit, idempotency, outbox, worker.** Check: rollback leaves no event; two workers deliver once; dead letters are listed.
- [x] **6. Federation.** Several LDAP and OIDC providers per tenant, configuration revisions, encrypted secrets. Check: section 05 acceptance on two LDAP and two OIDC fixtures.
- [x] **7. Web shell.** Astryx shell, sign-in, tenant selector, profile, development form and 200-row table, five locales, generated API types. Check: type check, lint, Vitest, Playwright Chromium and WebKit, axe.
- [x] **8. Deployment.** Compose, Caddy with TLS and rate limit, Mailpit, SeaweedFS, health checks, generated secrets. Check: cold start and restart keep data.
- [ ] **9. CI, documents, brand.** Workflow, ADRs, ERD, data dictionary, permission matrix, error catalogue, ledger, screen specifications, brand draft. Check: `tools/verify.sh` exits 0.
- [ ] **10. F0-T.** Clean installation twice on empty databases, results recorded.
