# ProteoFM

Open-source, multi-tenant facility management: requests, work orders, maintenance, assets.

## Workspace

- All code lives in `/Users/lektuel/claude/ProteoFM`. Tugay decided this on 2026-12-24. It replaces
  the `~/Desktop/ProteoFM-v2-work` path and the "never modify `~/claude`" rule in the specification,
  for this folder only. Other projects under `~/claude` stay untouched.
- The specification is `/Users/lektuel/Desktop/ProteoFM v2/ProteoFM-FINAL.md`. Keep it outside Git.
- Never reuse code, data, secrets or migrations from an earlier ProteoFM.
- Remote: `origin`, the private repository `tugayiltus/ProteoFM`. Pushes to working branches and draft pull requests into
  `main` are allowed. Pushes to `main`, merges, force-pushes, tags, releases, deployment and a change of the visibility
  need separate authorization from Tugay.

## Stack & Architecture

- .NET 10 modular monolith: `src/ProteoFM.Modules` holds the rules; `Api`, `Worker` and `Migrator` refer only to it.
- Web client in `web/`: React 19, TypeScript, Vite, Astryx. Read `web/AGENTS.md` before work on the interface.
- PostgreSQL 17, Caddy, SeaweedFS, Mailpit through `deploy/compose.yaml`. Overview: `docs/architecture.md`.

## Commands

| Task | Command |
| --- | --- |
| Build, lint | `tools/build.sh`, `tools/lint.sh` |
| Tests | `tools/test.sh unit`, `integration`, `ldap`, `web`, `browser`, `only <TestClass>` |
| Everything, with a fresh installation | `tools/verify.sh` |
| Only the installation test | `tools/test-deployment.sh` |
| Local server, demo data | `tools/server.sh start`, `tools/server.sh demo` |
| New migration | `tools/add-migration.sh <Name>` |
| Rewrite contract and client types | `tools/api-types.sh` |
| Rewrite database and permission reference | `tools/reference.sh` |

## Quality gates

- Run no tests on this computer, of any suite. Build, lint and type checks may run here. Warnings are errors, ESLint runs
  with `--max-warnings=0`.
- Tests run on GitHub Actions: `.github/workflows/verify.yml` runs `tools/verify.sh` for each pull request. Push the working
  branch, open a draft pull request into `main` if it has none, and wait for the run of that commit:
  `gh run watch <run-id> --exit-status`. A new push cancels the active run, so push again only after it finished.
- A task is done with a green run on its latest commit. The next task starts after that. After three failed fixes for the
  same error, stop and report.
- Check `git diff --cached` for secrets before each commit. Secrets of the workflow belong in GitHub Actions secrets.
- Never disable, skip, delete or weaken a rule or a test, never suppress an analyzer warning, and never use
  `continue-on-error`.
- Write the tests with the code.

## Conventions

- Code, documents and commits in plain English. Interface texts in all five files of `web/src/i18n/locales`.
- A new table needs `tenant_id`, a policy in `RowLevelSecurity.cs`, column rights, an isolation test and a line in
  `docs/reference/database-notes.json`.
- Database work for an organization goes through `ITenantSession`. Side effects go through the outbox, in the same
  transaction as the change.
- A new error code goes into `docs/reference/errors.md` and into the five languages.
- A new screen goes into `docs/reference/screens.md`, a finished card into `docs/reference/test-ledger.md`.
- Never edit an applied migration or a generated file.
- Package versions stand in `Directory.Packages.props` and `web/package.json`, always exact.
- LDAP tests need `tools/test.sh ldap`. Colima cannot mount folders under `/private/tmp`.

## Architectural decisions

- `docs/adr/README.md`. A new decision gets a new ADR; an accepted one is not rewritten.

## Docs

- `README.md`, `capabilities.md`, `SECURITY.md`, `CONTRIBUTING.md`, `docs/reference/`, `docs/user-guides/`.
- The bold labels in the guides are checked against the translations.

## Session continuity & memory

- Resume from `docs/execution-progress.md`, then compare it with the working tree.
- `artifacts/dashboard/status.json` feeds the local dashboard (`tools/dashboard.sh`). Update it with every task or card.
