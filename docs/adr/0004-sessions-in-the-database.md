# ADR-0004: Sessions in the database, a random key in the cookie

**Date**: 2026-12-24
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Removing a person, changing a password or an order from a provider must end access at once. A session lasts at most 10 hours and ends after 8 hours without use.

## Decision

The cookie holds only a random key. It is `HttpOnly`, `Secure` and has the `__Host-` prefix. The database stores the hash of the key and the ticket. Each request reads the session and the membership again. Requests that change something also need an antiforgery token.

Implemented in `7cfd6dd`.

## Alternatives Considered

### Alternative 1: Signed tokens such as JWT
- **Pros**: No database access for each request
- **Cons**: They stay valid until they expire, or need a block list
- **Why not**: Access could not end at once

### Alternative 2: Sessions in Redis
- **Pros**: Fast, expiry built in
- **Cons**: One more server to run and secure
- **Why not**: PostgreSQL is there and fast enough

## Consequences

### Positive
- Access ends with the next request.
- A copy of the database does not contain usable cookies.

### Negative
- One small query for each request.

### Risks
- The cookie keys must survive a restart. They are in their own volume, shared by API and worker.

## Verification

- Tests for both time limits, ended membership, changed password and logout by a provider. The deployment test restarts everything and uses the same session.
