# ADR-0005: Events through an outbox table in PostgreSQL

**Date**: 2026-12-24
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

A change often has to cause something later, such as mail. The change and the event must be stored together or not at all, and a crash must not lose the event.

## Decision

Changes write their events to `platform.outbox` in the same transaction. Workers lease events with `FOR UPDATE SKIP LOCKED`, two minutes at a time, and record each consumer in `platform.outbox_deliveries`, so that a repeated event skips the consumers that have finished. A failure waits 10 seconds at first and up to one hour later. After eight attempts the event is set aside, and `dead-letters` and `retry-dead-letters` of the migrator show it and send it again.

Implemented in `8c73283`.

## Alternatives Considered

### Alternative 1: RabbitMQ or another broker
- **Pros**: Made for messages, high volume
- **Cons**: Another server, and still an outbox to join it with the database
- **Why not**: The volume does not need it

### Alternative 2: Send directly in the request
- **Pros**: Simplest code
- **Cons**: Slow requests, and a failure loses mail or sends it for a change that was rolled back
- **Why not**: Not reliable

## Consequences

### Positive
- No event is lost or sent for a change that did not happen.
- Several workers can run.

### Negative
- Workers ask the database once a second when there is nothing to do.

### Risks
- A consumer outside the database, such as mail, can run twice when a worker dies right after sending. Such consumers have to accept that.

## Verification

- Tests with two workers, a dead worker, a consumer that fails and one that succeeded before.
