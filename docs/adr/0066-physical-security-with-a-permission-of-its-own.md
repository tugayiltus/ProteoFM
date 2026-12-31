# ADR-0066: Physical security with a permission of its own

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Guards walk routes, hand their shift over, record incidents and let visitors in. A patrol looks like a round of inspections
(ADR-0044), and cleaning already stands on those rounds (ADR-0053). An incident looks like a work order, but it is read by far
fewer people: it can name persons, a theft or an injury. Work orders are visible to planners, technicians, requesters and
everybody with a report, so a rule that hides some of them would have to hold in each of those places.

## Decision

**Patrols stand on the rounds.** A route is a program of inspections and a patrol is a round. `org.patrol_programs` and
`org.patrol_rounds` stand beside them and decide what a program or a round is. The points are places, in their order, and a
route may pass one place more than once. The lists and the history of inspections leave patrols out.

**A visit is a scanned label.** `org.patrol_visits` holds the point, the person and the time. The code of the label that is
valid now has to belong to that place. The product never asks for a location, so nothing depends on it. The addresses of the
rounds are no way around the label.

**A missed point is raised once.** When the time of a patrol is over, the worker writes one row in `org.patrol_misses` for each
point without a visit, together with one notice for the patrol, in one transaction. The point is the primary key, so a second
sweep or a second worker adds nothing. A visit after that is kept, and the miss stays. Unlike in cleaning, no patrol is made up
for: a walk at another hour does not show what happened at the first one.

**Incidents are records of their own.** `HandleIncidents` opens them, at the sites where a person holds it. It comes with the
new role security guard and with the organization administrator, and with no other role. A facility administrator does not have
it, and cannot give the role of the guard without having it. Lists, counts, files, notices, handovers and reports ask for the
right at each request. The database keeps the organizations apart, and the services keep the right. Incidents live in tables of
their own, so no query for work orders, requests or inspections can meet them, and there is no export of incidents. The log of
changes keeps no word of an incident.

**The review.** An incident is open, resolved or closed. The supervisor closes it or sends it back with a reason. A
supervisor holds `HandleIncidents` and `ManageWorkOrders` at the site, and neither recorded the incident nor answered it.

**The chain of notices.** The guards of the site hear of an incident at once. Without an answer the supervisors hear of it after
5, 15 or 60 minutes for a critical, high or medium one, and the administrators after twice that time. A low one stays with the
guards. A level without anybody goes to the administrators. The first answer ends the chain. A notice says that there is an
incident and nothing else, not even who recorded it, and it leads there only while the reader has the right. These notices
cannot be turned off.

**The handover.** The person who gives a shift chooses who takes it over. The receiver sees every incident of the site that is not
closed, and accepts exactly this list. When one came or was closed meanwhile, the server refuses and the page shows the new list.
Only the acceptance changes the holder, for all of them in one transaction, and the handover keeps which ones they were. A site
has one waiting handover. The giver or a supervisor can withdraw it, and until the acceptance nothing has changed hands.

**Visitors.** A visitor has a name, a host, a time of arrival and a time of leaving. There is no field for a document, a phone
number or a vehicle. The worker deletes the row 30 days after the arrival; `Security:VisitorRetentionDays` allows 1 to 365.
`ManageVisitors` opens the list. Deleting earlier needs `ManagePersonalData`. Clearing the data of a member takes them away as a
host and empties the notes of their handovers.

**The reports.** `/reports/patrols` counts points in time, late and missed, and leaves open ones out. `/reports/incidents`
shows how fast incidents were answered, and needs `HandleIncidents` as well as `ViewReports`.

## Alternatives Considered

### Alternative 1: An incident is a work order of a sensitive category
- **Pros**: States, files, comments, assignment and escalation exist already.
- **Cons**: A sensitive category hides the work from other teams, not from every planner and administrator of the site.
- **Why not**: The search, the exports, the counts and the notices of work orders would each need an exception, and one that is
  forgotten shows the content.

### Alternative 2: An engine of its own for patrols
- **Pros**: No row beside another one.
- **Cons**: Frequency, window, order and the sweep would exist a second time.
- **Why not**: The same reason as for cleaning (ADR-0053).

### Alternative 3: Prove the visit with the location of the phone
- **Pros**: Nothing has to be scanned.
- **Cons**: It is not exact inside buildings, and it follows a person through a whole shift.
- **Why not**: The visit has to be possible while the location is off, and the label is enough.

### Alternative 4: Move open incidents to the next guard without asking
- **Pros**: Nobody has to press a button at the end of a shift.
- **Cons**: Nobody has said that they know of them.
- **Why not**: The holder has to change visibly and with consent.

## Consequences

### Positive
- What was built for work orders cannot show an incident by accident.
- Whatever the rounds learn later, patrols have too.

### Negative
- The shared code of the rounds knows one more kind of round.
- States, files and escalation exist a second time in a small form.
- A guard who also takes work orders needs the role of a technician beside the new one.
- Texts inside an incident can name persons. Clearing the data of a member does not change them.

### Risks
- The database does not know the right to incidents. A new query over their tables has to ask for it, and a test covers each
  present way in.
- A label can be photographed and scanned somewhere else. A patrol asks for no second proof.
- Without a guard and without a supervisor at a site, every notice goes to the administrators.
- A receiver who does not open the page leaves the handover waiting. The incidents stay with the giver and stay visible.

## Amendment 2026-12-27: vendors and own roles

Vendors with an access (ADR-0063), own roles (ADR-0065) and translations (ADR-0070) came after this decision was written.

- **A person of a vendor sees nothing of security, in the database too.** Every table of this decision has the policy
  `not_for_vendors`. The programs, rounds and points of inspections have it as well, because a patrol keeps its route, its
  points and its times there. No page of a vendor reads them.
- **An own role can open incidents and visitors.** The list of an own role offers `HandleIncidents` and `ManageVisitors` like
  other permissions, to somebody who has them in the whole organization. So an administrator of a facility, who does not see
  incidents, cannot put them into an own role, and cannot give a role that has them. This rule replaces the one for the role
  of the guard alone. Taking such a role away needs the permission too.
- **Whoever opens incidents by an own role is told like a guard,** can take over a shift, and supervises with
  `ManageWorkOrders` beside it. An administrator of the organization still hears of an incident only at the last level.
- **An incident has no work order and no translation.** No work is made from it, and a translation names a request, work, a
  comment, a template or an instruction. So conversations, costs, purchases and rules have nothing of an incident to show, and
  its text does not reach a translation service.
