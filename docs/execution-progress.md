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
- Next: Task 4, local identity and permissions.
