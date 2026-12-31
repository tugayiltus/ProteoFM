# ADR-0071: The limits of the environment belong to the organization, and a missing value is never within

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

A site measures waste, water, air and noise again and again, and has to show later what it measured, when, and against which
limit. Such limits come from permits, contracts and laws that differ by place and change with time. The product already has forms
with versions, findings with a correction and a verification (ADR-0058), files and notices. What it lacks is the calendar of an
obligation, limits with a history, and one case for each breach.

## Decision

**The application knows no limit.** It ships no value and no example. The organization writes its limits, with its reason, and
the texts say "within the limit of the organization". They never say that something complies with a law.

**Limits are versions, and a second person approves them.** `ApproveEnvironmentLimits` belongs to the administrators of the
organization and of a site. The writer never decides, and a check in the database holds that too. A new version judges only what
is handed in after its approval. A stored result names the version that judged it and never changes. A value without approved
limits is `Unjudged`, and stays so.

**The calendar decides what is owed.** Periods are counted from the first day of the obligation, so lists, totals and the
evidence show a period also when no row exists for it. A period without a value is `Waiting` or `Missing`, never `Within`.

**A record is an inspection.** It uses the newest published version of the form, which must still have the number in the same
unit. The hand-in judges the value in its own transaction, under a lock on the obligation.

**One breach has one case.** A late record, a value outside the limits and a document that ended without a renewal each open one
finding. The worker and people take the same lock, and unique indexes stand behind it. A finding that the form has made for the
same number is taken as the case.

**The evidence is made anew for each download.** It has one site and the periods whose last day lies in the chosen time, so a
period stands in exactly one of two consecutive files. The rights are asked each time. It holds no prices and no invoice.

**Values of sensors join later (I2).** A value will then come from a source other than a hand-in. The place for that is the
result of the period: the source and the quality will stand beside `value`, and the same lock and the same limits will judge it.
There is no empty column and no empty page for it today.

## Alternatives Considered

### Alternative 1: Limits of the law as a ready list
- **Pros**: less to enter.
- **Cons**: a list that is old or of another place shows a wrong result as good.
- **Why not**: only the organization knows which permit holds for its site.

### Alternative 2: Judging the past again with new limits
- **Pros**: one limit for a whole chart.
- **Cons**: a good result becomes bad afterwards, or a breach disappears.
- **Why not**: evidence has to show what was known and decided at that time.

### Alternative 3: The limits of the form itself
- **Pros**: they exist already (ADR-0058).
- **Cons**: a form serves several sites, and whoever publishes it needs no second person.
- **Why not**: the limits belong to the obligation of one site.

### Alternative 4: Storing every period in advance
- **Pros**: simple lists.
- **Cons**: an obligation without an end has no last row, and a worker that stands still hides missing values.
- **Why not**: the calendar gives the same answer without a job.

## Consequences

### Positive
- A gap in the measurements is visible at once, in lists, totals and files.
- A breach goes through the same correction and verification as every other finding.

### Negative
- A site needs two entitled people before any value is judged.
- Lists count the periods for each request. The evidence refuses more than 10,000 of them.

### Risks
- The worker opens late cases in a sweep. Until it runs, the period is shown as missing, but has no case.
- A wrong value that was handed in stays. The correction goes through the finding.
- The migration does not go back while an obligation exists.

## References
- ADR-0058 (measurements outside their limits), ADR-0069 (a second person decides).

## Amendment 2026-12-27: vendors, own roles and the worker

Vendors with an access (ADR-0063), own roles (ADR-0065) and work permits (ADR-0069) came below this decision.

- **A person of a vendor reads nothing of it, in the database too.** The five tables have the policy `not_for_vendors`. What an
  organization measures and owes the authorities is not for its vendors. The corrective work of a case can still go to a vendor
  like other work.
- **An own role can decide on limits.** `ApproveEnvironmentLimits` is offered for own roles like other permissions. The rule that
  nobody decides on their own limits holds there too.
- **Whoever plans by an own role is told like a planner,** at the sites of that role. The notices follow the permission and no
  longer the name of a role.
- **The notices can be turned off** with the reminders and promised times. The case itself stays in the list of findings.
- **An obligation has no type of work.** So the limits of a person by type of work do not hide it. They hold for the corrective
  work that comes from its case.
