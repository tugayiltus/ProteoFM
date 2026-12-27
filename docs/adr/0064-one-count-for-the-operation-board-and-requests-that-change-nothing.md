# ADR-0064: One count for the operation board, and requests for support that change nothing

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The dashboard, the list of work orders and the board of the planners show how much work a department or a person has. Different queries give
different numbers, and people stop trusting them. The board also needs a state "read", and it must not lose work that is postponed, waits for
a review, waits for approval or was rejected.

A technician who cannot go on alone could only pause the work or tell somebody. A pause does not say what is needed, and passing on work without
a decision leaves open time and access that nobody ended.

## Decision

- `GET /reports/work-distribution` counts states, people and departments in one answer. It reads the rows of `WorkOrderReader.Visible`, so the
  limits by type and the sensitive work are those of the list. The list has a filter for the same columns (`column`).
- "Read" is the present state `Viewed`. The total holds work that was there in the period. Rejected requests and those that wait for approval are
  no work and have counters of their own. The department of work is the department whose queue holds it.
- A card is moved through a dialog that a mouse and a keyboard reach alike. Each step carries the version of the card.
- A request for support or for a handover is a record of its own in `support_requests`. It changes neither state nor assignment. Only the approval of a
  handover gives the work to another person, in the same transaction that ends the running time and locks the work. One request can wait
  for each piece of work. It lapses when the person no longer has the work.
- A page that the menu does not have is closed in the browser as well. The server stays the one that decides.

The change came with the commits `e9ec8ea0`, `04b94065` and `b2b3dcf5`. It builds on ADR-0025 (personal data) and ADR-0054 (limits and counts).

## Alternatives Considered

### Alternative 1: Count in the browser from the pages of the list
- **Pros**: No new endpoint.
- **Cons**: The list comes in pages, so the browser would read all of it for one number.
- **Why not**: The numbers would be late or wrong for a large site.

### Alternative 2: The handover as a new state of the work
- **Pros**: The request shows in every list without another table.
- **Cons**: The work would leave its real state, and the clock of the promised times would need another rule.
- **Why not**: A request must not change the work. A refusal would have to restore the earlier state.

### Alternative 3: Change the work when the card is dropped
- **Pros**: One step less for the mouse.
- **Cons**: Pausing, handing in and cancelling need a reason, and a slip of the hand would start work.
- **Why not**: The keyboard and the mouse would work differently.

## Consequences

### Positive
- The card of a department, the list and the people show the same number for the same filters.
- A planner sees what was tried and which skill is needed before deciding.

### Negative
- Each column of the board is a question of its own to the server. People come eight at a time for this reason.
- The needed skill is free text, so it is not matched with the skills of the people.

### Risks
- The rule for closed pages compares with the menu. When the server allows reading a page that the menu hides, the page needs an
  exception in `closedPages.ts`.

## Amendment 2026-12-27: the rules of the cards below

### Context

The board was written before the service zones, the leave and the messages (ADR-0061). A planner could approve a handover to a person who does not
serve the place or is on leave at that time. The work then stood in the list of affected work at once.

### Decision

- An approved handover asks the conditions of ADR-0061 in their order: zone, kind of work, skill, qualification, absence. The time is the one of the
  list of affected work: from the moment at which the work is due, as long as it is estimated. A refusal is one of the `schedule.*` codes, and the
  request goes on waiting. The shift is not asked, because a handover has no time.
- The right and the limit by type stay with the assignment, which answers `work_order.wrong_target`.
- An assignment from a card of the board is the assignment of the page of the work. It keeps the right and the limits. Zones and leave
  that do not fit show in the list of affected work, as before.
- Lists, numbers and names of hidden work were checked again. They come from `WorkOrderReader.Visible`, and planners whose limit hides the work do
  not hear of a request.
- A technician has `/workforce` in the menu for the own leave, so the page is open. Only the sections of a planner are missing.

### Alternatives Considered

- **Leave it to the list of affected work:** the planner would decide twice about the same work.
- **Ask the same conditions for each assignment:** a planner may give work on purpose to somebody who comes back tomorrow. ADR-0061 left this to
  the list, and this card does not change it.

### Consequences

- The planner learns the reason in the dialog and chooses somebody else.
- After an approved handover the earlier person may not see the work any more, so the notification about the decision is not delivered to that
  person. A notification never names hidden work.
