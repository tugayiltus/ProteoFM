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
- Task 5 core is done: profile write with version check, audit, idempotency keys, outbox with leases,
  retries and dead letters, and the worker process. `dead-letters` and `retry-dead-letters` are migrator
  commands. Twelve tests fail when ten protections are removed in a copy.
- A security review found three problems, now fixed with tests: an organization switch extended the ten hour
  limit, parallel switches of one session started several, and the sign-in limit saw only the gateway address.
  The deployment must set `Gateway:Network`.
- Open for later tasks: metrics for outbox age and failures, and removal of old idempotency records.
- Next: Task 5b, SMTP mail from the outbox, password reset, e-mail confirmation, MFA and recovery codes.
