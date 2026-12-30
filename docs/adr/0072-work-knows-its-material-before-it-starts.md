# ADR-0072: Work knows its material before it starts, and a serial number is in use once

**Date**: 2026-12-30
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

People start work and find out on site that a part is missing. A template can name the parts, the expected cost, a document
and a vendor beforehand. Parts with a serial number have to stand in one place at a time. Hours of an outside company can
reach the cost twice, as hours and in the invoice. A step of a procedure can have a document and a video that nobody opens.
What follows a failed question often needs the serial number of the part or another company.

## Decision

**Material of work.** A template holds parts with a quantity and a spare quantity, an expected cost, a document of its
procedure and a vendor. New work gets a copy, so a later change of the template changes no work. Applying a template to
present work adds the parts that are missing. The expected cost is information: it is never a line of cost.

**Before the start.** Each reader sees what is needed, reserved, used, available and missing. Available stock of the site
counts as enough, also when nobody reserved it. A template can ask that work starts only with its parts; then the start is
refused while parts are missing. Without that the missing quantity is only shown. The proposal to buy is an offer: a person
opens the request of ADR-0067, and never while the work waits for its approval.

**One period.** The needs of all open work of a site in a period are added up for each part. Reserved, available and ordered
quantities stand apart for each store. An order that is on its way or late never makes the missing quantity smaller.

**Codes and serial numbers.** An issue and a return can name the scanned code and the serial number of each piece. A serial
number is in use once for each part of the organization, until its return. An index of the database decides between two
issues at the same moment. The number stays in use after the work is closed, because the piece is then built in.

**What the refusal tells.** The right to issue at the site, the sight of the work and the site of the store are checked
before the number is looked up. The refusal names no work, person, store or site, and the index gives the same answer.

**Time.** A time entry says what the time was spent on. Time by hand that covers a moment that the timer of the same person
measured is refused. The rate, its day and the total are shown only to a person who may read that rate (ADR-0068). Hours of
an outside company belong to a job of a vendor and need no account. Such a job is counted once, by the hour or by its
invoice.

**A look at a step.** A procedure can ask that the person confirms the document and the video of a step. The confirmation
names the files of the bound version, belongs to one person and stays. An inspection is handed in only with the confirmation
of the person who hands it in. It proves no qualification.

**The work that follows.** A failed question can lead to one work at most while the earlier one is open. The person can name
the serial number and say that another company is needed. The number has to belong to this work, to its asset or to other
work of that asset that the person may see. The work shows this with the rule for findings (ADR-0045): whoever may not see
the finding gets nothing of it, and an origin that the person may not see is not named. Nothing is ordered.

## Alternatives Considered

### Alternative 1: Read the material from the template each time
- **Pros**: No copy, one place to change
- **Cons**: A change of the template would change work that has already begun
- **Why not**: Work has to keep what was planned for it

### Alternative 2: Always refuse a start without all parts
- **Pros**: Nobody goes without parts
- **Cons**: Urgent work and a diagnosis could not begin
- **Why not**: The organization decides this for each template

### Alternative 3: Tell where a serial number is in use
- **Pros**: The mistake is found faster
- **Cons**: It would show work and sites that the person may not see
- **Why not**: The rule for hidden work has no exception

## Consequences

### Positive
- A shortage is seen before anybody leaves for the work, also when several works need the same part.
- The history of a numbered piece follows from the ledger.

### Negative
- A piece that leaves the building for good stays in use until somebody returns it.
- Free stock counts for each work alone. Only the view of one period shows that two works need the same piece.

### Risks
- Whoever may issue the part learns that a serial number is in use somewhere in the organization, not where. This is accepted,
  because otherwise the same piece could be used twice.
- Two entries of time by hand can still cover the same moment, as before.
- A confirmation says that a person confirmed, not that the person understood.
