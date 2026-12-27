# ADR-0059: Ledger of stock

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

People need spare parts for their work, and somebody has to know what there is, where it is and who took it. The numbers have
to stay right when two people take the last part at the same moment, when a request is sent twice and when a transfer fails
halfway. The work already has its own rules for who sees it (ADR-0018, ADR-0045), and there are no suppliers and no orders yet.

## Decision

- **A part belongs to the organization, a store to one facility.** `org.parts` is the catalogue. `org.warehouses` belong to a
  facility and `org.bins` to a warehouse; neither ever moves. Two SKUs cannot differ only in the case of their letters.
- **The ledger is only added to.** `org.stock_movements` has no right to change or delete a row, for no role of the
  application. A correction is a new line. A transfer is two lines with one identifier in one transaction, and both exist or
  none. A count that differs needs a reason.
- **The balance changes in the same transaction.** `org.stock_balances` holds one row per part and bin with what is there and
  what is reserved. A check constraint refuses less than zero and less than what is reserved. Locks are taken in one order:
  the work, the reservation, the part, the store, then the balances by part and bin.
- **Needed, reserved and used are three facts.** `org.part_needs` takes nothing from a bin, `org.stock_reservations` keeps a
  quantity in one bin for one work order, and the ledger says what was used. An issue uses up a reservation, so the last part
  goes to exactly one of two requests. A return names its issue, and all returns together never exceed it. Work that is
  closed or cancelled releases its reservations in the same transaction.
- **Each action has a right of its own**: look, see costs, receive, issue and return, transfer, count, keep the catalogue. A
  new role `StoreKeeper` at a facility joins the existing roles; there is no second model. A scan only looks a part up.
- **Low stock leads to a draft.** After each change the worker compares what is available (on hand, less reserved, plus open
  orders) with the reorder point. It keeps at most one open proposal per part and warehouse, which fills up to the largest
  stock. A person accepts or dismisses it. Nothing is ever sent.
- **What comes later has a named place.** `IOpenOrders` answers zero until there are orders. The supplier is plain text until
  there are suppliers.

## Alternatives Considered

### Alternative 1: Compute the balance from the ledger each time
- **Pros**: There is one source, so nothing can differ.
- **Cons**: Two requests for the last part have no row to wait on, and each look at a store adds up its whole history.
- **Why not**: The check constraint on one row is what makes a wrong balance impossible.

### Alternative 2: Lower the stock when the part is reserved
- **Pros**: One number instead of two.
- **Cons**: A count would never agree with the shelf, because the reserved part still lies there.
- **Why not**: The person who counts has to see the number that they can touch.

### Alternative 3: Order automatically below the reorder point
- **Pros**: Nobody can forget it.
- **Cons**: A wrong count or a wrong level would spend money before anybody sees it.
- **Why not**: The decision to spend stays with a person.

## Consequences

### Positive
- The history of a part can be read line by line, and no mistake or intent inside the application can rewrite it.
- The database itself refuses a negative stock and a second open proposal.
- A person whose data is cleared leaves the ledger complete, because it keeps only an identifier.

### Negative
- A wrong line stays visible for ever, next to its correction.
- An issue without a reservation is not possible, which is one step more for a part that is taken at once.
- The levels of a part hold for each warehouse that has it. A large and a small store share the same reorder point.

- Totals are physical. What is there, what is reserved and what was left after a movement include sensitive work that a person
  may not see, because whoever counts a shelf needs the true number. So a store keeper can notice that a quantity is missing,
  but neither the ledger nor the reservations say that hidden work took it.
- The choice of slow parts follows the person who asks. An issue or a return for work that they cannot see does not count for
  them, so a part can look slow to them although hidden work uses it. Counting it would tell them of that work.

### Risks
- Until there are orders, an accepted proposal does not count as being on its way. The next change of the stock can propose
  the same part again.
- The cost of a line is the cost in the catalogue at that moment. It is no valuation of the stock.

## Amendment 2026-12-27: limits by work type

- Everything that shows work through the stock also follows the limits of ADR-0054: needs, reservations, movements, their file
  and the choice of slow parts. Work of a type outside the limit is treated like sensitive work that is not theirs. This holds
  for a store keeper too, so a keeper with a limit neither sees nor hands out what is held for work of another type.
- The totals stay physical, for the reason above. Low stock and proposals speak of a part and not of work, so a limit does not
  change who hears of them.
- Visits (ADR-0056) never end work, so what is reserved stays with the work until it is closed or cancelled.
- When the data of a person is cleared, the movements stay and show the neutral name. Their reasons stay as well: they explain
  a quantity, and nobody can change a line of the ledger.
