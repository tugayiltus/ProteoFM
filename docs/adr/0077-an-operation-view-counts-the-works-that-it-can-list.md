# ADR-0077: An operation view is a saved view of the reports, and its counts are the works that it can list

**Date**: 2026-12-31
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The operation wants eleven fixed views of the daily work, from productivity to the list of every task. The catalogue of
reports has 44 reports already (ADR-0073). Eleven more would count the same work a second time and could give another number.
Several of the views show times of people. A time next to a small team tells about one person, also without a name.

## Decision

**A view is no report.** Each one names the reports of the catalogue behind it. It begins with the same rules of visibility and
the same measures, and it uses the same writer for its files.

**One answer for everything.** The server builds the whole view once. The table, the pivot, the totals and the file come from
that answer. A count is the size of a set of works, and the list behind the count is this set. So both have the same number for
the same reader, without a second query that could differ.

**A missing value has a reason.** Without time there is no rate. The cell is empty and says why, and it is never zero.

**Only like work is compared.** The performance view groups by the kind of work, the template, the published version of the
procedure and the group of the asset. The planned time, the net labour, the elapsed time, the waiting and the time of the
service level are columns of their own. There is no median for all groups together.

**Each right is asked on its own, at each site.** Costs, vendors, locations and persons need the rights that they need
elsewhere. Without the right to see persons there is no name, no time of a single work and no split. A time of a group is shown
to such a reader only when at least three people worked on it, and the total disappears together with any row that is hidden.

**No judgement of a person.** The split by person is in the order of the names. It has no comparison with the plan, and nothing
in the product reads it to decide something.

## Alternatives Considered

### Alternative 1: Eleven new reports in the catalogue
- **Pros**: one list for everything.
- **Cons**: the same work is counted by two definitions, and the catalogue promises more than it has.
- **Why not**: a view that names its reports keeps one definition.

### Alternative 2: A query of its own for each list behind a count
- **Pros**: a view does not have to be built again for the list.
- **Cons**: each condition stands twice, and one difference is enough for a wrong number.
- **Why not**: the works that were counted are known, so they can be listed directly.

### Alternative 3: Tables with prepared numbers
- **Pros**: fast for many years of work.
- **Cons**: rights, sensitive categories and limits by kind would have to be applied to numbers that are already added up.
- **Why not**: the rights are checked on each work, and a view is limited to 366 days and the largest size of a report.

## Consequences

### Positive
- No new table and no migration.
- The number of a cell and the length of its list cannot differ at one moment.

### Negative
- A view with more works than a report may have is refused. The reader has to choose fewer days or one site.
- Every page and every list builds the view again.

### Risks
- Somebody without the right to see persons can compare two periods and learn a time from the difference. The limit of three
  people makes this harder and does not prevent it.
- A work that was closed and opened again keeps only its last closing. In the trend it counts as open in between.

## References
- ADR-0073 (planned reports and dashboards), ADR-0065 (own roles).
