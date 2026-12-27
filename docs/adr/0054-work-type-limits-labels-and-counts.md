# ADR-0054: Limits by work type, the labels of work and how groups are counted

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Roles say what a member may do and in which facility. Some organizations also split the work by its kind: an electrician does
not see safety incidents, and a planner of maintenance does not see service requests. Such a limit has to hold in every place
that shows work, because a number in a counter or a title in a file tells as much as the list does.

The same card brings 15 labels for the kind of work and 7 for its source, several groups in which one piece of work can stand,
personal view settings, and a step that hands late work to somebody else.

## Decision

**Limits.** `org.work_type_grants` holds pairs of a membership and a work type. A member without a row is not limited, so
nothing changes for present members. With rows, the member keeps the rights of the roles, for these types only. The limit never
gives a right. It holds for administrators too, but not for the management of members, so nobody locks an organization out.
Requests that a person made in the portal stay visible to that person.

**One rule.** `WorkTypeLimits` has the rule in two directions: which work a person may see, and which members may do a type.
`WorkOrderReader.Visible`, on which lists, search, counters, files, PDF, reports and exports stand, applies the first one.
`WorkOrderAccess` and `AssignmentRules` apply the second one. Code that reads work elsewhere uses the same two methods.

**Labels.** The 15 kinds are system work types with a fixed key. Seven are new: `project_task`, `order_task`, `general`,
`downtime`, `condition_monitoring`, `safety_incident` and `periodic`. The states of work stay as they are. The source is
derived and not stored: work with a template comes from a template, and the corrective work of a finding comes from an event.
Alarms, stock thresholds and the three kinds of analysis have a name and are closed: a filter for them is refused until their
module exists.

**Counts.** A figure is one query over distinct rows, never a sum of groups. The list takes the same filter as the figure, so a
card opens exactly what it counted. Groups may overlap, and no total is made of them.

**Handover.** A level of an escalation rule can name a team or a person of the facility. The clock of the promise is the start
event, the share of the promised time is the elapsed time, and handing the work in is the condition that ends it. When a level
is due, the worker holds the row, reads state, role, team and limit again, and then hands over or only notifies.

**View settings.** Date format and first day of the week belong to a person in an organization. They change only what the
browser draws. Due times and periods of a facility stay on the server and in its time zone. A target without data has the state
"no data", which is neither reached nor missed.

## Alternatives Considered

### Alternative 1: Row-level security for the limit
- **Pros**: No query can forget it.
- **Cons**: The database does not know the reason for a read. People could not read their own requests any more, and inner checks
  such as the circle of dependent work would miss rows.
- **Why not**: The tenant stays the border of the database. Limits inside an organization stay in the application, like roles.

### Alternative 2: A list of types on each role assignment
- **Pros**: Limits could differ from facility to facility.
- **Cons**: Several roles make the result hard to predict, and every role check needs the type.
- **Why not**: One list per person is what the card asks for, and an administrator can read it at a glance.

### Alternative 3: Store the source of work
- **Pros**: A simple filter.
- **Cons**: A second truth next to the template and the finding, and old work would have none.
- **Why not**: Both open sources can be read from present columns.

## Consequences

### Positive
- One change of a limit reaches lists, counters, files, documents and exports in the same moment.
- Present members, states and links stay as they are.

### Negative
- Each query of work has one more condition.
- Work whose assigned person was limited later needs a planner, who sees that the person can no longer do it.

### Risks
- New code can read work without the rule. `WorkTypeGrantTests` walks through the present readers; a new one needs a line there.
- The names of maintenance plans and procedures are settings and are not limited.

## Amendment 2026-12-27

Nobody changes their own limit, also no administrator. The server refuses it with `work_type_grant.own_limit`, and the page
shows the own limit without a way to change it. Before, an administrator with a limit could lift it alone, so it held only as
long as that person wanted.

The consequence: another person who manages all members has to change it. An organization with one administrator cannot limit
that person. When the only other administrator leaves, a new one has to be appointed before the limit of the first can change.
The management of members is not limited, so that stays possible.

"The last seven days" are those of each site, because the date is not the same everywhere. No first day in an address can say
that, so the figure has its own measure, `CompletedLastSevenDays`, like `DueToday`. The card opens the list with this measure.

Approvers and notices follow the limit. A request has the type `service_request` until it is approved, so only people who may
see that type are asked to approve it, and routing rules refuse others. A notice for planners goes first to those who may see
the work, then to the managers and then to anybody else who may see it, so that hidden work is neither forgotten nor
hinted at. The responsible person of a finding always hears of it.

The schedule, calls, visits, meters, downtimes, planned maintenance, last controls and cleaning rounds follow the limit too.
A booking of hidden work is busy time without a name. It outlasts a new limit, like the assignment, but nobody arrives at
work of a type that they may not see any more. A visit that already runs can be finished by its technician.
`WorkTypeFieldTests` walks through the schedule, the calls and the visits; the others have a test beside their own.

Measurements, held batches, results and their links follow it as well. An alarm belongs to its measurement, so it stays visible
without the name of its hidden work. A held batch stays visible to whoever sees its inspection, also without that name, and
nobody confirms the isolation through work that they may not see any more. A link that somebody made for a person outside keeps
working when the limit of its author changes, because the limit belongs to the author and not to the result. It ends when it
expires or is withdrawn.
