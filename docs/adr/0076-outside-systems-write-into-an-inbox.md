# ADR-0076: Outside systems write into an inbox, and nothing uncertain is applied by itself

**Date**: 2026-12-31
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

An ERP sends orders, price lists and stock figures, a chat tool wants to hear about sent orders, and an analysis tool reads
figures. These systems repeat messages, send them in the wrong order, stop in the middle, and use numbers of their own for
parts. They are no people: nobody signs in, and nobody notices a wrong record at once. The outbox (ADR-0073 uses it as well)
already makes sure that a message leaves with the change that it tells about.

## Decision

- **A connection has a key of its own.** It has named scopes, a fixed list of sites and an end. The key is shown once and kept as
  a hash. Every request checks the connection again under a lock, so a revoked key does not reach the next page. There is one
  open connection for each source system. Only administrators of the organization hold `ManageIntegrations`, and it cannot be
  put into an own role.
- **An event is one entry.** Organization, source system, kind, outside key and version make it unique. The same entry again
  gets the same answer. Another content under the same version is refused. A lower version than the newest is stored as out of
  order and not applied. An event carries the complete state, so a gap in the versions is accepted.
- **What cannot be applied waits for a person.** The entry is stored as failed with a code, and its changes are rolled back. A
  person repeats or dismisses it. With too many failed entries of a system new ones are refused for a while. The comparison
  names the differences and changes nothing. The sites of a connection never change, so a repeat uses the open connection of the
  same source system when that one has the right and the site of the entry, and otherwise the one that brought the entry.
- **An outside order stays a draft.** A person approves it. A later version changes the draft only while nobody else did.
- **Messages are signed and go through the outbox.** The worker sends them in loops of their own, one message of an organization
  at a time, so a receiver that answers slowly holds up neither mail nor the events of other organizations. The address has to be on the list of the operator and may lead only to
  public addresses, checked at every connection. Redirects are not followed. A failed message is tried six times with growing
  waits. A connection that is revoked or over gets nothing more: its waiting messages end with `ConnectorEnded` and are not
  repeated. A message about an order describes the version that was sent (`SentVersion`), also when a later draft exists. An order
  that was never sent causes no message.
- **A catalogue is the complete list of one store and one supplier.** It makes a new version of the supplier's catalogue. Codes
  whose part or price is uncertain go to a review. The review belongs to the source system, the supplier and the code, because
  two suppliers can use the same code. A report of stock names no supplier, so the supplier is empty there. The site is not in the
  key: parts belong to the organization, and `ManageIntegrations` holds for the whole organization only, so the person who maps a
  code has every site.
- **A person decides, and the decision holds for what the person saw.** Mapping keeps the number that stood in the review as
  `ConfirmedSku`. A code that arrives with the number of another part goes to the review, unless it is exactly that number. A
  dismissed code makes no offer and no quick part until a person maps it. A settled code of a report of stock that fits no part any
  more waits for a person again.
- **A supplier needs a connection with all of its sites.** Its prices count at each of them. A catalogue from a narrower
  connection fails with `integration.supplier_sites` and names no site. Every supplier has a list of its sites, so a supplier for the
  whole organization needs a connection for all of them.
- **A stock figure of an outside system is information.** It has its time, is called old after a day, and never reserves anything.
- **Datasets are the reports.** The same code makes the rows, with the scopes and sites of the connection as rights, so the sum is
  that of the screen. A reading is frozen for seven days, which keeps the pages together. The cursor of changes compares a new
  reading with the earlier one. Only `ReadCosts` opens money.
- **The adapter for an ERP is a fake one.** It reads a file. A real system needs a decision of its own.

## Alternatives Considered

### Alternative 1: Let outside systems use the interface of people with an account
- **Pros**: No second way in.
- **Cons**: An account has roles, a password and no end, and its rights grow with the role.
- **Why not**: A key has to do less than any person, and it has to be clear in the history that no person did it.

### Alternative 2: Apply events directly and answer with an error
- **Pros**: No table and no queue.
- **Cons**: The outside system has to keep and repeat what failed, and nobody here sees that something is missing.
- **Why not**: Most of these systems do not repeat for days, so orders would get lost without a trace.

### Alternative 3: Give analysis tools a view of the database
- **Pros**: Every question is possible.
- **Cons**: The rules for hidden work, sites and costs live in the application, and each change of a table breaks a consumer.
- **Why not**: The figures would differ from those of the screens, and prices would be open.

## Consequences

### Positive
- A sync that stops can start from the beginning. What arrived is recognized.
- Prices and codes that a person has not confirmed never reach an order.

### Negative
- A code that is mapped works from the next catalogue on.
- A supplier that serves many sites needs a wide connection, even for the catalogue of one store.
- The cursor of changes needs the frozen readings, which take space for seven days.

### Risks
- Resolving names and connecting are bound together in the program. A proxy between it and the internet would take this check away.
- Whoever has a key can use it until it is revoked. The limit on requests, the scopes and the end keep the damage small.
