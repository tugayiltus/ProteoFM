# ADR-0081: Costs leave line by line, and an outside system for people only takes time away

**Date**: 2026-12-31
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Accounting happens in a system of its own. It needs the parts, the labour and the outside services of a work order with their
cost centre, it can refuse a single line, and it closes periods. A system for people knows who is away and which certificates are
valid. It also knows reasons, health data and personnel matters, which are no business of planning. Both sides can send twice,
answer late or not at all. The connections, the inbox and the queue of ADR-0076 are there already.

## Decision

- **The ledger stays outside.** We keep one row for each line of cost (ADR-0068): its state, its cost centre and the number of the
  ledger. There is no account, no booking and no closing of periods here.
- **Each line is an entry of its own.** It is accepted, refused or fails alone, so a repetition sends only that line. A line of
  cost has at most one row in the database. The key of a sending contains the row and its version, and a lost answer is asked
  again with the same key. A refused line takes the present cost centre before it goes again. A line without an answer keeps its
  content, because the ledger may have it.
- **A correction names the first line.** A line of cost that takes back another one goes out as a correction with the number of
  the first one, and only after the ledger accepted that. The ledger decides in which period it stands. A cost that was taken back
  before either left stays here.
- **A work order stays in one ledger.** After the first line the rest goes to the same source system, also through a new connection.
- **A person sends, through a connection with a scope of its own.** `BookCosts` does not include reading. The person needs the
  right to manage costs at the site, and the site has to belong to the connection. Costs of the kind "other" have no kind in the ledger; they
  are counted and named as not sent.
- **For people, an entry has only what planning needs.** That is a number, a period or days, a state and the name of a skill. Any other field
  makes the request invalid. It is refused before anything is stored, and the answer and the log do not repeat it.
- **An administrator matches a number with a member.** Nothing is guessed from names. In one system a number means one member.
- **An entry from outside never changes our own plan.** It stands beside shifts, leave, requests and qualifications. When it does not
  fit, a planner decides, and nobody decides about the own entry.
- **Undecided, it only takes away.** Somebody who is away outside gets no work until a planner ignores the entry. They are not
  on duty in the messages either, and sharing a position ends (ADR-0074). A certificate that is missing or over outside makes
  our own proof not count. A certificate that exists only outside counts after a planner accepted it. Somebody who is there by
  the outside system stays on leave here.
- **Both adapters are made up.** The ledger is a file. A real system needs a decision of its own.

## Alternatives Considered

### Alternative 1: Send the work order as one document
- **Pros**: One number and one state.
- **Cons**: One wrong cost centre holds back everything, and a repetition can book the other lines again.
- **Why not**: The lines have to be refused and repeated alone.

### Alternative 2: Let the system for people write into leave and qualifications
- **Pros**: One place for all absences.
- **Cons**: A wrong or late message would delete what a planner decided, and nobody could see where it came from.
- **Why not**: Our own plan is what people agreed on here.

### Alternative 3: Accept unknown fields and drop them
- **Pros**: The outside system can send its usual records.
- **Cons**: Health data would arrive with every message, and could reach a log or a stored copy.
- **Why not**: What must not be here should not be sent. A refusal makes the other side change its export.

## Consequences

### Positive
- A refused line, a lost answer or a second worker makes no second expense.
- A wrong message about a person can cost time but cannot send somebody without a valid proof.

### Negative
- An outside certificate helps only after a planner looked at it.
- Entries are compared when they arrive. A shift or a leave that is planned later opens no review, but the time stays blocked.
- Removing a match, and clearing the personal data of a member, deletes the periods and certificates from outside and every
  entry of the inbox about this number in the same source system, whatever its state. Other entries stay. After a new match the
  outside system has to send again, and the same version then counts as new.
- An entry whose number is matched with nobody at that moment cannot be linked to a person. It stays in the inbox.
- The way back to the version before stops while there are lines in a ledger, matched people, entries about people, or connections
  for costs or people. They have to be removed by hand first.

### Risks
- A real ledger that does not know the key of a sending could book twice after a lost answer. Its adapter has to check this.
- Somebody can still write a detail into the number of a record. The number is stored, but never shown to planners.
