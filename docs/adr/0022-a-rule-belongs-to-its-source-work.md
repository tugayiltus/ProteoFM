# ADR-0022: A recurrence belongs to its source work, and the worker makes one piece at a time

**Date**: 2026-12-25
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

A planner lets a piece of work come again: on days of the calendar, or some time after the closing. The rule can
change, the worker can be off for days, two workers can run, and people close, reopen and cancel work meanwhile. No day
may give two pieces of work, and a long pause must not give a pile of them. Commit 55ff645 adds the rules.

## Decision

- `org.work_order_recurrences` keeps the versions of a rule. A rule belongs to its source, the work whose fields are
  copied. At most one version for a source is in force. A version that no longer counts never changes.
- Work that a rule made names its source in `recurs_from_id`. Every piece of the row leads to the same rule, so two rules
  never make work from one source.
- A rule by calendar counts from a fixed day, the due day of the source or else the day it was entered. A 31st becomes
  the last day of a short month and comes back afterwards. The day at the site names the period, not the moment.
- A rule by closing waits for the closing of the latest work. Reopening takes the date away, cancelling ends the rule.
  A rule by calendar goes on whatever happens to the work.
- `RecurrenceSweep` runs in the loop of the worker that also brings back postponed work. One transaction makes the work,
  starts its clock and moves the rule past the present moment. Missed days give one piece of work.
- Everybody locks work before its rule. The worker shares the source, because new work names it.

## Alternatives Considered

### Alternative 1: Each piece of work carries the rule for the next one
- **Pros**: No table, and a change concerns only what follows.
- **Cons**: The fixed day gets lost after a short month, and two pieces can go on with the same rule.
- **Why not**: A rule that everybody can find and stop in one place is worth a table.

### Alternative 2: Make all pieces of work in advance
- **Pros**: The plan is visible for months.
- **Cons**: A changed rule has to remove work, and lists fill with work that nobody can do yet.
- **Why not**: It cannot serve a rule by closing.

## Consequences

### Positive
- A repeated run, a second worker or a long pause makes nothing twice.
- Planned maintenance can use the same loop and the same transaction.

### Negative
- The worker may insert work, periods and numbers, which only the API could do before.

### Risks
- A new action that closes work has to go through `WorkOrderService.ChangeAsync`. Otherwise a rule by closing never hears
  of it.

## Amendment 2026-12-26

A review found gaps in these rules.

- A rule remembers the last day for which work was made, and hands it to the next version. No version makes that day or
  an earlier one again, also after a stop.
- When the latest work is cancelled, a new rule by closing follows the work on which the planner sets it.
- Work on an asset takes the present place of the asset. An asset in another site ends the rule, like an asset out of use.
- A category out of use is left out. A work type out of use is still copied, because work needs one and maintenance must
  not stop.
- The fixed day lies at most ten years before or after the day on which the rule is set.
