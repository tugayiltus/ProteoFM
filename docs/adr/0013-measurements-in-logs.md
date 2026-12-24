# ADR-0013: Measurements as log lines

**Date**: 2026-12-25
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Operators have to see the time and failures of the API, the age of events, failed messages and late work. They must be able to follow one request, and no private data may be in the logs.

## Decision

The API writes one line for each request: method, route pattern, status, milliseconds and trace. The pattern replaces the address, which can hold codes and identifiers. The worker writes once a minute how many events wait, how old the oldest is, how late the most overdue is and how many have no attempts left; the line is a warning when an event is set aside or five minutes late. Audit events and outbox events store the trace of the request that caused them.

Implemented in `4f35cf4`.

## Alternatives Considered

### Alternative 1: OpenTelemetry with a collector
- **Pros**: Graphs, alarms, a standard
- **Cons**: At least one more server for each installation
- **Why not**: Nothing reads the data yet. .NET can export the same values later

### Alternative 2: An endpoint for Prometheus
- **Pros**: Easy to read by machine
- **Cons**: Another address to protect, and a server to read it
- **Why not**: Same reason

## Consequences

### Positive
- Works with `docker compose logs` alone.
- A trace leads from a log line to the audit of the organization.

### Negative
- No graphs and no alarms by themselves.

### Risks
- Late work is seen only when somebody or something reads the logs.

## Verification

- Tests check the lines and that identifiers and codes are missing. The deployment test stops the database, checks the answer and the recovery, and searches all logs for private data.
