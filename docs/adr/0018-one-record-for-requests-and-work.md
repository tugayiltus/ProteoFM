# ADR-0018: One record for requests and work, with one count per organization and year

**Date**: 2026-12-25
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

People ask for something in the portal, and planners create work themselves. An approved request becomes work. The person
who asked follows it by its number until the end. The portal must never show internal notes or details of staff.

## Decision

- One table, `org.work_orders`, holds requests and work. Approving a request changes its state, not its id or number.
- `WorkOrderRules` is the only authority about which action is possible in which state. It is a pure class, and a test
  names every state with every action.
- The number is the year and a count, shown as `2026-00042`. The year follows the time zone of the organization.
- A row in `org.work_order_counters` per organization and year gives the count. It is changed in the transaction that
  saves the record, so a refused record leaves no gap.
- The portal has its own service and its own answer types. An internal field reaches it only when somebody adds it there.
- The record keeps its facility when its asset moves to another one.

## Alternatives Considered

### Alternative 1: A table for requests and another one for work
- **Pros**: The portal could not read a column of the work by accident.
- **Cons**: An approval copies the record, and history, files and links have two owners.
- **Why not**: The specification asks for one identity from the request to the closing.

### Alternative 2: A sequence of PostgreSQL
- **Pros**: Nobody waits for a number.
- **Cons**: A rollback leaves a gap, and every organization and year needs a sequence of its own.
- **Why not**: Creating a sequence needs rights that the API does not have.

### Alternative 3: The highest number plus one
- **Pros**: No further table.
- **Cons**: Two people at once get the same number, and one of them is refused.
- **Why not**: The person would have to send the form again.

## Consequences

### Positive
- The requester and the planner speak about the same number.
- A new state or action is decided in one place.

### Negative
- Records of one organization that are created at the same moment wait for each other.
- The table has columns that a request does not use yet.

### Risks
- A long transaction that took a number holds up the others. The number is taken right before the record is saved.
