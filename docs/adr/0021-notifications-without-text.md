# ADR-0021: Notifications store no text and check the right each time

**Date**: 2026-12-25
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

People are told about work in the app and by mail. The outbox delivers later than the change, and a list is read days
later. In between, somebody can lose the right to see the work, the title can change, and the person can choose another
language. A text written at the time of the event would show what the person may not see any more, in the wrong
language. The change landed with commit `88c07dd`.

## Decision

- A notification keeps the person, the kind, the work, whoever caused it and the times. It keeps no title, number or
  sentence. The event in the outbox carries identifiers only.
- The right to see the work is checked three times: when the worker makes the notification, when the list is read, and
  before the mail is written. Preferences are checked at the delivery and before the mail.
- Without the right, the delivery makes nothing and the mail is not sent. A notification that exists already stays in
  the list with its kind and times, without name, number, title or link.
- The client writes the sentence from the kind, in the language of the reader. The mail takes its sentence from
  `notification-mails.json` when it is written.
- A decision about a request is read with the rule of the portal, which shows people their own requests. As in the
  portal, the name of the person who decided is left out.
- Without a planner at the site, everybody who may manage work there is told in place of the planners.

## Alternatives Considered

### Alternative 1: Store the finished text with the notification
- **Pros**: The list needs no other table, and it shows what was true at the time of the event.
- **Cons**: The text stays readable after the right is gone, it has one language, and personal data is kept twice.
- **Why not**: A lost right has to hide the text at once.

### Alternative 2: Check the right only when the event is recorded
- **Pros**: One check, and the worker needs no rule about access.
- **Cons**: A right that ends before the delivery or before the mail is not noticed.
- **Why not**: A mail cannot be taken back.

### Alternative 3: Delete the notifications of a person who loses the right
- **Pros**: Reading needs no check.
- **Cons**: Every change of roles, teams and assignments has to find and delete rows.
- **Why not**: One forgotten place would show the text of work that is closed to the person.

## Consequences

### Positive
- A lost right takes effect in the list with the next request, and in every mail that is not written yet.
- A new title or another language needs no change of stored rows.

### Negative
- Each page of the list also reads the work, the requests and the names.
- The list shows the title of today, not the one at the time of the event.
- A row without title can puzzle a person who lost the right.

### Risks
- A new kind that a requester reads in the portal has to be added to `NotificationAccess.IsForRequester`. Otherwise it
  is checked with the rule for work orders, and requesters never get it.
- A mail that was sent already keeps its title.
