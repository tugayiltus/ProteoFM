# ADR-0082: What the product leaves out has no menu, no data and no call, and tests keep it so

**Date**: 2026-12-31
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Facility management touches other fields: the business of a shopping centre, personnel management, sales in the field and the
billing of energy and water. The product has parts that come close to each of them. It plans absences, counts meters, sends
orders to suppliers and takes in work from outside systems. Without a written limit each part can grow by one more field, until
the product collects data that nobody asked for and shows a menu with nothing behind it.

## Decision

**Four areas are out of scope**, as products of their own:

| Area | Left out | What stays |
| --- | --- | --- |
| Shopping centre management | leases, tenant mix, footfall, rent by turnover | A shop is a site or a place. A view of shops is the filter by site |
| Personnel management of its own | payroll, advances, expenses, overtime, travel, visas, recruiting | Shifts, skills, documents and absences, as far as planning needs them |
| Field sales | customers of a salesperson, opportunities, stock for sale | Service calls and visits. An outside system can hand over work |
| Billing of consumption on its own | tariffs, bills to users of a building | Readings of meters and their limits. Costs of work and of orders |

**Bought language packs are left out too.** The five languages of the interface are part of the product and stay.

**Nothing prepares for these areas.** There is no empty menu entry, no hidden page, no permission, no setting, no table or
column and no call to an outside system for them.

**Tests hold the limit.** `tests/out-of-scope.json` lists the words of each area. The tests look for them in the addresses, the
menu of a person with every permission, the API contract, the permissions and roles, the database model, the settings and the
events. A second test lists the code that may open a connection. New code that opens one fails until somebody decides about it.

**An area comes in only with a new decision** that replaces this one for that area.

## Alternatives Considered

### Alternative 1: Only write the limit down
- **Pros**: no test that a harmless new name can break.
- **Cons**: nobody reads a limit while adding one more field.
- **Why not**: the limit has to speak up at the moment when it is crossed.

### Alternative 2: Lists of all allowed addresses, tables and fields
- **Pros**: finds every addition, whatever its name is.
- **Cons**: each ordinary change has to be written twice, and people get used to extending the list without thinking.
- **Why not**: only for the code that opens connections is the list short enough to be read.

### Alternative 3: Pages that say that an area is not available
- **Pros**: a visitor learns at once what is missing.
- **Cons**: a menu entry without a function, which is exactly what this card forbids.
- **Why not**: what does not exist needs no entry.

## Consequences

### Positive
- The limit is the same for the server and the client, because both read one list of words.
- A new outgoing connection is always a decision that somebody can see in the change.

### Negative
- A new name can use one of the words with another meaning. Then the name or the list has to change, with a reason.

### Risks
- The words are English and finite. An area that comes in under a name that is not in the list is not found.
- Names that people type themselves, such as a category called "Shop", are not checked and are allowed.

## References
- ADR-0006 (one gateway, which holds the browser to the own server), ADR-0076 (outside systems write into an inbox).
