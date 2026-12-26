# ADR-0044: Rounds are made from a program, and what they produced is their history

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

ADR-0042 lets a person fill a procedure for work or on its own. A facility also walks the same way again and again: the same
places, in the same order, every morning. Nobody makes these inspections by hand, a missed morning has to be visible, and the
people who are responsible for a facility want to see week by week how it went. Maintenance plans already have rules for
repeats, seasons, days that are left out and time zones (ADR-0035).

## Decision

**A program and its rounds.** A program belongs to a facility. It has a name, one to a hundred checkpoints in an order, a
repeat, a time window, and it is active or not. It can name a team of the facility, so that the history can be read by team. A
checkpoint names a location or an asset, a procedure with a published version, the technician who is responsible, and a hint.
A round is what a program produces for one period. It copies the team, the checkpoints and the newest version of each
procedure at the moment it is made, so a later change of the program does not change it. Samples of a trial cannot be part of
a program (ADR-0039). Whoever has `ManageWorkOrders` in the facility keeps its programs. A technician who is responsible
for one of the checkpoints can read it. There is no new permission.

**Dates.** The periods come from `MaintenanceSchedule`, and `RepeatTerms` checks them for maintenance plans and programs. There
is no second calculation. The window is at most as long as the shortest distance between two periods, so that two periods do not
wait at the same time, apart from the hour of the change to summer time. A new, changed or reactivated program passes over all earlier periods. A period that was already due when
the program changed is made first, with what the program said until then.

**Making rounds.** `next_at` tells the worker when to look, as with maintenance plans. It holds the program, makes one round for
each period since the last one, and moves `last_on`. A unique index on the program and the period keeps a period from being made twice. After a standstill
every period gets its round, but only one whose window is still open can be done. The others are missed from the start, so
nobody finds a pile of old rounds to do. A program whose facility is out of use becomes inactive.

**By hand.** A planner, or a technician who is responsible for one of the checkpoints, can start a round at any time, also of an
inactive program. It begins at once, has the same window, and does not count as a period.

**States are computed.** Only the begin and the end are stored. A round that nobody has begun when its window ends is missed and
can no longer be begun. One that was begun stays open, is late after its window, and can still be finished.

**The order.** The next checkpoint is the first one that is not settled. Only that one can be opened, by its responsible person.
This makes an inspection of ADR-0042 with the version of the round, and the first one begins the round. A checkpoint is settled when its
inspection is handed in, when it is not applicable, or when it was left out. The last two need a reason, which is kept with the
person and the time. The responsible person or a planner decides that. An open inspection of the checkpoint is then
cancelled with the same reason. When a planner cancels an inspection, its checkpoint is open again. The round is finished with
its last checkpoint.

**The score of a round.** It is the mean of the scores of its checkpoints. A checkpoint that is not applicable, and one whose
procedure gives no score, leaves the divisor. One that was left out stays in the divisor with no points, when an empty form of
its procedure would have a score. Otherwise nobody would have to visit the bad places. With a divisor of zero there is no score.
A round is nonconforming as soon as one of its inspections is.

**The weekly history.** `GET /reports/inspections/weekly` counts by facility, team or program, from Monday to Sunday in the time
zone of the facility, for at most 53 weeks. The database counts. The application only gives it the first moment of each week, so
that the change to summer time has one rule. `ViewReports` decides which facilities count. A round and its checkpoints
belong to the week in which the round began to be due. Other inspections belong to the week of their due time, or of their creation
when they have none. A checkpoint that is not applicable was not planned. One that was left out, and every one of a missed
round, was missed. Late means finished after the time, or still open
after it and not missed. Cancelled inspections and samples do
not count.

**Personal data.** The rule of ADR-0025 stays, as in ADR-0042. A round names persons by their account or membership only:
`assignee_id`, `created_by` and `outcome_by`. Two texts are free: `hint` and `outcome_reason`. A clearing does not touch them.
A round stores no signature and no position. Its inspections hold them, and ADR-0042 lists the places.

**Database.** The worker reads programs, makes rounds and moves the clock of a program, and changes nothing else. A finished
round and a settled checkpoint cannot be changed with the rights of the application. The way back stops while there is a program
or a round.

**Routes.** `/inspection-programs` (list, create, read, change), `POST /inspection-programs/{id}/rounds`, `/inspection-rounds`
(list, read), `POST /inspection-rounds/{id}/checkpoints/{checkpoint}/open` and `.../settle`, and the weekly history.

### What proves it

| Sentence | Test |
| --- | --- |
| Three checkpoints, two valid and one not applicable: the divisor is two | `InspectionRoundTests.ACheckpointThatDoesNotApplyLeavesTheDivisor` |
| A divisor of zero gives no score | `InspectionRoundTests.ARoundWithoutACountedCheckpointHasNoScore` |
| One that is left out needs a reason and counts with no points | `InspectionRoundTests.ACheckpointThatIsLeftOutKeepsItsReasonAndCounts` |
| The next checkpoint is offered in order | `InspectionRoundTests.OnlyTheNextCheckpointOpens` |
| A critical failure makes the round nonconforming whatever its score is | `InspectionRoundTests.ACriticalFailureMakesTheRoundNonconforming` |
| The version is the newest one at the making of the round | `InspectionRoundTests.ARoundKeepsTheVersionOfItsMaking` |
| A person starts a round by hand | `InspectionRoundTests.APersonStartsARoundByHand` |
| The worker makes a period once, also when it runs twice | `InspectionRoundSweepTests.APeriodIsMadeOnce` |
| Missed periods are shown as missed and not made up | `InspectionRoundSweepTests.AfterAStandstillEarlierPeriodsAreMissed` |
| A round that nobody began is missed, and cannot be begun | `InspectionRoundSweepTests.ARoundThatNobodyBeganIsMissed` |
| A program follows the rules of the maintenance plans | `InspectionProgramTests.ThePeriodsAreThoseOfAMaintenanceSchedule` |
| What a program refuses | `InspectionProgramTests.AProgramRefusesWhatItCannotUse` |
| The history counts by facility, team and program | `InspectionHistoryTests.AWeekCountsByFacilityTeamAndProgram` |
| Weeks follow the time zone of the facility | `InspectionHistoryTests.AWeekBeginsOnMondayInTheZoneOfTheFacility` |
| At most 53 weeks, and only with the right to see them | `InspectionHistoryTests.AHistoryIsLimitedToWeeksAndRights` |
| The database keeps the rules without the application | `InspectionRoundIsolationTests` |

## Alternatives Considered

### Alternative 1: Let a maintenance plan make inspections
- **Pros**: No new table for programs.
- **Cons**: A plan belongs to one asset and makes work with a number, a category and a target. A round has many places and no work.
- **Why not**: Every rule of the plans would need an exception for rounds.

### Alternative 2: Store a state for missed rounds
- **Pros**: A query needs no time.
- **Cons**: Something has to write it at the right moment, and until then the list is wrong.
- **Why not**: "Late" is computed for inspections and work already, and "missed" follows from the same two times.

### Alternative 3: Open all inspections when the round is made
- **Pros**: A round is only a group of inspections.
- **Cons**: The order would be a hint only, and a missed round would leave open inspections behind.
- **Why not**: The order is the reason for a round.

## Consequences

### Positive
- Repeats have one set of rules. The next kind of repeat has to add none.
- What was planned and not done is visible without a job that marks it.

### Negative
- A round cannot be given to another person. A planner leaves the checkpoint out, or a new round is started after a change of the program.
- Nobody is told that a round waits. The lists show it.

### Risks
- After a long standstill the worker writes many missed rounds at once. A repeat is never shorter than a day, so a year gives at most 366 for each program.
