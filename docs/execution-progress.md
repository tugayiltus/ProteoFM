# Execution progress

| Card | Status | Starting revision |
| --- | --- | --- |
| F0 | In progress | UNBORN |

## F0

- Workspace moved to `/Users/lektuel/claude/ProteoFM` on Tugay's instruction (2026-12-24).
- Tools found: .NET SDK `10.0.404`, Node.js `26.9.0`, npm `11.19.1`, Git `2.55.0`,
  Docker `29.5.2`, Compose `5.6.0`.
- Tasks 1 to 3 are done: scaffold, first schema with forced row-level security, and the migrator
  commands `migrate`, `create-tenant` and `end-sessions`. `tools/verify.sh` passes.
- Four isolation tests fail when the tenant policy is replaced by `USING (true)`.
- New migrations go through `tools/add-migration.sh`.
- Task 4 is done: local sign-in, server-side sessions, organization switch and the 19 x 5 role matrix.
  Eight tests fail when six protections are removed in a copy.
- A security review found that a shared organization could reach another person's account row. Accounts
  are now visible only to their owner; organizations read `identity.member_profiles`.
- Password reset, e-mail confirmation and MFA wait for the outbox and SMTP (Task 5).
- Next: Task 5, profile write, idempotency, outbox and worker.
