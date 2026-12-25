# ADR-0020: Escalation levels copied into the period, and one stored moment for the next one

**Date**: 2026-12-25
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Work whose time runs out has to reach other people, in up to three levels. The levels follow the working time, stop
during a pause and move with the priority. Each one comes once, also with several workers and after days without any.
The rules change more often than the promise and are not a promise themselves.

## Decision

- `org.escalation_rule_sets` keeps one set of rules for the organization and one for each site that needs its own. The
  set of the site replaces the other one. It has no drafts and no versions to publish.
- A level is a percentage of the time for the resolution, with its recipients.
- A period copies the levels when it begins (ADR-0019). A later change does not touch running work.
- The period keeps the highest level that was reached and the moment of the next one. `SlaClock` computes the moment
  after each change of the work. It is empty during a pause, after the end, and while nobody has to work on it.
- The worker looks for moments that have passed, locks the work, and records every level that is due in one
  transaction. `org.escalations` accepts each level once per period.
- A person escalates with a reason. This adds a record without a level and does not change the levels that are to come.

## Alternatives Considered

### Alternative 1: Published versions, as for policies
- **Pros**: The same pattern, and a period needs only a reference.
- **Cons**: A draft and a publication for a setting of three numbers.
- **Why not**: Nobody has to prove later which rules were in force. The records themselves say who was to be told.

### Alternative 2: Compute the levels in each run of the worker
- **Pros**: No stored moment to keep in step.
- **Cons**: Each run reads all open work and computes working time for it.
- **Why not**: The cost grows with the open work and not with the work that is due.

### Alternative 3: One scheduled job for each level
- **Pros**: The job runs at its exact time.
- **Cons**: Every pause and every new priority has to find and move the jobs.
- **Why not**: A job that is missed or moved wrongly is hard to notice.

## Consequences

### Positive
- The search for due work uses one small index.
- After an outage nothing is lost and nothing comes twice.

### Negative
- The same levels are stored with every period.
- Work that began before the rules existed is never escalated by time.

### Risks
- An action that forgets to call the clock leaves the moment behind. The worker checks the state again before it records.

Amendment 2026-12-26: the worker does not check the state again before it records. Every action that changes the state
calls the clock in the same transaction, and the database refuses a moment on an ended or paused period.
