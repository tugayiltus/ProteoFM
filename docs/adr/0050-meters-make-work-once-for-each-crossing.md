# ADR-0050: A meter makes work once for each crossing, and a period of use follows from the finished work

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

People read hours, kilometres, cycles and temperatures. A limit, or an amount of use since the last maintenance, has to
make work exactly once, also when the same value is read again, when two people write at the same moment and when a
request is repeated. Readings can come late, can be wrong, and a counter can be replaced. The next period of use has to
begin with the value at which the maintenance was really finished, and only a maintenance may begin it. The plans of
ADR-0035 know days only. Commit 0441c15 adds the meters, commit f459ed0 their tables.

## Decision

- A meter belongs to one asset and has a unit and a kind that never change. A **counter** only rises, a **gauge** shows a
  value of the moment. The site of the meter is the present site of the asset.
- `org.meter_readings` is the history. A line is only added, and nobody has a right to change one. Every line has the time
  at which the meter was read and the time at which it was written down.
- The present value is the reading with the latest time of reading. A late reading takes its place in the history and
  changes neither the present value nor the next reading.
- A value of a counter has to fit between the readings before and after it. Another unit is refused, never converted.
- A planner corrects a value with a reason. The correction is a new line that takes the place of the wrong one, with its
  time. A line is corrected once, and then its correction can be corrected.
- A reset starts a new **epoch** of a counter with a start value and a reason. The use of all epochs is added up, so a new
  counter does not lose what the old one showed.
- A rule compares the present value: above, below or equal to a limit, or every N units of use. The limit itself is not
  above and not below. A rule by use is due when N units are reached.
- `org.meter_crossings` has one row for each time that a rule was met, with its work order. A unique index over the rule and
  the number of the period is the last guard against a second work order. Changes of one meter wait for each other.
- A crossing of a limit lasts until the present value is good again. Only then the next violation is a new crossing. Its
  work goes on, and nobody skips its acceptance. A rule that goes out of use and comes back makes no second work while its
  first one is open. Out of use it keeps its work type, category and team, because nobody checks them then.
- The period of use is not stored. It follows from the last closed work of the rule: the last reading that names this work,
  or the last one before the work was delivered. Work that is opened again takes its new period back with it, and no
  other kind of work can begin one.
- Maintenance that was cancelled or refused is not done. One interval is passed over, so the same value does not make the
  same work again.
- A planner names the counter at the last maintenance when a rule by use is made, and can name it again.
- When a reading is overdue, the worker makes one work order that asks for it, and no second one while that work goes on and
  no present reading came. Work that was cancelled, refused or closed without a present reading answered nothing. The worker
  looks once an hour, and then asks again. Finished work is not offered for a reading. `org.meter_reading_tasks` holds this work apart from the crossings, so it never begins a period of use.
- A meter has no site, so it needs no guard for the site of its asset. When the asset moves, its work stays in the old site,
  and the meter shows work only to people who may see that site and its category.
- Whoever sees an asset reads its meters and adds readings. Whoever plans work at its site makes meters and rules, corrects
  and resets.

## Test plan

| Sentence | Test |
| --- | --- |
| M6-T: 999, 1000, 1000, 1001 with a limit of 1000 hours make one work | `MeterRuleTests.ASeriesOverTheLimitMakesOneWork`, also with readings at the same moment and after a repeated request |
| M6-T: a late reading goes into the history and does not lower the counter | `MeterReadingTests.ALateReadingGoesIntoTheHistoryAndTheCounterStays` |
| M6-T: another unit is refused | `MeterReadingTests.AnotherUnitIsRefused` |
| A26-T: every 30,000 cycles, 29,999 makes nothing and 30,001 one maintenance | `MeterRuleTests.TheRangeOfUseMakesOneMaintenance` |
| A26-T: closed work that only takes a reading keeps the period | `MeterSweepTests.FinishedReadingWorkKeepsThePeriodOfUse` |
| A26: last maintenance reading, next target, what is left | `MeterRuleTests.TheNextPeriodBeginsWithTheValueAtTheRealCompletion`, `meters.test.tsx` |
| A26: without a present value a reading is asked for | `MeterSweepTests.AnOverdueReadingIsAskedForOnce`, `MeterSweepTests.WorkThatEndsWithoutAReadingIsNotOfferedAndAnotherOneAsksAgain` |
| U09: planned maintenance by calendar, use and condition | `MaintenanceSweepTests`, `MeterRuleTests`, `meters.spec.ts` |

## Alternatives Considered

### Alternative 1: Store the start of the period and move it when work is closed
- **Pros**: The next target is one column.
- **Cons**: Closing, returning and opening work again each need a step that knows meters, and a forgotten one leaves a wrong
  target that nobody sees.
- **Why not**: The finished work already says it. A value that is read from it cannot disagree with it.

### Alternative 2: Make work for every reading over the limit, and drop repeated ones
- **Pros**: No state of a crossing.
- **Cons**: What is repeated depends on time and on the state of older work, and two readings at one moment both pass.
- **Why not**: The database cannot guard it. A numbered period can be guarded by an index.

### Alternative 3: Rules by use as a new unit of the maintenance plans
- **Pros**: One list for all planned maintenance.
- **Cons**: The periods of a plan are days, and its preview, calendar, moves and conflicts all need a day in advance.
- **Why not**: The day of a use target is not known before it is reached.

## Consequences

### Positive
- The history shows every value that anybody wrote, with each correction and its reason.
- Opening work again or correcting a reading needs no repair of a stored target.

### Negative
- A late reading that breaks the order of the counter is refused, although the older reading may be the wrong one. A planner
  corrects that one first.
- A form names no seconds. A reset in the minute of the present reading takes the time of that reading.
- Use between the last reading before a reset and the reset itself is not counted.

### Risks
- The value at completion is as good as the readings. When nobody reads the meter during the maintenance, the last reading
  before it begins the period, and the next maintenance comes too early rather than too late.
- A late reading of a gauge that was over a limit makes no work, because it says nothing about now.
