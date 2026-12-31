# ADR-0084: A risk is explained by its factors, and only a person changes an interval

**Date**: 2026-12-31
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Downtimes, repairs, plans, costs and values of sensors exist already (ADR-0051, ADR-0079). Planners want to know which asset
needs attention and whether the interval of a plan fits. Most assets have few failures and gaps in their values, so a precise
number would promise what the data cannot hold. A plan that changes by itself would move work that nobody agreed to.

## Decision

**A documented calculation, no learned model.** Each observation and proposal stores the name and the version of its method, its
factors and the ids of its sources. A change of a constant below is a new version.

**`comparison_with_own_past`, version 1.** An asset is compared only with itself:

- *Anomaly of a sensor*: the mean of the last 24 hours against the hourly means of the 28 days before. It needs 336 usual hours
  and 12 recent ones. A distance of three deviations is a sign, and a deviation counts as at least 1 % of the usual mean. The
  horizon is 7 days.
- *Trend of failures*: unplanned downtimes and repairs of the last 90 days against up to 270 days before. It needs three failures
  and 90 earlier days. Twice the earlier rate is a sign. The horizon is 30 days.

**Confidence is a word with its reason**: low, medium or high, from the share of hours with values (75 % and 95 %) or the number
of failures (6 and 10). Below the minimum the result is `Insufficient`: no observation, no word for the health, no proposal.
No answer holds a probability.

**A gap is unknown, never normal.** A silent sensor is a factor, makes the health `Unknown`, and does not end an observation that
was open before.

**The method is checked against the past.** It runs week by week over an earlier period with only the data known on each day:
values by their arrival, downtimes by their record and before their later corrections. The answer has counts of hits, false alarms
and missed failures, and says whether it saw ten failures. It never gives a rate.

**`half_time_between_failures`, version 1.** The proposed interval is half of the mean time between unplanned downtimes, since the
present interval came into force and at most 365 days back. It needs 180 days and three downtimes. One step at most halves or
doubles the interval, a step below 10 % is not proposed, and no interval is longer than 365 units. The work grows with the number
of maintenances. Downtime and cost of failures are taken as proportional to the interval, which is a plain assumption.

**A person decides.** The proposal shows both plans side by side. Accepting needs the right to change the plan and a reason,
compares the version of the plan again, and goes through the same service as every other change of a plan. A rejection is kept
with its reason.

**Costs belong to the reader.** The proposal stores its period and the ids of its works, but no sum of money. The costs are
worked out at each reading from the lines that this person may see (ADR-0068), by currency. Lines of hidden work and of other
sites are missing. Labour is only for a person who may manage costs at the site and read its rate; for everybody else it is left
out and the answer says so. Without the right to see costs there are none. So two people can see different sums for one
proposal.

**Failure modes and effectiveness stay entries of people.** The product of severity, occurrence and detection is shown as a
product. Effectiveness needs planned time, produced amount, good amount and ideal rate. When a part is missing, the answer names it
and gives no figure.

## Alternatives Considered

### Alternative 1: A learned model or an outside provider
- **Pros**: finds patterns over several sensors.
- **Cons**: needs many failures of the same kind, and nobody can explain a single result.
- **Why not**: the assets of one organization do not have that many failures.

### Alternative 2: Show a probability of failure
- **Pros**: easy to sort and to compare.
- **Cons**: looks exact with three failures behind it.
- **Why not**: a word with its reason says as much as the data holds.

### Alternative 3: Change the interval automatically within limits
- **Pros**: no open proposals.
- **Cons**: rules of the maker or of the law may need the present interval, and the method does not know them.
- **Why not**: the decision and its reason belong to a person.

## Consequences

### Positive
- Each result can be calculated again by hand from its factors.
- The check against the past shows when the method does not help for an asset.

### Negative
- An asset without three failures and without a sensor stays unknown.
- Counters and values that a person reads by hand are not compared.
- A new version of the method does not calculate old observations again.

### Risks
- A season looks like an anomaly, because only 28 days are compared. The factors show both means, so a person can tell.
- Few downtimes are recorded with care. A missing record makes the interval look better than it is.

## References
- ADR-0051 (downtimes), ADR-0079 (channels).
