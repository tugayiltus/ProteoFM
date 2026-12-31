# ADR-0078: A view from which a manager steps in says what this reader may do, and the work itself decides

**Date**: 2026-12-31
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

A manager wants to see where work stands still or comes late, and to do something about it from there: give the work to somebody
else, let it go on, put it aside or cancel it. The operation views (ADR-0077) show the work and open the works behind a count,
but they do not say what the reader may do. The new views also show things that are easily mixed up: a new fault, a planned
repeat and a reopened work; running, planned stop, unplanned stop and unknown time; price, use and faults of a part.

## Decision

**The same engine.** V01 to V08, A13 and A21 are entries of the catalogue of operation views. They have the same address, the
same filters, the same file and the same rule that a count is a set of works. A filter that a view cannot use is refused.

**A step is offered, not taken.** Each row that opens a work, and each work of a list, carries the steps that this reader may
take now, together with the version of the work. The answer comes from the rules that the steps use: the right at the site, the
state, the permit, the running time of the person. There is no new address for a step. The one of the work or of the call checks
everything again, asks for its reason and refuses an old version.

**Three measures for "again".** A repeated fault is a new fault of the same asset and the same kind of fault within a number of
days that the organization sets. A planned repeat comes from a maintenance plan. A reopening belongs to one work. Each one is a
column of its own, and nothing adds them up.

**Unknown stays unknown.** Time without a record of the asset is a column of its own and never counts as running. Hours of zero
or unknown hours give no rate, and the cell says why.

**A supplier is shown, not judged.** The price that was paid stands beside the use and the faults of the part. Without a batch
nobody can say which delivery a part came from, so the relation is called uncertain. Nothing in the product reads these numbers
to block or to rate a supplier.

**The age of a pause is real time.** The clock of the service level may stand while a work waits. The age of the pause does not.

**Signed evidence stays where it is.** The view of inspections shows how many valid signatures there are. The evidence itself is
read at the inspection, with the right that is needed there.

## Alternatives Considered

### Alternative 1: An address of its own for each step in a view
- **Pros**: the screen needs one address for everything.
- **Cons**: the rules, reasons and versions stand twice, and one difference lets somebody do what the work refuses.
- **Why not**: the steps exist already and have their tests.

### Alternative 2: The screen decides from the state which buttons it shows
- **Pros**: no work for the server.
- **Cons**: the screen does not know the permit, the running time of the person and the limits by site.
- **Why not**: the person would be offered steps that are then refused.

### Alternative 3: One number for everything that came again
- **Pros**: one figure is easy to read.
- **Cons**: a good maintenance plan would look like a bad repair.
- **Why not**: the three have different causes and need different answers.

## Consequences

### Positive
- A row and the work itself offer the same steps, because both ask the same rules.
- No new table. The number of days is one column of the organization.

### Negative
- The steps are asked for each work of a page, and a work that needs a permit costs further queries. Only the rows that are
  shown are asked, never the whole view or a file.
- A work that is on hold can be continued by its technician only. Whoever plans can continue calls and requests, as before.

### Risks
- Between the view and the step somebody else can change the work. The version then refuses the step.
- The capacity of past days is read from the present plan of the shifts, because older plans are not kept.

## References
- ADR-0077 (operation views), ADR-0073 (planned reports and dashboards), ADR-0075 (budgets).
