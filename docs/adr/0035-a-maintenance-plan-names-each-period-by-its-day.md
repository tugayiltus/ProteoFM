# ADR-0035: A maintenance plan names each period by its day, and a record makes its work once

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

A planner says how an asset is maintained: what, by whom, how long, how often, in which months and until when. Each
period must give one work order, also with two workers and after a restart. One period can move without the others, and
its first target has to stay. Two plans must not need the same asset, person or team at the same time without anybody
noticing. The recurrence of ADR-0022 copies one piece of work and has no draft, no exceptions, no warning and no moved
period, but it already counts days well. Commit 5b2274e adds the plans, commit c02137a their tables.

## Decision

- A plan belongs to one asset and has no site of its own. Its site is the present site of the asset.
- What a plan says stands in revisions. A published revision never changes, and the database refuses it too. A change
  makes a draft, and the draft counts from its publication. A change of the dates needs a reason.
- The day of the schedule names a period, also after a move. `org.maintenance_occurrences` has one row for each plan and
  day, so its unique index is the last guard against a second work order. Coming periods have no row: the schedule of
  the plan gives them, in the preview, the calendar and the worker alike.
- `RecurrenceSchedule` stays the only code that counts dates. `MaintenanceSchedule` adds months, skipped days and an
  end. Plans have a time zone of their own, and the worker runs them in the loop of the other sweeps.
- The work is made a number of days before its target. This warning is 0 to 90 days and never longer than the shortest
  distance between two periods.
- After a standstill only the latest period gets work. The earlier ones stay visible as missed, and a planner can give
  each of them a new date.
- A suspended plan makes no work and keeps the open work. Periods that pass meanwhile are recorded as suspended. The
  worker suspends a plan itself when its asset or the place is out of use.
- A move changes one period. `first_due_at` stays, and nobody has a right to change it. `org.maintenance_moves` keeps
  each move with both dates, the person and the reason. When the work exists already, its target moves too, and the
  technician gets a message.
- A plan is published, resumed or moved only without a conflict: no other published plan needs the same asset, person or
  team between the target and the end of the duration. There is no way around it except another date. These actions lock
  the organization, so two of them cannot pass the check together.
- Open work counts with the asset, person, team and estimate of its work order, because people can change them by hand.
  It counts also while its plan is suspended, and a plan comes back only when its open work fits too.
- The check covers 366 days, from now or from the first coming period when that is later.
- A published revision names who published it, and the work names the same person. A moved period follows the next
  revision. A plan is not published with an end before the target of a moved period.
- The work of a period belongs to the site where it was made. Only a planner of that site can move it.

## Alternatives Considered

### Alternative 1: Store all coming periods in advance
- **Pros**: The calendar is a plain query, and a move is a plain change.
- **Cons**: A plan without an end needs a horizon and a job that extends it. Each new revision has to replace rows.
- **Why not**: The rows can differ from the schedule, and then the preview and the worker disagree.

### Alternative 2: Extend the rules of `org.work_order_recurrences`
- **Pros**: One table less, and one sweep.
- **Cons**: A rule needs a source work order, but a plan exists before its first work. Drafts, moves and missed periods
  have no place there.
- **Why not**: Both kinds would carry columns that only the other one needs. They share the code for dates and work.

### Alternative 3: Publish a conflicting plan with a warning
- **Pros**: The planner decides, for example when two teams can work on one asset.
- **Cons**: A warning is easy to miss, and the conflict comes back every period.
- **Why not**: The second of two conflicting plans must not be published silently. A new date with a reason is clear.

## Consequences

### Positive
- The preview, the list, the calendar, the asset and the worker show the same periods, because one place counts them.
- A broken first target stays visible in the list after a move.

### Negative
- Coming periods are counted for each request, so a list covers at most 366 days, and no day more than five years ahead.
  With more than 10,000 periods it is refused, and the person chooses a shorter time or one site.
- Publishing waits while another planner of the organization publishes.

### Risks
- The conflict check does not see what lies more than 366 days after the first coming period. Two plans that meet only
  later are both published, for example a plan for each week and one for every third year. Their next publication or move
  shows it, and otherwise nobody is told.
- The conflict check sees plans only. Ordinary work orders, departments and the shifts of people are not part of it.
- A plan follows its asset to another site. A team of the old site is then left out of new work, and somebody has to
  assign it.
