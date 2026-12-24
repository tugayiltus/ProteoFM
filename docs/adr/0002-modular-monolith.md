# ADR-0002: One modular application in three processes

**Date**: 2026-12-24
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The product has many connected areas: requests, work orders, assets, reports. One team builds and operates it, and customers should be able to run it on one server. Schema changes need rights that a web process must not have.

## Decision

All business code is in `ProteoFM.Modules`. Three programs use it: `ProteoFM.Api` for requests, `ProteoFM.Worker` for events and schedules, and `ProteoFM.Migrator` for schema changes and administration commands. The programs may reference `ProteoFM.Modules` only, never each other.

Implemented in `ec8e017` and later commits.

## Alternatives Considered

### Alternative 1: Microservices
- **Pros**: Independent releases and scaling
- **Cons**: Distributed transactions, more to deploy and to monitor
- **Why not**: No part has a load or a team of its own

### Alternative 2: One process for everything
- **Pros**: Fewest containers
- **Cons**: Background work competes with requests, and the web process would own the schema
- **Why not**: The owner role of the database must stay away from the network

## Consequences

### Positive
- A change and its events are written in one transaction.
- The web process runs without schema rights.

### Negative
- All modules are released together.

### Risks
- Modules can grow together. Architecture tests refuse forbidden references.

## Verification

- `tests/ProteoFM.ArchitectureTests` fails when a forbidden reference is added.
