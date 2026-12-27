# ADR-0067: Versions of an order and one booking for each receipt

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

An organization buys parts for its stores and for single jobs. An order is priced, approved by another person, sent, often
changed, and delivered in pieces. Three mistakes cost money: the same shortage is bought twice, the same delivery is booked
twice, and goods are accepted for terms that nobody approved. Totals with and without tax have to agree to the cent, because
an accountant compares them with the invoice. The ledger of the stock exists already (ADR-0059), and people of a vendor are
limited members (ADR-0063).

## Decision

- **What was agreed stands in versions.** A version holds the addresses, the currency, the lines with their prices, and its
  decision. Its lines stay once it was submitted, and a decided version never changes: the database refuses both. A correction
  is the next version, which starts as a copy and needs its own approval.
- **Nobody decides about the own order.** Whoever created the order, or wrote or submitted the version, cannot approve or
  reject it. The database checks the version as well.
- **A receipt names the version that it belongs to.** Goods are booked only for the version that was approved and sent last.
  An order can be revised only while none of its goods lie in the store.
- **The order is the lock of its receipts.** Each receipt holds the order alone, compares all receipts of a line with its
  quantity, and books through the ledger in the same transaction. A repeat with the same key answers as before, and a repeat
  without a key finds another version of the record.
- **A return and a reversal are receipts with a quantity below zero.** Both take the goods out of the bin that received them,
  and the order expects them again. A reversal takes a whole receipt back. The rest of an order is cancelled for a reason.
- **Money is a decimal with a currency.** The net amount of a line is its packs times the price of a pack, less the discount,
  plus the carriage, rounded to the cent, with a half going away from zero. The tax is worked out from this rounded amount and
  rounded the same way. The gross amount is their sum. Totals are sums of rounded lines and are never rounded again. The
  carriage counts once for a line and has no discount. A quantity is always a number of whole packs.
- **An offer is copied, not linked.** A line keeps the price that was chosen. A new catalogue ends the offers of the catalogue
  before and never touches an order. Offers that somebody typed in stay.
- **A comparison ranks only what can be compared.** The price of a unit contains the discount and the carriage. An offer that
  does not hold today is shown without a rank and cannot be chosen. When the offers that can be chosen have more than one
  currency, none has a rank, because the system knows no exchange rates.
- **Requests, orders and approvals are three permissions.** A queue belongs to a site, is general or for maintenance or
  production, and takes the categories that lead to it. A purchaser sees the queues in which they are a member. What fits no
  queue goes to the general one of the site.
- **A shortage of a job is counted under the lock of the job.** What the job holds, used, requested and ordered counts, and the
  free stock of the site. More than the rest cannot be requested. One order at most takes a request.
- **Low stock proposes, people buy.** An accepted proposal becomes a request. Requests and open orders count as goods on their
  way, so the store proposes the same quantity once.
- **The portal shows an order only with its own permission.** Access for jobs does not open orders, because orders contain
  prices. While the organization revises an order, nobody outside sees it.

## Alternatives Considered

### Alternative 1: One order that changes, with a history of its fields
- **Pros**: fewer tables, one place for each value.
- **Cons**: an approval would refer to values that have changed since, and a receipt could not say what it was checked against.
- **Why not**: the decision has to stay next to exactly what was decided.

### Alternative 2: Round only the total
- **Pros**: the total is nearest to the exact amount.
- **Cons**: the lines on paper do not add up to the total.
- **Why not**: whoever compares an order with an invoice adds up the lines.

### Alternative 3: Correct a wrong receipt by changing its quantity
- **Pros**: one row for each delivery.
- **Cons**: the ledger of the stock only grows (ADR-0059), so the two would disagree.
- **Why not**: a mistake and its correction are both facts.

## Consequences

### Positive
- The person who approves, the vendor and the person who receives goods look at the same version.
- A delivery is booked once, also when two people receive it at the same moment.
- The money that a vendor earned can be worked out from receipts, not from intentions.

### Negative
- An order whose goods arrived in part cannot be revised. The rest is cancelled, and a new order is written.
- Whoever approves alone at a site cannot buy alone. A second person is always needed.
- A delivery that contains more than ordered cannot be booked completely.

### Risks
- A site without a queue leaves its requests to purchasers without a queue. The list shows them to these people.
- Nobody gets a mail when an order waits for approval or is sent. The state in the list and the portal shows it.

## Amendment 2026-12-27
- The part of hidden work is still bought: its request stays in the list with the part and the quantity. It names neither the
  work, nor the note, nor the reason of a cancellation to a person who may not hear of that work (ADR-0054).
- A person of a vendor is never a purchaser of a queue (ADR-0063).
