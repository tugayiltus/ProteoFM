# ADR-0046: Check field rules on the server

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

An organization wants to say, for each type of work, what has to be true before work is created, started, passed a step
or handed in: who may do it, where the person stands, and which evidence is there. The category of a request already asks
for a photo, a closure code and a least time (ADR-0036 and the evidence check). It says nothing about the start, the
place or the person.

Two facts limit what the product can promise. A browser cannot prove that a picture comes from the camera, and it cannot
prove a position. A rule that reads as proof would be wrong. Positions are also personal data, and this card must not
begin the tracking of people that is planned for later.

## Decision

**Rule sets with versions.** Each type of work has at most one rule set. Whoever manages the lists of the organization
writes its draft and publishes it. A published version never changes. Work keeps the version that was the newest when it
was created, as it keeps the version of its procedure (ADR-0040). Another type before the first start brings the newest
version of the new type. No version, or a version without conditions, leaves everything as it is.

**Four stages, one gate.** A condition belongs to one stage: `Create`, `Start`, `Step` or `HandIn`. `FieldRuleGate` is the
only place that decides. The services call it once at each of the four points. A step is a change in an inspection of the
work. The first condition that is missing gives the code of the refusal, and the answer names all of them.

**What a condition is.** Allowed teams and departments, one named person, a place, a live picture, a piece of evidence, a
document that was read, a video that was watched, a sound recording, the signature of the reporting person, a final
measurement, a note about the solution. Before the work exists there is nothing to attach a file to, so `Create` takes
only persons, places and declarations. A declaration says that somebody declares something, not that it happened.

**Statements stay statements.** A live picture counts only when the client says that it opened the camera for it. The
record says `NotProven`. A picture that was picked from a gallery and a refused permission are refused and leave no record.
A signature is a picture and not a qualified electronic signature. It is no evidence of the work: it fulfills neither a
condition for a file nor the photo of a category, and one file never proves two kinds of conditions.

**The place is computed on the server.** Managers enter the center of a facility or an asset. The server computes the
distance on a sphere. The result is `Inside` when the whole circle of accuracy is within the radius, `Outside` when
nothing of it is, and `Uncertain` otherwise. Uncertain means to measure again, or that a planner who did not measure
decides with a reason. An accuracy worse than 100 km says nothing about the place, so the result is `Uncertain` and not an
error. A result counts for 15 minutes, for a step for the whole round of work, and only for the asset or the facility it was
measured against. The check stores that id, so another asset asks for a new measurement.

**Little about positions is stored.** Coordinates are never stored. The server keeps the distance, the accuracy and the
time of the measurement, for the number of days that the condition names (1 to 365). Then the worker empties them. Clearing
the personal data of a person empties them at once. The outcome stays. The server takes a position only while a condition
of the present stage asks for one. This is no tracking of people.

**An exception is a decision of its own.** A planner of the facility can release one condition of one work order, with a
reason. It stands in the history. Nobody can release a condition for themselves. There is no exception before the work
exists.

**Nobody takes the rules off their own work.** Another type of work brings other rules. The person who has the work cannot
change its type while its present version has conditions (`field_rule.own_exception`). Every other change of the version is
in the audit log with the old and the new version. A planner who first takes the work away from themselves can change the
type afterwards. That stays possible, because planners must be able to correct work, and both steps are visible in the
history.

**A measurement needs its unit.** Pressure, temperature and pH each have their units. The person confirms the unit of the
rule. Another unit is refused and not converted. A value outside the limits is still a measurement, so the work can go on;
it makes one row in `threshold_follow_ups`, once for each condition of the work.

**A conflict stops publishing.** A category that asks for any photo contradicts a type that takes only live pictures at the
hand-in, because the same delivery would have two standards for one photo. Publishing is refused and names the condition
and the category. `FieldRuleConflicts` is the one place for such checks.

## Alternatives Considered

### Alternative 1: More switches at the category

- **Pros**: no new tables.
- **Cons**: the category is empty for most planned work, has no versions, and a change would hit work that has begun.
- **Why not**: work has to keep the rules it was created with.

### Alternative 2: Conditions as fields of a procedure

- **Pros**: the builder and its versions are there already.
- **Cons**: a procedure begins after the start and is filled voluntarily, so it cannot decide about creation or the start.
- **Why not**: two of the four stages are out of its reach.

### Alternative 3: Store the coordinates

- **Pros**: a changed center could be checked again.
- **Cons**: a list of places where a person was, kept for work that is long done.
- **Why not**: the decision needs the distance only.

## Consequences

### Positive

- One gate decides, and its rules are plain functions with unit tests.
- Organizations without rules notice nothing.

### Negative

- A stage with many conditions needs several requests before the work can go on.
- Every site and asset that a rule measures against needs a center first. Without one the condition cannot be met.

### Risks

- A person can still send a false position or a false statement about the camera. The interface has to say so.
- A category that asks for a photo from a later day on is not compared with rules that are published already.

## Amendment 2026-12-26

- Published rules are compared with the lists again whenever an administrator opens the rules or the request categories
  (`GET /field-rules/conflicts`). A category that asks for a photo from a later day on, and a team or a person that is
  not active any more, are named there. Nothing is changed by itself: work keeps its version.
- The outcome of a place is shown to the assigned person and to planners only. Everybody else reads that a check of the
  place is missing.
- The position of a person who creates work is no part of the fingerprint of the request. A second try measures again and
  finds the work of the first one.
- Evidence is a picture or a document. A sound recording has a condition of its own.

## Amendment 2026-12-27

- A value outside the limits also makes a finding, in the transaction that writes the row in `threshold_follow_ups`. ADR-0058
  describes it.
