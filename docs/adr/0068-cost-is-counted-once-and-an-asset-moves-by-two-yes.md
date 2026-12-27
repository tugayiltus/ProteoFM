# ADR-0068: Cost is counted once and an asset moves when both sites accept

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Time, parts and vendors cost money. The cost has to be counted once, must not change when a rate changes, and stands against
a budget. An asset has a life from its purchase to its retirement and sometimes moves to another site. A sum can tell what a
reader may not see: a hidden job, or the pay of one person, because the minutes of work are visible in the list of times.

## Decision

**Lines of cost.** `cost_entries` only grows. A line has exactly one source: a time, a movement of stock, or an entry by hand
for an outside service or another expense. A time and a movement can each be counted once. A returned part and a line that takes
back another one count below zero. The amount and the price are copies, so a new rate changes nothing that was counted. The
site of a line is the site of its work, so cost before a move stays at the old site. The day is the day at the site. Amounts
of different currencies are never added up. Samples never count.

**Rates.** A rate belongs to a person, a skill or a site, and that is also the order in which they apply. Time without a rate
waits for the first one that fits and is shown as uncounted minutes. A movement without a price is no line and is shown as
well. Movements from before this change are not counted afterwards.

**Budgets.** A budget belongs to a site, a department, a period and a currency. Two of them do not overlap. A new plan is a new
version with a reason.

**Who sees cost.** A line needs the right to see cost at its site. A line of a work also needs the right to open that work, so
the limits by type of work and the rule for sensitive work hold. Lists, sums, budgets, uncounted figures and files use the same
query. A total is therefore the total of what the person may see, and the contract says so.

**Who sees labour.** Labour is seen by whoever may read the rate behind it. With the right to manage cost in the whole
organization that is all labour. With the right at some sites, both the line and its rate have to belong to such a site. A rate
of a person, of a skill or of another site hides the line. Everybody else gets no labour in any form: no line, no sum and no
merged line. Every total is then the total without labour and says so with `isWithoutLabour`, also when only one line was left
out. A budget then shows no rest, because the rest would give the labour away. The list of rates and the cost share one
condition, which is applied before every filter and sum.

**Who sees vendors.** The vendor of an event or a line needs the right to see vendors at that site. The reference and the note
of a contract, a renewal, a warranty and an insurance need it too. Naming a vendor that the person may not see is refused
like naming an unknown one.

**Life of an asset.** `asset_events` only grows. The card and its history change in the same transaction. The amount of an event
is information and no line of cost.

**Moves.** Each site accepts for itself, by two different people. A request is not an acceptance. The asset moves with the
second acceptance. When the new site has the serial number already, a person chooses to keep, replace or clear it. Barcodes are
unique in the organization and cannot clash. Open work, bookings, reserved stock and findings stay at the old site. The move is
refused while a plan, a meter, a downtime or an inspection still runs, or while the asset has parts.

**Value.** Depreciation is calculated on request, in equal amounts or by a declining balance, and nothing is stored. It is a
scenario for planning and makes no accounting entry.

## Alternatives Considered

### Alternative 1: Calculate cost when it is read
- **Pros**: No table of lines, never out of date
- **Cons**: A new rate or a moved asset would change the past
- **Why not**: History has to stay as it was

### Alternative 2: Show labour as one merged amount to those without the right
- **Pros**: Totals are complete for every reader
- **Cons**: Minutes are visible, so an amount for few people or for one day gives the pay back
- **Why not**: No minimum number of people closes this for every filter

### Alternative 3: One person with rights at both sites moves the asset
- **Pros**: Faster
- **Cons**: One site could lose or get an asset without knowing it
- **Why not**: Both sites have to agree

## Consequences

### Positive
- Every amount leads back to its source, and history does not change.
- No sum tells of hidden work or of the pay of a person.

### Negative
- Two people can see different totals for the same period. The flag says that labour is missing, and the text of the contract
  says that a total holds only what the person may see.
- A rate cannot be withdrawn. A later rate replaces it from its first day on.

### Risks
- A rate that is added at the same moment as a timer stops can leave that time uncounted until the next rate is added.
- Rates of two skills in different currencies are compared by their number only.
- The clash of a serial number is checked when the new site accepts and not again when the old site accepts later.

## Amendment 2026-12-27

Two of the risks are closed. A change by a planner that ends a timer now waits for a rate that is being added, as the steps of
the technician did before, so the time is counted with that rate. The serial number is checked again at the moment of the move.
When the new site got the same number after it accepted, the person who completes the move for the old site chooses.

## Amendment 2026-12-27, time that a limit by type ends

A new limit by type of work (ADR-0054) ends the running time of its person. That time was worked, so it is counted as labour
like every other time. The limit also hides the cost of the work that the person does not see any more.
