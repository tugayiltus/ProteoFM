# ADR-0045: A finding has an owner, one corrective work and a second person who verifies it

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

ADR-0042 stores which items of an inspection failed, and nothing follows from it. A failed item needs somebody who owns it, a
date, a correction and a check by a person who did not do the correction. Two people who press at the same time, or a rule and
a person, must not make two pieces of work. Work itself can also need another team before it can go on, and today that
is only written into a comment.

## Decision

**What a finding is.** One failed item of an inspection, or something that a person writes down at a work order, an asset or a
place. It has a severity, a root cause, a responsible person, a due time, a correction and a preventive step. Its states are
`Open`, `InCorrection`, `AwaitingVerification`, `Closed` and `Reopened`. "Overdue" is computed and never stored: the due time
has passed and the correction is still owed. A finding that waits for its verification is therefore not overdue.

**Where it comes from.** The hand-in makes one finding for each failed item, in its own transaction. An index allows one for an
inspection and a question. An inspection with failed items can be handed in, and nothing about it changes later. A critical
question gives a critical finding, every other one a finding of medium severity. A planner can change the severity, but never
lower that of a critical question.

**Who.** There is no new permission. Planners of the facility see and lead every finding there. A technician sees and corrects
those that name them, sees those that they wrote down, and those of the inspections that they see. A technician writes down
findings in their facility. A requester sees nothing. `FindingReader.Visible` is the only place that decides this.

**Correction.** The planner names the person, the due time and the severity. The person hands over the correction with its root
cause and the preventive step, and each hand-over is a row that nobody can change. While the corrective work is still under
way, the correction cannot be handed over. Work that waits for its review is enough.

**One corrective work.** `create-order` makes one work order for a finding and gives the same one back to everybody who presses
later. The request locks the finding, and the reference in the finding is unique. The rule for automatic work is off until an
administrator turns it on, for every failure or only for critical questions. It runs inside the hand-in and uses the same
code, so the rule and the button make one together. Work that was cancelled stays the one of the finding. An organization
without an active work type gets no automatic work, because a hand-in must not fail for that.

**Verification.** Somebody with `ManageWorkOrders` in the facility decides `passed` or not, always with a reason. This is never the
responsible person, nor anybody who handed over a correction of this finding, nor anybody who worked on its corrective work.
Each decision is a row that nobody can change. A failed one reopens the finding, and so does `reopen` with a reason.
The earlier corrections and decisions stay.

**Conforming.** The stored result of an inspection never changes. `isConforming` is computed: it is true for a handed-in
inspection when every critical finding of it is closed and each failure of a critical question has a finding. An inspection
that failed a critical question before this version has no finding and stays not conforming.

**Dependent work.** From work under way, its technician or a planner opens other work for another team or person, with an own due
time and state. The link keeps the diagnosis and the reason. It says whether the main work needs it. The main work cannot be
delivered while one that it needs is not finished. Closed, cancelled and rejected work counts as finished. Present work of the
same facility can also be linked. The link has the dependent work as its key, so work has at most one main work. A lock for each
organization and a walk to the top refuse a circle. Opening one raises the version of the main work, so a second click with
the same version makes none. Costs do not exist yet. When they come, the sum of a main work goes over these links, and because
work has one main work, each amount enters it once.

**Reminders.** The worker reminds the responsible person one day before the due time, and at the due time that person and the
planners. It also follows the levels of the present escalation rules of the facility, which it copies when the due time is set.
Their percentages count from that moment to the due time, so a level below 100 comes before it. Each message has a key of the finding, its
step and the moment at which the due time was set, so the outbox takes it once. Before a message or mail is delivered, the
finding is read again. A message about a finding that owes no correction any more is dropped.

**Queues.** `GET findings` has `state` with `Open`, `Overdue`, `AwaitingVerification`, `Closed` and `ClosedInTime`.
`GET inspection-queues/{queue}` gives the open inspections that lack only a signature, or only a photo or file. Both take a
facility and a procedure, and both have pages. "In time" compares the last hand-over of the correction with the due time, because
the responsible person does not decide how long a verification takes. The inspection queues look at the 500 oldest open
inspections, since only the rules of the form can tell what is missing.

**Samples.** Work that belongs to the samples gets no automatic work and no dependent work, and sends no message (ADR-0039).

**Data.** `org.findings`, `org.finding_corrections` and `org.finding_verifications` (both only added to), `org.finding_rules` and
`org.work_order_dependencies`. The migration does not go back while a finding, a rule, a link or a message about a finding
exists, because the version before cannot read them.

**Routes**, below `/api/v1/orgs/{tenant}`: `GET` and `POST findings`, `GET findings/{id}`, `GET findings/{id}/history`,
`POST findings/{id}/assign`, `/correct`, `/create-order`, `/verify` and `/reopen`, `GET` and `PUT finding-rule`,
`GET inspection-queues/{queue}`, `GET` and `POST work-orders/{id}/dependents` and `POST work-orders/{id}/dependents/link`.

**What proves it.**

| Sentence | Test |
| --- | --- |
| An inspection is handed in with its findings | `FindingTests.AFailedAnswerBecomesAFinding` |
| A repeated hand-in makes no second finding | `FindingTests.ARepeatedHandInMakesNoSecondFinding` |
| A finding can be written at work, an asset or a place | `FindingTests.AFindingCanBeWrittenByHand` |
| Two attempts make one corrective work | `CorrectiveWorkTests.TwoPressesMakeOneWork` |
| The rule and the button make one together | `CorrectiveWorkTests.TheRuleAndTheButtonMakeOneWork` |
| The rule is off at first and can be limited to critical failures | `CorrectiveWorkTests.WithoutARuleNothingIsMade`, `CorrectiveWorkTests.TheRuleCanTakeCriticalFailuresOnly` |
| A technician does not verify an own correction | `FindingVerificationTests.WhoeverCorrectedCannotVerify` |
| Neither does the responsible person or whoever did the work | `FindingVerificationTests.WhoeverIsResponsibleCannotVerify`, `FindingVerificationTests.WhoeverDidTheWorkCannotVerify` |
| Corrective work that was returned keeps it from being closed | `CorrectiveWorkTests.ReturnedWorkKeepsTheFindingOpen` |
| A failed verification reopens it and keeps the record of before | `FindingVerificationTests.AFailedVerificationReopensItAndKeepsTheRecord` |
| A critical finding gives no conforming result until it is verified | `FindingVerificationTests.ACriticalFindingKeepsTheInspectionFromConforming` |
| The records of before cannot be changed | `FindingIsolationTests.TheRecordsOfBeforeStay` |
| An electrician opens work for a mechanic with the diagnosis | `DependentWorkTests.AnotherTeamGetsItsOwnWork` |
| A double click makes one dependent work | `DependentWorkTests.ADoubleClickMakesOne` |
| A circle is refused | `DependentWorkTests.ACircleIsRefused` |
| Work has one main work, so a sum counts it once | `DependentWorkTests.WorkHasOneMainWork` |
| Needed work keeps the main work from being delivered | `DependentWorkTests.NeededWorkComesFirst` |
| The responsible person is reminded and a superior hears of it | `FindingReminderTests.TheResponsiblePersonAndASuperiorHearOfIt` |
| The same reminder never goes twice | `FindingReminderTests.TheSameReminderGoesOnce` |
| A waiting reminder of a closed finding is dropped | `FindingReminderTests.AWaitingReminderOfAClosedFindingIsDropped` |
| Queues for open, overdue and closed in time | `FindingQueueTests.EachStateHasItsQueue` |
| Queues for a missing signature and missing evidence | `InspectionQueueTests.EachGapHasItsQueue` |
| An unsigned form does not close as conforming | `InspectionQueueTests.AnUnsignedFormIsNotConforming` |
| Another facility, a requester or an organization sees nothing | `FindingQueueTests.OthersSeeNothing`, `FindingIsolationTests` |

## Alternatives Considered

### Alternative 1: A finding is a work order of a special type
- **Pros**: State, person, due time and reminders exist already.
- **Cons**: Severity, root cause, the second person and the earlier decisions have no place in work, and closing the work would
  close the finding.
- **Why not**: The correction and the proof that it helped are two things, done by two people.

### Alternative 2: The worker makes findings and work after the hand-in
- **Pros**: The hand-in stays as short as it is.
- **Cons**: For some time a failed inspection has no finding, and a lost event loses it for good.
- **Why not**: One transaction needs no repair.

### Alternative 3: Change the stored result when a finding closes
- **Pros**: A list could filter by one column.
- **Cons**: What was handed in and signed would change later.
- **Why not**: ADR-0042 promises that nothing changes afterwards.

### Alternative 4: Many main works for one dependent work
- **Pros**: One repair could unblock two jobs.
- **Cons**: Its cost would enter two sums, and the walk against circles becomes a search through a net.
- **Why not**: Nobody asked for it, and the requirement counts a cost once.

## Consequences

### Positive
- Every failure has an owner and an end, and each end names the person who looked at it.
- However often somebody presses, a finding has one corrective work.

### Negative
- A small organization with one planner needs a second one, or another person has to correct.
- The hand-in does more work in its transaction.

### Risks
- A cancelled corrective work stays with its finding. The planner has to open it again or make other work by hand.
- An inspection beyond the 500 oldest open ones is missing in its queue until older ones are done.

## Amendment 2026-12-26

Work and its dependent work often belong to different teams, and not everybody may open both. Whoever may not open the
other work reads only its number, its state and its team: no link, no title, no person, no due time and neither the
diagnosis nor the reason. This holds in both directions, and also for the person who opened the dependent work. The server
leaves these fields out, so the page has nothing to hide
(`DependentWorkTests.WorkThatThePersonMayNotOpenShowsOnlyItsNumberStateAndTeam`).

A finding also says whether its reader may see the inspection it comes from. Only then does its page ask for the records of
that inspection.

A late finding keeps its due time while only the person or the severity changes. Any other due time in the past is refused.

## Amendment 2026-12-26: sensitive categories

A finding made from work of a sensitive category shows only to whoever may see that work, to its responsible person and to
the assignee of its corrective work. An administrator outside the teams of the category gets "not found". Lists, queues,
counts, the history, notifications and mail follow the same rule, because they all start from `WithoutForeignSensitive`
(`SensitiveFindingTests`, `FindingReminderTests.NobodyOutsideTheTeamsHearsOfAFindingOfSensitiveWork`).

A finding names its work and its corrective work like a tie names work: number, state and team, and the title and the
address only for whoever may open that work.

Corrective work and dependent work keep the category of the work they come from, also when it is out of use or not sensitive
yet. So they are hidden together with it, also when the category becomes sensitive later. Repeated work goes without a
category that is out of use, as before. It gets that category back at the moment when it becomes sensitive, together with
the corrective, dependent and repeated work that was made from it, on every level. `org.work_order_dependencies.is_opened` tells
work that was made for the main work from work that was only linked: linked work belongs to somebody else and stays visible
(`SensitiveFindingTests.WorkMadeEarlierIsHiddenWhenTheCategoryBecomesSensitive`).

Whoever is responsible for such a finding without being in one of the teams keeps the finding, but does not get the
corrective work. It goes to the team of the work it comes from.
