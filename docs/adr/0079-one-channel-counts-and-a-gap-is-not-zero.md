# ADR-0079: One channel of a meter counts, and a gap in its values is never a use of zero

**Date**: 2026-12-31
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Sensors and gateways send values all the time. A connection breaks and comes back, and then it sends the same values again. A
value can be doubtful. The same dial can reach the product in two ways. Meters, their use, the work after a crossing and the
alarms of measurements exist already (ADR-0050, ADR-0057), and so do connections with a key and sites (ADR-0076). A second kind
of meter or of alarm would give two answers to one question.

## Decision

**A channel feeds a meter that exists.** It has a quantity, a unit and the chosen source: the machine itself, a gateway or a
reading by hand. The asset and the site come from the meter. Units are converted only inside one quantity.

**A sample is there once.** Channel and time are its key. The same value again counts once, also in another batch. Another value
for the same time is told as a conflict and changes nothing. Each sample of a batch has its own answer, so one wrong sample does
not keep the good ones out. A bad sample is kept and shown, and never counts.

**One channel of a meter counts.** The others serve a comparison. Each choice is a new row with the person, the time and the
reason. A use is never calculated from the value of one channel to the value of another one.

**The time between two values has an owner.** A use between two values belongs to the parts of time that it lies in, by their
length. When the time is longer than one and a half times the expected interval, it is a gap. The use over a gap is known as a
sum and unknown as a course. So the answer tells it on its own, next to the length of the gap, and never puts it into an hour.
Without any value the use is empty and not zero.

**A lower value of a counter waits for a person.** It counts for nothing until a planner enters the reset as for every meter.
The value is compared with the highest earlier one since the last reset, however long ago that was. So one day alone gives the
same use as the same day among others.

**Warnings stay where they are.** The channel that counts writes readings into the meter: at most one an hour, and one at once
when the answer of a rule or a limit changes. The settlement of the meter then makes the work or the alarm, once for each
crossing. A sample that arrives late stands in the trend and makes neither. Of a gauge only the newest good or uncertain sample
of the channel is judged, because an older state is over. It may be as old as the expected interval of the channel, or one hour
when that is longer. For a measurement it is at most one hour old, whatever the expected interval is: an alarm tells what is true
now.

**Values only come in.** No route, no field and no outgoing call can reach a machine through a channel. The two checks answer
what would be stored and store nothing.

**PostgreSQL keeps everything.** Samples stay for 90 days. Then the worker turns each day of a channel into sums of a quarter of
an hour and deletes the samples in the same transaction. The sums stay for five years. Both times are settings.

## Alternatives Considered

### Alternative 1: Store each sample as a reading of the meter
- **Pros**: no new table for values.
- **Cons**: a reading carries history, corrections and work. Millions of them make every meter slow, and a doubtful value has no
  place there.
- **Why not**: the meter needs only the values that change an answer.

### Alternative 2: A store for time series, as a service or as an extension of the database
- **Pros**: made for very many values, with sums that keep themselves.
- **Cons**: one more part to install, back up and secure in every installation, and its own rules for the rows of organizations.
- **Why not**: the key by channel and time and the sums carry the expected number of sensors.

### Alternative 3: Add up all channels of a meter
- **Pros**: nobody has to choose.
- **Cons**: the same physical reading counts twice.
- **Why not**: whether two sources measure the same thing is known only to a person.

### Alternative 4: Fill a gap with a straight line
- **Pros**: a chart without holes.
- **Cons**: hours show a use that nobody measured.
- **Why not**: a figure that looks measured is worse than one that is missing.

## Consequences

### Positive
- A connection can send everything again after a break. Nothing counts twice.
- Each answer says how much of its time is known.

### Negative
- Two channels of one meter have to show the same level of the counter. Another level needs a reset.
- A reset that is entered later for a time that is summed already does not change these sums.
- After 90 days a single sample cannot be read any more.
- A sample from the future is refused, also when the clock of the gateway is only a second ahead. It becomes a reading of the
  meter, and the database keeps no reading that was observed after it was recorded. The gateway sends it again, or its clock is
  corrected.
- A state of a measurement that was over before its samples came makes no alarm. It is seen in the trend only.
- Each use of a counter looks at all its samples since the last reset, also at those before the chosen days.

### Risks
- A wrong expected interval hides gaps or shows too many. It can be changed, and the trend follows at once while the samples are
  there.
- A meter whose use another meter counts too has to be marked as a submeter. Without the mark the sum of the site is too high.

## References
- ADR-0050 (meters), ADR-0057 (measurements), ADR-0076 (connections of outside systems).
