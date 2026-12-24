# ADR-0001: Several identity providers inside the application

**Date**: 2026-12-24
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

An organization can use local accounts, several LDAP or Active Directory servers and several OpenID Connect providers at the same time. People change between them, and an outage of one provider must not lock out the others. Each organization manages its own providers.

## Decision

ProteoFM handles identity itself: ASP.NET Core Identity for local accounts, one adapter for LDAP and one for OpenID Connect, configured for each organization in the database. A domain or an address only suggests a provider; it never grants membership. An external identity is known by provider and permanent subject, and connecting it to an account needs an administrator or the signed-in owner of the account. A provider can be switched on only after a test of exactly that configuration revision has passed. Credentials refused by one provider are never tried at another. Each organization keeps at least one local emergency administrator, which a database trigger enforces.

Implemented in `4689d26` and `cc7b454`.

## Alternatives Considered

### Alternative 1: Keycloak or another identity server
- **Pros**: Ready-made protocols and administration screens
- **Cons**: A second product with its own database, upgrades, roles and tenant model
- **Why not**: Membership, roles and audit would live in two places that have to agree

### Alternative 2: One provider for each installation
- **Pros**: Much simpler settings and sign-in screen
- **Cons**: An organization could not move between providers or use two
- **Why not**: The specification asks for several at once

### Alternative 3: Join accounts by equal email address
- **Pros**: No approval step
- **Cons**: Whoever controls the address at any provider takes over the account
- **Why not**: It is a known way to take over accounts

## Consequences

### Positive
- One model for membership, roles, audit and sessions.
- The sign-in survives the outage of a provider.

### Negative
- ProteoFM owns security-relevant protocol code and has to keep it current.

### Risks
- Behaviour of real providers can differ from the test servers. Live Active Directory and Entra ID have not been tested; `docs/execution-progress.md` lists this.

## Verification

- Integration tests run two LDAP and two OpenID Connect servers side by side, including replayed callbacks, changed configurations and refused credentials.
