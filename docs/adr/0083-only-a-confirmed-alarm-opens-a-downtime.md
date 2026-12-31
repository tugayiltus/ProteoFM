# ADR-0083: Only a code that a planner confirmed opens a downtime, and its end approves no work

**Date**: 2026-12-31
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Machines tell a controller or a gateway when something is wrong. The same alarm comes again and again, messages arrive twice or
in the wrong order, and each maker has codes of its own. Downtimes with their history exist already (ADR-0051), and so do work
that a rule makes, connections with a key and sites (ADR-0076) and channels of values (ADR-0079). A wrong downtime spoils the
figures of reliability, and work that nobody needs costs the trust of the technicians.

## Decision

**A message is an event, not a value.** It names the machine, the code, the kind, whether it began or ended, the time of the
machine and an id. A connection needs a right of its own for it, and reaches only machines of its system whose asset stands in
one of its sites. The id counts once for each system. The same id with other content is told as a conflict and changes nothing.

**A person says what a code means.** The table of codes belongs to a system and is valid at every site, so a planner of the whole
organization keeps it. A code that nobody knows is kept, stands in the table without a meaning and opens nothing.

**Only a marked code is a downtime.** The planner marks it and names the type and the priority of the work. What the machine
calls the event does not matter. Such an alarm records a downtime of the asset and makes one follow-up work. Silence and a gap
in the values of a channel are never a downtime, and nothing looks for them.

**The same alarm is open once.** The database refuses a second open one, and the messages of an organization wait for each other.
Several alarms of one asset share one downtime and one work. When the same alarm starts again, it uses the work of the time
before as long as nobody finished it. Work that waits for its review counts as finished, like completed, cancelled and rejected
work. When the work of a downtime is finished and another alarm starts in it, this alarm gets new work. The downtime keeps the
work that it named first, and the new one stands at the alarm.

**The end of the last alarm ends the downtime, and nothing else.** The work stays as it is. Only people complete, approve and
close work.

**People come first.** A downtime that a person recorded or corrected is never changed by a machine. An alarm that comes in that
time belongs to it and gets work when the downtime has none that is unfinished.

**What does not fit waits for a person.** An end without a start or not after its start, an older message after a newer one, a
marked alarm inside a downtime that is over, and a marked alarm of an asset out of use change nothing. No alarm stays open for
them, so their end changes nothing either, and a later start is judged anew. A start that is not later than the last end of the
same alarm is an older message too, also when a person gave that end. All of them stand in a list with the reason until a planner
writes a note.

**Messages only come in.** No route, no answer and no outgoing call can steer a machine.

## Alternatives Considered

### Alternative 1: Every fault opens a downtime
- **Pros**: nobody has to keep a table.
- **Cons**: a warning light becomes a downtime, and the figures of reliability lose their meaning.
- **Why not**: only the organization knows which code stops its machine.

### Alternative 2: Order the messages by their arrival
- **Pros**: simple, and nothing waits for a person.
- **Cons**: after a break an old end closes a downtime that goes on.
- **Why not**: the time of the machine is the only one that says what happened first.

### Alternative 3: The end signal completes the work
- **Pros**: no open work is left behind.
- **Cons**: a machine that runs again is not a machine that somebody repaired and checked.
- **Why not**: the approval of work belongs to people.

### Alternative 4: A missing signal counts as a downtime
- **Pros**: a machine without power is noticed.
- **Cons**: a broken cable or a restart of the gateway looks the same.
- **Why not**: nothing uncertain is applied by itself (ADR-0076). A silent channel is shown as silent.

## Consequences

### Positive
- A connection can send everything again after a break. Nothing opens twice.
- Each downtime tells whether a person or which machine recorded it.

### Negative
- A code has to be marked before it helps. An alarm that was open before the mark opens nothing until it starts again.
- The follow-up work arrives without a team or a person, so somebody has to assign it.
- Messages of machines are kept without an end date.

### Risks
- A machine with a wrong clock sends messages from the future, which are refused, or old ones, which go to review.
- An end that never comes keeps an alarm open. A planner ends it with a reason, and the downtime on its own.

## References
- ADR-0051 (downtimes), ADR-0076 (connections of outside systems), ADR-0079 (channels).
