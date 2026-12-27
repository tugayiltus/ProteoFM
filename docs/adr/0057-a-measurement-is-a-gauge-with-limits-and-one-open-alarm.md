# ADR-0057: A measurement is a gauge with limits and at most one open alarm

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

People measure voltages, temperatures and pressures at assets and in rooms. A value outside its limits has to become work for the
team that is responsible, but only once for as long as it lasts, and not because of a reading that is a week old. The meters
(ADR-0050) already keep readings, ask for the next one and know rules by use. A device can be broken or its calibration can have
ended, and then its values prove nothing. Later, other systems will send readings too, and nothing of what a person or the meters
handled already may be handled again.

## Decision

- **A measurement is a gauge.** It is a meter of the kind Gauge with one row in `measurement_definitions`: the kind of value, the
  number of decimals, the measuring device and what happens with values of an invalid device. So there is one table of readings and
  one sweep that asks for the next one. A counter that only rises stays with the meters and their rules. The pages and paths of
  the meters do not show measurements, and the other way round.
- **It stands at an asset or at a location.** The location is a building, a floor or an area. The database allows exactly one.
- **The team that reads is the responsible team.** It gets the reading task and the corrective work.
- **Limits are data.** `measurement_limits` holds versions: a moment from which the version counts, an operator (above, at or
  above, below, at or below, outside), the limits, and whether a break makes work. A limit is outside only when it is passed: at
  "above 250", 250 is good and 251 is not. Versions are only added, and never for the past. A reading is judged by the version
  of the time at which it was observed, and a new version does not judge older readings again.
- **An alarm is an episode.** The first bad present reading opens it, the first good one ends it, and the next bad one opens
  another. A partial unique index allows one open alarm for each measurement, and all readings of one measurement wait for each
  other. The end of an alarm never touches its work: somebody still has to finish and accept it.
- **Only a present reading opens or ends an alarm.** A reading that is older than the present one goes into the history. So does
  one that was older than the reading interval when it came, also when it is the first: samples that arrive after a gap make no
  live alarm. The time that a planner takes for a decision does not count.
- **An invalid device leads to a review.** `IDeviceCheck` answers why a device was not valid at a time. The check that exists looks
  at the state of the device as an asset. The calibrations of measuring devices register a second one. Unless the measurement says
  otherwise, such a reading waits: it is no present value, answers no task and opens no alarm until a planner accepts it. The
  decision is a row of its own with a person and a reason. A planner who does not see the device, because it stands at another
  site, is not shown one, and a change by this person keeps it.
- **A message is handled once for its meter.** A reading can carry the name of its origin and the identifier there. The pair is
  unique for each meter, whichever path it came in by. The same message is answered with the stored reading, and one with another
  value or time is refused. The origin is what the sender says and proves nothing; an authenticated origin comes with the
  integration (card I2).
- **Corrective work uses what exists.** `CorrectiveWork` makes it, and its link to the reading task is a dependency between work
  orders, as for a finding (ADR-0045). So both pages show the other one, and everybody sees only the work that they may see.
  When the work that the reading names and the task that asked for it differ, the one with a sensitive category is the origin.
- **Nobody's alarm goes to the planners.** When the asset moved to another site, the team of the measurement cannot get the
  work. Then the work has no team, and the planners of the present site get a notification about it.

## Test plan

| Sentence | Test |
| --- | --- |
| 250 makes nothing, 251 one open alarm and one work for the team | `MeasurementAlarmTests.TheLimitItselfIsGoodAndOnePastItMakesOneAlarmAndOneWork` |
| The same value again multiplies nothing | `MeasurementAlarmTests.TheSameValueAgainMakesNothingMore` |
| Back to normal ends the alarm, not the work or its approval | `MeasurementAlarmTests.AGoodValueEndsTheAlarmAndTheWorkStillNeedsItsApproval` |
| A new break is a separate event | `MeasurementAlarmTests.ANewBreakIsAnotherAlarmWithItsOwnWork` |
| The same reading is not handled twice | `MeasurementSourceTests` |
| Limits are no constants of the product | `MeasurementAlarmTests.AReadingIsJudgedByTheLimitOfItsTime`, `MeasurementLimitTests` |
| An invalid device or an ended calibration leads to a review | `MeasurementReviewTests` |
| An old reading never moves a live alarm | `MeasurementAlarmTests.ALateReadingNeitherOpensNorEndsAnAlarm`, `MeasurementAlarmTests.AnOldSampleOpensNoAlarm` |
| A task and its corrective work are linked | `MeasurementSweepTests.TheTaskAndTheCorrectiveWorkShowEachOther` |

## Alternatives Considered

### Alternative 1: Tables of their own for the readings of measurements
- **Pros**: The meters stay as they are.
- **Cons**: Two histories, two sweeps, two sets of late-reading rules, and nothing that keeps one message out of both.
- **Why not**: The difference is the limit, not the reading.

### Alternative 2: A limit as a rule of the meters
- **Pros**: The rules by condition already make work once for each crossing.
- **Cons**: They have one threshold, change in place, have no version for a time in the past and no episode to show.
- **Why not**: A reading of last week has to be compared with the limit of last week, and people ask for the alarm, not for the work.

### Alternative 3: Refuse the reading of an invalid device
- **Pros**: No waiting readings.
- **Cons**: The value is lost, though it may be the only one of that day.
- **Why not**: A person can judge it later, and until then it does nothing.

## Consequences

### Positive
- One planner and one history serve meters and measurements.
- What an alarm was compared with can always be shown, because versions and readings never change.

### Negative
- A limit for a whole site has no place. Such a measurement needs a building.
- A wrong value cannot be corrected. A new reading replaces it as the present one, and the wrong one stays in the history.
- An alarm whose place or type of work is out of use makes no work, and nobody tries again.

### Risks
- The state of a device is its present one. A late reading of a device that broke yesterday waits too, though it was good then.
- An alarm of a measurement that is taken out of use stays open until it is in use again and read.
- The category of the work is the one of the reading task at that time. When it becomes sensitive later, the work follows only when
  somebody changes it.

## Amendment 2026-12-27

The controls (ADR-0055) are there, so `CalibrationCheck` is the second `IDeviceCheck`. A calibration ends with the due day of a
control of the type `Calibration` of the device, as a day at the site of the device. A reading of a later day waits with the reason
`CalibrationEnded`. A control that passed moves the due day, and a reading from the gap before that control still waits. A device
without such a control in use has no calibration that ends, and a failed one alone does not end it before its due day. A certificate
has no kind, so it says nothing here. The tests are `MeasurementReviewTests.AReadingAfterTheEndOfTheCalibrationWaits`,
`TheCalibrationHoldsUntilTheEndOfItsLastDayAtTheSite` and `OnlyACalibrationThatPassedEndsTheWaitingAndNotForReadingsBeforeIt`.
