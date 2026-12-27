# ADR-0061: Zones and valid qualifications limit the candidates, and leave moves no work

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The assistant chooses people by right, kind of work, skill and free time (ADR-0052), and a visit sorts equal people by
distance (ADR-0056). Three things were missing. Teams serve areas, and the nearest person may be the wrong one. A
skill that needs a certificate is worth nothing after the certificate has ended. And leave was an absence that a
planner wrote, without a request and without a look at the work behind it. When a right, a certificate or a shift
changes, existing work must not go to somebody else unseen.

## Decision

### Zone

- A service zone has a name, places and people. A place is a whole site or a location with everything below it. A zone
  can reach over several sites.
- A place that lies in an active zone belongs to the people of that zone. A place in no zone belongs to the people who
  have no zone in this site. Without any zone nothing changes for a site.
- Work without a location counts only for zones of the whole site.
- A planner sees a zone that touches one of their sites, and changes it only when all its sites are theirs.

### Qualification

- A qualification is a record of a person and a skill with a first day, an optional last day and an optional document.
  A renewal is a new record, so the history stays.
- A skill says whether it needs a valid qualification. The skill of the profile stays necessary as well.
- The qualification has to be valid during the whole booking. The days count in the time zone of the site of the work.
  Two records without a gap count as one.
- The document is a file with the scan and the quarantine of every file (ADR-0027). The person and the people who plan
  them open it. It is deleted with the qualification.

### One set of rules

- Booking, moving, handover, the assistant, the candidates of a visit and the deputies of a leave ask the same rules
  in the same order: right, zone, kind of work, skill, qualification, shift, absence, other bookings. There is no
  second list of candidates.
- Distance only sorts people who fulfil all rules and are free at the same time. It comes from the last position that
  a person sent with an action, while it is recent. The answer names the action and the time. Without a position the
  person stays in the list. Nothing is followed in the background.

### Leave

- A technician asks for a first and a last day. No reason, balance or pay is asked for or stored.
- A waiting request is no absence. It changes neither shift nor capacity.
- A planner of one of the sites of the person decides. Before and with the decision they read the work that is in the
  way: bookings in the period, work of the person that is due in it, and open work that only this person could do.
  Each has its deputies by the rules above. Work without a deputy is critical and comes first.
- The same look shows the coming periods of maintenance plans that have no work order yet: those that the person has by
  the plan, and those that nobody has and only this person could do. The maintenance calendar computes them. Nothing is
  stored. One look reads at most 2,000 periods. When there are more, those with the highest priority stay, then the
  earliest ones, and the answer says that it is not complete.
- The approval holds the bookings of the person while it writes one absence, and reads the work again after that. The
  bookings stay. A booking that was made after the first look is in the answer, and a later one is refused.
- Cancelling removes the absence, and the time is free again. When a planner removes the absence, the leave ends too.
- Work or maintenance that the planner may not see is shown as a time without content.
- Whoever plans at a site of the person is told about a new request, and the person about the decision. The text names
  the person and the days, but neither a reason nor the work. Both belong to the notifications about changes of state.
- A planner decides about their own leave only when nobody else can: no other active member with the right to manage
  work at a site of the person. Otherwise the decision is refused, also a rejection. Cancelling stays possible.
- The same rule counts for an absence that planners write or remove for themselves, because it would go around the
  request. An absence has no way to change it. This is new for the absences of ADR-0052: whoever plans and works at the
  same site asks for leave, or lets the other planner write the absence.

### Affected work

- `workforce/affected` lists the work of a site whose person does not fulfil the rules any more, with the first
  reason. It is computed on each read and not stored, so no change can forget to write it.
- Nothing in this list moves by itself. The planner moves the booking or assigns the work with the ways that exist.
  The assistant only takes work that nobody has.

## Alternatives Considered

### Handing the work over when somebody is away

- **Pros**: no work waits for a planner.
- **Cons**: people get work that nobody agreed with them, and a wrong date in a certificate moves a whole week.
- **Why not**: the planner has to see the consequence before it happens.

### A stored list of affected work

- **Pros**: a short read, and a notice could be sent for each new line.
- **Cons**: each place that changes a role, zone, shift, skill, certificate, leave or work has to update it.
- **Why not**: one forgotten place hides work. The read touches only assigned work of one site.

### A zone as a wish that only sorts

- **Pros**: work always finds somebody.
- **Cons**: the freer person from the other end of the region would still be chosen.
- **Why not**: the requirement is a limit. A zone out of use lifts it in one step.

### Leave as a second kind of absence

- **Pros**: one table fewer.
- **Cons**: every reader of absences would have to know the states of a request.
- **Why not**: one reader that forgets the state would block time for a request that nobody approved.

## Consequences

### Positive

- The planner, the assistant and the list of deputies cannot disagree about who may do work.
- A certificate that ends is noticed before the work, without a job in the background.

### Negative

- As soon as a site has one zone, its people serve only that zone. Who works everywhere has to be in every zone.
- A skill that begins to need a qualification puts all its booked work on the list until the certificates are written.

### Risks

- Nobody is told about new affected work. The planner has to open the list.
- In an organization with one planner that person still approves their own leave. The audit names who decided.

## Related

ADR-0027 (files), ADR-0052 (bookings and the assistant), ADR-0054 (limits by work type), ADR-0056 (visits and positions)

## Amendment 2026-12-27

The limits by work type of ADR-0054 hold in the regional planning too.

- A limit is part of the first condition, the right. A person who may not see the type of the work is no candidate and no
  deputy, and booking them is refused with `schedule.no_permission`, also when they serve the zone. The order of the
  conditions and the codes stay as they are.
- Affected work and the look at a leave read work through `WorkOrderReader.Visible`. A booking of the person outside the
  limit of the planner is a time without content, like work of another site. Open work outside the limit is not mentioned.
- A coming period of maintenance that the person has by a plan is a time without a name when its type is outside the limit
  of the planner. A period that nobody has is left out then, because only the planners of that type can act on it.
- So a planner with a limit can approve a leave without knowing which hidden work is in the way. The time is shown, and a
  planner who sees the type finds the work in the list of affected work.
- Zones, skills, qualifications and leave are settings or belong to the person. They name no work and are not limited.
