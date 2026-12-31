# ADR-0075: A budget counts each expense once, and stock has one source

**Date**: 2026-12-31
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The budgets of ADR-0068 plan one amount for a department and a period. Maintenance is planned for a year, by month, site and
kind of cost, and the plan changes during the year. What was ordered and not yet used is no cost, but the money is no longer
free either. An order, the use of its parts and its invoice are three records of one expense. Some organizations keep their
stock in another system, and two systems that both change a quantity never agree again.

## Decision

**A plan of a year.** A plan belongs to a year and a currency and has lines for a site, a kind of cost and a month. A site
stands in one plan for each year and currency. An amount without a month is spread over the twelve months without losing a
cent. A change is a new version: a draft beside the approved one, with a reason. Approving it replaces the version before.
The database refuses every change of an approved version. A person sees a version only through its lines at the own sites.

**The figures.** Actual is what ADR-0068 counts as a cost, by the same kinds. An open commitment is what was ordered and is
not yet a cost: parts that are still to come, and parts that came and lie unused. Available is the plan without actual and
open commitment. When a part is used, its amount moves from the commitment to the actual, so what is available stays the
same. The forecast of a month that has passed is its actual and its commitment. For a later month it is the plan, or the
actual and the commitment when they are higher.

**Once.** Goods become a cost when work uses them. An invoice that names an order with goods is refused as a cost. Work
that carries parts of an order takes them out of the commitment, the oldest goods first.

**Between sites.** The commitment follows the goods. A site that gives parts of an order to another one gives its oldest
unused goods, and they become a commitment of the site that has them, at the same price, until they are used there. The use
is a cost of that site. A transfer never changes the total of both sites. Which goods moved is computed from the movements
of the stock, in the order of their time and then of their identifier, so each reading gives the same answer.

**Scenario.** The need of a period is computed from the dates of the maintenance plans and the average cost of their closed
works, and from the other costs of the same days a year before. Another distance of a plan is compared over the same first
and last day. A scenario is only read. It changes neither a plan of maintenance nor a budget.

**Supply of a part.** Stores, reserved quantity, vendors and the last purchase are read together. When a store misses a
quantity, what other stores have free is offered first, and a purchase only for the rest. Nothing is moved or ordered.

**One source of stock.** Without a source ProteoFM keeps the quantities. A store or a part can name one other system. From
then on every change of these quantities in ProteoFM is refused, and only a list of that system sets them. The list is taken
over as a count, as a whole or not at all, and its time is kept. The source of a part goes before the source of its store.
Work can still reserve. There is no connection to another system: a person or a later import hands in the list.

## Alternatives Considered

### Alternative 1: Count an order as a cost when it is placed
- **Pros**: One number, no commitment
- **Cons**: The cost of work would show parts that nobody used, and their use would count them again
- **Why not**: The cost of work has to stay what the work used

### Alternative 2: Change the lines of the approved plan
- **Pros**: No versions
- **Cons**: Nobody could say afterwards what was approved
- **Why not**: A budget is compared with what was decided

### Alternative 3: Let both systems change imported stock and merge the changes
- **Pros**: People go on working in ProteoFM as before
- **Cons**: The same use is taken off twice, or a count of one system undoes the other
- **Why not**: Without one authority no quantity can be trusted

## Consequences

### Positive
- Each amount leads to the costs and the lines of orders behind it.
- Two distances of a maintenance plan can be compared before anybody changes the plan.

### Negative
- Work that takes a part of an imported store cannot issue it in ProteoFM, so that use is no cost there.
- An order for a service is no commitment, because the job of a vendor has no price.

### Risks
- An invoice that is entered without its order is counted beside the goods. The person who enters it has to name the order.
- Whoever may not see labour or orders sees no available amount, because it would tell the part that is hidden.
  This includes goods from an order of another site that lie at the own one.
- The average cost of few closed works says little. The number of works behind it is shown.
