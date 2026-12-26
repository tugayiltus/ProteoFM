# ADR-0025: Each organization clears its own personal data, and only the person closes the account

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

One account can belong to several organizations. A person can want three different things: to leave one organization, to
stop using the account, or to have personal data deleted. Work orders, evidence and the audit trail name people, and an
organization can need them after the person has left. How long it must keep them differs, and the product cannot know it.
An organization can also run its own identity provider, and other organizations have no reason to trust that provider.

## Decision

- Leaving, closing the account and asking for deletion are three operations with an address each. None starts another.
- A request about personal data belongs to one organization. Somebody with `ManagePersonalData` there decides it with a
  reason, but never the own request. Creating a request changes no other data.
- An approval clears the personal fields of that organization in the transaction of the decision, or when the membership
  ends if the person is still a member. The name becomes `#` and the last eight characters of an id. Rows that point to
  the membership stay. The name and address of the account go only when it is closed and no organization needs them.
- The request lists each field as cleared, pending or kept, with the cause.
- A person confirms with the password and the second factor. After a sign-in at a provider the server uses the time when
  the person was last asked, at most ten minutes ago: `auth_time` of the validated ID token, or the check of the password
  in a directory. A new session alone proves nothing. A separate challenge with `prompt=login` and `max_age=0` renews it.
- A provider can close an account only when it has no password here and no membership elsewhere, active or ended. The
  refusal is the same as for a sign-in that is too old, so it says nothing about other organizations.
- Closing also withdraws the open requests to join and clears name and address on all of them. The person finds the own
  requests through a policy that only reads. A trigger refuses a membership or a request to join for a closed account and
  locks the account while it looks.
- How long data is kept is a text of the organization. The product states no period and makes no legal statement.

The parts are in the commits `9733395`, `bc427d9`, `ce56acc` and `638e5a5`.

## Alternatives Considered

### Alternative 1: Delete the account and everything that names it
- **Pros**: Simple to explain, and nothing personal is left.
- **Cons**: Breaks the work history and the evidence of other people, and one organization would decide for all.
- **Why not**: It destroys records that others need.

### Alternative 2: One button that leaves, closes and deletes
- **Pros**: One step for the person.
- **Cons**: A person who only changes the employer would lose the access to every other organization.
- **Why not**: The three wishes have different effects, and two of them cannot be undone.

### Alternative 3: Clear the data by a job after a fixed time
- **Pros**: No decision by a person.
- **Cons**: The product would have to know a period that is right for each organization.
- **Why not**: That is a legal judgement, which the organization makes.

### Alternative 4: A function with the rights of the owner that withdraws all requests to join
- **Pros**: One statement for all organizations.
- **Cons**: It changes rows of other organizations past their policies, without their lock and audit trail.
- **Why not**: A policy that only reads the own rows is narrower, and each change stays inside its organization.

## Consequences

### Positive
- No organization can end the access to another one or learn about it.
- Repeated and parallel requests and decisions count once.
- A closed account stays closed, also when an approval arrives at the same moment.

### Negative
- After an approval, data can wait until the membership ends or the account is closed. The page says so.
- A provider that sends no `auth_time` cannot confirm a person. Such a person needs a password here.
- An approved correction changes nothing by itself. An administrator still corrects the record.

### Risks
- Free text, photos and files can still name a person. They count as evidence of the work and are not searched.
- A closed or cleared account cannot be restored.
- Who can no longer sign in has to ask the organization directly.
