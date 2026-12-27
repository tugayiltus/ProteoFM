# ADR-0051: A downtime counts once, and only inside its range

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

People want to know how long an asset stood still and how often it failed. The state of a work order does not answer that:
much maintenance is done while the machine runs, and a machine can stand still without any work. Records of standing time
overlap, go past midnight, start before a report and are sometimes corrected later. The dashboard already has a repair time
of work orders, and its meaning must not change.

## Decision

**A record of its own.** A downtime belongs to one asset and says whether it was planned, when it started and ended, the
reason, and if known the failure mode, the effect, the root cause and the work that belongs to it. Without an end it is
still going on. A partial unique index allows one open downtime for each asset, also for two requests at the same moment.
Nothing creates a downtime by itself: neither work, nor maintenance, nor the operating state of the asset.

**Who writes.** Whoever may see work orders of the site records and ends a downtime. Only somebody who manages assets
corrects one, with a reason. A correction stores the values before it, in a table that takes only new rows, so the history
has the old and the new values. Failure modes belong to the organization, like closure codes.

**Operating state.** The asset keeps since when its present state holds, how it is known (seen on site, reported, measured)
and why. It is a statement about the present. It changes no figure, and a downtime does not change it.

**The range.** A range is whole days in the time zone of the facility, as in the reports of work orders. Without days it is
the last 30 days. The first and the last moment are computed in UTC, so a day of a clock change has 23 or 25 hours. The range
ends now at the latest. It starts at the earliest when the asset came into use, and not before anybody could have recorded
something: that is the moment when the asset was entered, or the start of its first downtime if that is earlier. For an
asset out of use it ends when the asset was taken out of use.

**What counts.** Each downtime is cut to the range. Time that several downtimes share counts once; where planned and
unplanned time overlap it is unplanned.

**MTBF** is the running time of the range divided by the number of failures. Running time is the time of the range without
any downtime, planned or not. A failure is an unplanned downtime that starts in the range. Unplanned downtimes that overlap
or touch are one failure, and one that started before the range is none.

**Planned maintenance done** is the share of the periods with a target in the range, up to now, whose work order is closed.
Suspended and withdrawn periods do not count, a missed one counts as not done.

**Unknown stays unknown.** An asset without any recorded downtime has no standing time and no MTBF, not a zero. Without a
failure in the range there is no MTBF. Without periods there is no share. The age comes only from the day of commissioning,
which is the field `installedOn` of the asset.

**The repair time of the dashboard stays as it is.** It reads work orders and never downtimes.

## Alternatives Considered

### Alternative 1: Derive the downtime from work orders or from the operating state
- **Pros**: Nobody has to enter anything.
- **Cons**: Work on a running machine would count as standing time, and a forgotten state would count for weeks.
- **Why not**: The figures would be wrong without anybody seeing it.

### Alternative 2: Refuse downtimes that overlap
- **Pros**: A sum would be enough.
- **Cons**: A planned stop during which something breaks could not be recorded, and an exclusion constraint needs a database
  extension that nothing else needs.
- **Why not**: Counting the shared time once gives the right figure without refusing the truth.

### Alternative 3: Count every unplanned record as a failure
- **Pros**: Simple to explain.
- **Cons**: Two people who record the same breakdown halve the MTBF.
- **Why not**: One standstill is one failure.

## Consequences

### Positive
- The figures can be computed again from the records at any time, also after a correction.
- A chart and its table use the same stretches of time as the figures.

### Negative
- Running time is calendar time. An asset that is used eight hours a day has a longer MTBF than its hours of use give.
- The figures are only as good as the discipline of recording.

### Risks
- An asset without a record looks unknown even when it never failed. The page says so.

## Related

- ADR-0035: the periods of a maintenance plan
- Connection point: a corrective action has no record yet. When it gets one, a downtime takes a link to it next to the link
  to its work.
