# ADR-0019: Service targets as published versions, with one period per run of the clock

**Date**: 2026-12-25
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

An organization promises to answer and to finish work within working time. The promise, the working hours and the
priority can all change while work is running, and closed work can be reopened. A result that was once in time must not
become late because somebody changed a setting afterwards.

## Decision

- A policy and a calendar are series of versions. A draft can change; a published version cannot. The database refuses
  the change too.
- A policy holds for the whole organization or for one site. The policy of the site goes before the other one.
- `org.sla_periods` keeps one row per run of the clock, with the versions of the policy and the calendar that were in
  force at its start, the computed targets, the pauses and the result. Work has at most one open period.
- Reopening begins a new period. The old one stays as it ended.
- A new priority computes the targets again from the start of the period, with the same versions. The history records it.
- `SlaClock` has two methods, one to begin and one to follow. It derives pause, response and end from the state of the
  work, so an action does not say which of them it means.
- The due date that a planner sets by hand goes before the computed target. It hides the target and does not change it.

## Alternatives Considered

### Alternative 1: Compute the targets each time they are read
- **Pros**: No table of periods and nothing to keep in step.
- **Cons**: Lists cannot be filtered or sorted by the target in the database, and pauses need the whole history.
- **Why not**: A changed policy would change the results of finished work.

### Alternative 2: Columns on the work order
- **Pros**: No join.
- **Cons**: Reopening overwrites the result of the first run.
- **Why not**: The first result has to stay for reports.

### Alternative 3: Copy the targets and hours into each period
- **Pros**: A period needs no other table.
- **Cons**: The same hours and targets are stored with every piece of work.
- **Why not**: Published versions never change, so a reference says the same.

## Consequences

### Positive
- A result stays true to the promise that held when the work began.
- A new action of the work follows the clock with one call.

### Negative
- Work that began before the first policy was published never gets a target.
- Old versions stay in the database for good.

### Risks
- An action that forgets the call leaves the clock behind. The next action corrects the state, but not the lost time.
