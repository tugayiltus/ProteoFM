# ADR-0074: A person shares the own position, only during a shift and only under a decision of the organization

**Date**: 2026-12-30
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

A dispatcher can send the nearest person when they see where people are. The same data can watch people the whole day. The
product knows two single checks already: a rule of a work order (ADR-0046) and one position for each action of a visit
(ADR-0056). A continuous position is a different thing, so it needs limits of its own, and it must be useful with as little
data as possible.

## Decision

**Off until the organization decides.** The decision names the purpose, who may look, the least time between two positions and
the retention. Decisions are numbered and never change. A new one stops the intake until the person agrees to it. A decision
without terms ends the collection.

**Only the person starts it.** They choose one of their own running shifts and agree to the decision that they have read. Only
the sign-in that started it sends positions. Every device of the person can stop it. During a break no position is taken, and the
last one disappears from the map.

**The end follows from the facts.** One rule looks at the shift, the absences, the membership and the role at the site, the
sign-in and the decision. The intake, the state of the person, the map, the live way and the worker all ask this rule. The worker
only writes the end down, so nothing depends on when it runs.

**A position counts only for its own time.** A measurement from before the start, from a break or from after the end is refused.
A late one from inside the session is kept with its time. A position is marked when it is old (two intervals and a
minute without a newer one) or less accurate than 100 meters. The accuracy is always shown.

**Looking needs an own permission, and the person sees it.** `ViewLiveLocations` belongs to a site, or to the whole organization
when the decision says so. The live way (ADR-0062) carries only that something has changed, never a position or a name. It asks
the permission again every two seconds and ends when it is gone. Every reading of the map is noted for each person on it, in rows
of five minutes, and the person reads that list.

**Everything has an end.** A position is deleted when its retention is over. The worker deletes it without a right to read it.
A session and its looks go 90 days after the end. A shorter retention counts at once also for what exists, a longer one does not.
When personal data is cleared, the sessions, the positions and the looks at them go. Vendors read nothing, in the database too.

**Work does not depend on it.** Nothing in the assignment of work asks for a position. A person who refuses the permission of
the device is assigned like everybody else.

## Alternatives Considered

### Alternative 1: Start automatically with the shift
- **Pros**: the map is complete.
- **Cons**: nobody decides about their own data, and a forgotten device goes on.
- **Why not**: the start has to be an action of the person.

### Alternative 2: Positions inside the live stream
- **Pros**: one request less for each change.
- **Cons**: a look could not be noted exactly, and a stream that stays open too long would leak positions.
- **Why not**: signals and a normal reading give one place for the permission and the list of looks.

### Alternative 3: The worker ends the sessions
- **Pros**: one column says everything.
- **Cons**: positions would be taken after the shift until the worker runs, or for as long as it stands still.
- **Why not**: a limit of privacy must not wait for a job.

### Alternative 4: Only the last position
- **Pros**: the least data.
- **Cons**: the person could not check what was taken, and a retention would mean nothing.
- **Why not**: the organization can choose a retention of one hour, and only the person reads the track.

## Consequences

### Positive
- Collection stops at the moment when its reason ends.
- The person sees what was taken, for how long it is kept and who looked.

### Negative
- A person has to start again after each sign-in and in each shift.
- Each reading of the map writes to the list of looks.

### Risks
- A device can report a false position. Nothing is decided from it.
- A browser sends positions only while the page is open. The mobile app comes later.
- A person who looks at the map can write down what they see. The list of looks shows that they looked.
- The migration does not go back while a session exists.

## References
- ADR-0046 (rules in the field), ADR-0056 (one position per action), ADR-0062 (the live way), ADR-0065 (own roles),
  ADR-0063 (vendors).
