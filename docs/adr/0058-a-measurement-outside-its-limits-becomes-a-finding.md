# ADR-0058: A measurement outside its limits becomes a finding

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

ADR-0046 lets a work type ask for a final measurement with limits. A value outside them is accepted, because it is still a
measurement, and one row in `threshold_follow_ups` keeps it. Nobody read this row, so nobody had to act. ADR-0045 already has
the way for something that is not as it should be: an owner, a due time, one corrective work and a second person who verifies.

## Decision

**One finding for each condition of the work.** The transaction that writes the row also makes the finding and ties both
together. The lock on the work order lets requests of the same moment through one after another. Unique indexes stand behind
it: one row for a work order and a condition, and one row for a finding.

**What it says.** The place and the asset are those of the work, and the severity is medium. The title is the name of the
condition, or the value with its unit when the condition has no name. The finding answers with the measurement as facts:
quantity, unit, limits, the first value outside and the last value after it. A note that the person wrote with the
measurement is not taken over.

**Everything else is ADR-0045.** Corrective work, waiver, reminders, verification and documents have no second way. The rule
of the organization counts here too: `EveryFailure` makes the corrective work at once, and `CriticalOnly` does not, because
the finding is of medium severity. Findings of sensitive work stay hidden outside of its teams, as before.

**A later value closes nothing.** A value inside the limits is written into the history of the finding, and the page shows
it. The state stays, because a second person must see why the value was wrong.

**Nobody verifies the own measurement.** Whoever recorded a value for this condition of the work, the first or a later one,
cannot verify the finding.

**In the database.** `threshold_follow_ups` gets `finding_id` and `facility_id`. The foreign keys to the finding and to the
work both hold the facility, so a finding of another site cannot be tied. A new row without a finding is refused. Rows from
before this decision keep no finding, and none is made for them afterwards.

## Alternatives Considered

### Alternative 1: Dependent work instead of a finding

- **Pros**: The work lands at once in the list of a team.
- **Cons**: Nobody decides whether work is needed, nobody verifies, and the value is only a text in a description.
- **Why not**: The finding makes the same work when the organization wants it, and keeps the reason.

### Alternative 2: A nightly job that turns rows into findings

- **Pros**: The hand-in of the measurement does less.
- **Cons**: A gap of up to one day, and a second way with its own errors and repeats.
- **Why not**: One more row in the same transaction costs little and cannot be forgotten.

### Alternative 3: Close the finding when a later value is inside the limits

- **Pros**: Fewer open findings.
- **Cons**: The person who measured would close it, and the cause stays unknown.
- **Why not**: It would go around the second person of ADR-0045.

## Consequences

### Positive

- An exceeded limit has an owner and shows up in the lists, reminders and records that people already use.
- The value and its limits are data, so the page can write them in five languages.

### Negative

- A wrongly typed value also makes a finding. Somebody must close it with a reason.
- Values from before this decision are not worked on.

### Risks

- The migration cannot be taken back while a finding from a measurement exists. The way back stops with a reason and changes
  nothing.
