# ADR-0087: A sensor belongs to a machine for a time, and a pilot is measured on a later part of the history

**Date**: 2026-12-31
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Channels bring the values of machines (ADR-0079), and the health of an asset is explained by a comparison with its own past
(ADR-0084). Two questions stayed open. A sensor can move to another machine, and its old values must not move with it. And nobody
knows whether the values of a sensor announce a failure at all, or whether a fixed limit does it as well. Most machines have few
failures, so a figure without its conditions would promise too much.

## Decision

**A channel is one sensor at one machine for a time.** It has a start and an end. A move is the removal of the old channel and a new
channel with the same key. The database refuses two channels of one sensor whose times overlap. A sample belongs to the channel that
was at its machine at the time of the sample, also when it comes late, and it never moves.

**Off stays off.** The moment in which a person turns a channel off is kept, and a removal does not change it. The channel takes no
value from the earlier of the two times on. A channel that was off before this moment was kept counts as off for all times when its
sensor is removed. A time in which the channel was off is no gap, but a sum over it is not complete. Turning the channel on again
clears the moment.

**A break of the connection is an event of its own.** It opens when no value has come for one and a half times the expected interval
and ends with the next value. It opens no downtime, and the counter goes on where it was. A machine stands still only by its own
signal or by a report of a person.

**A pilot is a run that a person starts** for one machine, one channel and one period of whole days in UTC, at most 730. It stores its
inputs, the version of its method and its result, and nothing changes them later. The same run with the same inputs is refused.

**`day_before_failure_against_normal_days`, version 1**, is plain statistics:

- A failure is an unplanned downtime of the machine itself. The time from its start until its end, and until the delivery of its
  repair, is not normal time. No value from the start of a failure on enters the window of that failure.
- The first two thirds of the period are for learning and the last third is for the test. The learning part ends before the test
  part begins.
- The mean of the 24 hours before each failure is compared with the means of normal days of 24 hours. A window needs 12 hours with
  values. The warning line lies in the middle between both means. The means have to be four deviations apart, and a deviation counts
  as at least 1 % of the normal mean. Otherwise there is no model, only the reason.
- A warning counts for 7 days. A failure in this time is found, a warning without one is a false alarm, and one near the end of the
  period stays undecided. A failure without enough values before it counts as unseen, not as missed.

**Least amounts.** Three failures in the learning part, two in the test part, 14 normal days, and values for 50 % of the hours. Below
one of them the result has no figure and no similarity, only what was found and what is needed.

**The fixed limit is judged alone**, on the same test part with the same rules. Its alarm is never a success of the model.

**The result** has the false alarms with their number per 30 days, the missed failures, the shortest and the median time from a
warning to its failure, the coverage in percent, the amounts used and the longest gaps of the signal.

**No remaining life is calculated.** The rule of ADR-0084 offers another interval after enough failures, and it stays the only way
from an observation to a plan. A run changes no plan, no work and no limit.

**A run shows only what its reader may know.** A person whose rights cover some types of work only counts no end of a repair, and the
answer says so. A run keeps the ids of the work whose end it used, and only a person who may see each of these works sees the run,
also when a machine came from another site. Work that is gone or has become sensitive since hides it. The ids belong to what makes a
run the same, so the refusal of a second run never tells of a hidden one. Sensitive work is neither counted nor hinted at.

## Alternatives Considered

### Alternative 1: A learned model in a library or a service of its own
- **Pros**: finds patterns over several sensors.
- **Cons**: a new dependency, and a result that nobody can calculate again by hand.
- **Why not**: a machine has a few failures. The pilot has to show first that the signal says anything.

### Alternative 2: Learn and test on the same period
- **Pros**: needs half of the history.
- **Cons**: the method would be praised for what it has already seen.
- **Why not**: the figures would be better than anything that happens later.

### Alternative 3: Learn from similar machines
- **Pros**: more failures.
- **Cons**: load, age and place differ, and the values of another site could show through.
- **Why not**: the card asks for the history of the same machine.

### Alternative 4: Move the channel to the other machine
- **Pros**: one row for one sensor.
- **Cons**: the old values would belong to the new machine at once.
- **Why not**: a history that changes its machine is wrong.

## Consequences

### Positive
- Each figure can be calculated again from the stored inputs.
- A person sees whether a plain limit does the same work.

### Negative
- Most machines have too few failures at first, and the answer is only what is missing.
- A run stores its hours, so a long period takes room.
- Repairs without a downtime and downtimes of parts do not count as failures.

### Risks
- One moment is kept for a channel that is off. After it is turned on again, the time in which it was off looks like a gap, and a
  late value from that time is taken.
- Two failures in a test part are little. The amounts stand next to the figures, so a person can judge them.
- A stop that nobody recorded makes a true warning look like a false alarm.

## References
- ADR-0051 (downtimes), ADR-0079 (channels), ADR-0084 (risks and intervals).
