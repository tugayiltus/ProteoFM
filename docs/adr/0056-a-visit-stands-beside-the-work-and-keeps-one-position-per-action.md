# ADR-0056: A visit stands beside the work and keeps one position per action

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

A call centre takes calls, plans visits and follows them. A technician drives to the place, works there and leaves. The
work order already has its states, its timer, its evidence and its review, and a booking already says who comes when
(ADR-0052). A visit must not become a second way to finish work. The telephone number of a caller and the position of a
technician are personal data, and nobody may be forced to give a position away.

## Decision

### Service call

- A service call is a record beside exactly one work order: the channel, the caller, the number of a document, the place
  of the fault in words and, when known, as a point. Both are stored in one transaction. The site, the state, the queue
  and the person stay on the work order alone.
- A request from the portal stays a request. The list of the call centre shows both, and each record names its source, so
  that a telephone call and a request of another department are never mixed up.
- The telephone number goes only to people who plan the work of the site, and only when they open the call. No list, no
  report and no exported file has it, for nobody. Clearing the personal data of a person also clears the calls with one of
  their numbers.
- The call centre works with the rights that planners already have. There is no new role.

### Visit

- A visit belongs to a booking. The person and the planned time come from the booking and are not copied, so that a visit
  and the schedule cannot disagree. Moving the booking moves the visit, and a handover before the arrival takes it along.
  Taking the time back cancels a visit that nobody has begun. After the arrival no planner moves the booking or takes it back.
- Only the person of the booking arrives and finishes. Whoever is no longer a technician of the site
  does not arrive, but may finish a visit that has begun. The time between both is how long the person was there. It is not
  working time: the timer of the work stays the only source for that.
- A visit never starts, holds, delivers, closes or approves work, and it does not touch the timer. Finishing gives the
  booking back, so that another visit can be planned.

### Position

- An arrival and a finish take at most one position each. The position is optional in the contract, and its presence is
  the consent for this one action. Without it the action is stored in the same way, without a warning to anybody.
- A position has the time at which the device measured it. Whoever reads it gets its age too. No answer calls a position
  live, and nothing is followed between two actions.
- The point of the fault and the position of a device are two fields of different records. One never fills the other.
- A position is shown only to people who plan the site of the visit. Clearing personal data deletes it.
- The day is a list. A map needs a provider and is a connection point: the setting `FieldService:MapProvider` knows only
  `None` today, and the server does not start with another value.

### Dispatcher

- Another person needs a reason, which is kept as a comment of the work. A dispatcher may put begun work on hold, which
  stops the timer, and may let it go on. Going on starts no timer, because only the technician knows when they work.
- There is no restart. Work on hold goes on, and closed work is reopened with a reason. Earlier time entries stay.

## Alternatives Considered

### A field service order of its own

- **Pros**: the call centre could have its own states.
- **Cons**: two records with a state for one fault, and two places where work can end.
- **Why not**: the review of the work could be avoided through the second record.

### States of the visit inside the work order

- **Pros**: no new table.
- **Cons**: work with several visits has no place for the second one.
- **Why not**: "arrived" is not a state of the work, and the review would depend on it.

### A right of its own for the telephone number

- **Pros**: finer control.
- **Cons**: one more right that every role has to explain, and no role that would have one without the other today.
- **Why not**: whoever plans the visit has to call back. The place to divide it is the list of rights by kind of work.

## Consequences

### Positive

- The review, the timer and the evidence have one way, with a visit and without one.
- Refusing a position has no effect on the work.

### Negative

- A visit needs a booking, and so a shift of the person.
- The person who arrives still has to start the work.

### Risks

- A number that somebody writes into the title or the description is not protected. The form says so.
- Callers who have no account are not covered by the clearing of personal data. Their calls stay until there is a time
  limit for them.

## Related

ADR-0001 (identity), ADR-0027 (files), ADR-0052 (bookings and the assistant)
