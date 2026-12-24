# ADR-0003: PostgreSQL with row-level security for every organization

**Date**: 2026-12-24
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

All organizations share one installation. A forgotten filter in one query must not show data of another organization.

## Decision

One PostgreSQL 17 database holds all organizations. Every row of an organization has a `tenant_id`, and foreign keys inside an organization contain it. Entity Framework filters are the first barrier. Forced row-level security is the second: policies compare `tenant_id` with `app.tenant_id`, which `ITenantSession` sets for one transaction only. Without it there are no rows. The API and the worker use roles that own no table and cannot bypass the policies. Only the migrator uses the owner role.

Implemented in `2245363`.

## Alternatives Considered

### Alternative 1: One database for each organization
- **Pros**: Strongest separation, simple restore of one organization
- **Cons**: Migrations, connections and backups multiply
- **Why not**: Too much operation for small organizations

### Alternative 2: Filters in the application only
- **Pros**: No database policies to maintain
- **Cons**: One missing filter is a data leak
- **Why not**: The specification requires a barrier in the database

### Alternative 3: SQL Server
- **Pros**: Also has row-level security
- **Cons**: Licence cost for an open-source product
- **Why not**: PostgreSQL offers the same without a licence

## Consequences

### Positive
- A mistake in a query returns nothing instead of foreign data.
- Composite keys refuse links between organizations.

### Negative
- Every access needs a transaction with its context.
- Each new table needs grants and policies in its migration.

### Risks
- A table without a policy. A test lists all tables and fails for one that has no forced policy.

## Verification

- Integration tests query as the runtime roles, without a context, with another organization, and over reused connections.
