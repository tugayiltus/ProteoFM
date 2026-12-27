# ADR-0062: Messages are numbered, and the live way carries only signals

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Members of an organization want to talk to each other, one to one and in a department. The comments of work
belong to the work and to its rights, so they are no place for this. A message must not get lost or arrive twice
when the connection breaks, and whoever leaves the organization or the department must lose the history, the live connection
and the files at once.

The installation has one API behind Caddy, a worker and PostgreSQL. It has no message broker and no code for a live
connection yet.

## Decision

**A conversation has numbered messages.** A message takes the next number of its conversation under a lock on the row of the
conversation, and a unique index stands behind it. So the numbers have no gap and no repeat. A client keeps its last number
and asks for what follows it. Sending needs an `Idempotency-Key`: a repeat stores nothing and answers with the address of the
message that exists.

**The live way is server-sent events, and it carries only signals.** `GET /messages/live` says where each conversation stands,
that a conversation is closed, that the connection still works, and that it has ended. It never carries text. The client gets
the text with an ordinary request, which checks the rights as always. A signal that gets lost costs nothing, because the next
one names the latest number.

**Each connection looks at the database every two seconds.** It reads the session, the membership and the conversations again
in a transaction of its own, as if it were a new request. So it sees the end of any of them by itself, also when another
process or a statement in the database caused it. An open connection is no activity, so a session still ends when nobody uses
it. A person has at most eight connections at once.

**Who takes part is asked, not stored.** A department conversation belongs to the active members of an active department at
that moment. One query says it for the history, the live way, the files and the notifications. Messages are for the staff:
a role that sees work orders. Whoever joins a department sees its earlier messages, so a new shift can go on where the last
one stopped. When one of two people leaves, the other one keeps the history, but nobody writes into it any more.

**A link to work gives no right.** A message can name work that its author sees. A reader who may not see that work learns
only that there is a link. The comments of the work are not copied into a conversation, and messages not into the work.

**Notifications name the conversation only.** The outbox, the notification, the mail and the log hold identifiers, never text.
The worker has no right on the table of messages, so it could not send one. The rights are checked again at the delivery, in
the list and before the mail (ADR-0021). A person has one notification for a message, and the mention wins. While one
notification about a conversation is unread, further ordinary messages add none. The person chooses all messages, direct ones,
mentions or none, can mute a conversation, and chooses for each kind whether it also comes by mail.

**Connected and on duty are two facts.** A live connection leaves a sign every twenty seconds, and after ninety seconds without
one the person counts as not connected. The duty comes only from shifts and absences. Without a shift it is unknown. A reason
for an absence is not shown.

**Files go through the files module.** A photo, a sound or a PDF waits for its message like the photo of a form for its
request, for at most one day. It is scanned like any other file, and nobody opens it before.

**When personal data is cleared, the messages stay (ADR-0025).** They are the history of others too, and their author gets the
neutral name. What only served the person goes: the marks of what they read and muted, their sign of a connection, and files
that were never sent with a message. What people wrote about themselves in a text is not searched, as with comments.

**Purchases connect later.** Suppliers (S2) and purchases (S3) do not exist yet, so nothing here guesses their tables. A
letter to a supplier will be a record of its own beside the purchase, with its own approval before it is sent. It is never a
conversation: a conversation has only members, so nobody outside can see one.

## Alternatives Considered

### Alternative 1: WebSocket

- **Pros**: Both directions on one connection, and less overhead for each message.
- **Cons**: The rights, limits, keys and errors of the API would need a second form for frames. The browser does not connect
  again by itself, and a WebSocket does not send the token against forged requests.
- **Why not**: Only one direction is needed. Sending is an ordinary request that already has all of this.

### Alternative 2: Polling by the client

- **Pros**: Nothing stays open, and no new code on the server.
- **Cons**: Every window asks again and again with full requests. A short pause costs much, a long one is not live. The end of
  a membership shows up only with the next question.
- **Why not**: The same look at the database happens inside the server, with one query and without a new request each time.
  Polling still works as the way back, because the numbers are the same.

### Alternative 3: A message broker, or `LISTEN` and `NOTIFY` of PostgreSQL

- **Pros**: A signal without a pause, and no look when nothing happens.
- **Cons**: A broker is another container to run and to secure. `NOTIFY` needs a connection for listening and does not tell
  about the end of a session or a membership, so the regular look has to stay.
- **Why not**: Two seconds are enough for people. `NOTIFY` can wake the look earlier later on, without a change for clients.

### Alternative 4: The text on the live way

- **Pros**: One request less for each message.
- **Cons**: A text that was sent cannot be taken back, and order and completeness would have to be right on two ways.
- **Why not**: Signals keep one way to the text, with one check of the rights.

## Consequences

### Positive

- No new container and no new package. Caddy passes server-sent events on at once.
- The end of an access has one rule, and nobody has to remember to close something.

### Negative

- Each open window costs one small query every two seconds.
- A signal comes up to two seconds late.

### Risks

- With several thousand open windows the queries become many. Then `NOTIFY` wakes the look, and its interval grows.
- A download that has begun goes on to its end after the access was taken away. The next one is refused.
- The migration cannot be taken back while there is a message. The way back stops with a reason and changes nothing.

## Amendment 2026-12-27

A limit to kinds of work (ADR-0054) also counts for the link. A member who does not see the kind learns only that there is
a link, and cannot link such work. The limit, the zones and the leave change nothing in who may write to whom.
