# ADR-0012: One API contract with stable codes

**Date**: 2026-12-24
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The web client, and later the phone applications, depend on the API. Phones send requests again when the connection fails, and two people can change the same thing.

## Decision

The API creates its OpenAPI document. `tools/api-types.sh` stores it and the types of the client, and the gate fails when they are old. Addresses are `/api/v1/orgs/{orgId}/…`. Errors are problem details with a `code`. A request can carry an `Idempotency-Key`; a repeat gets 409 `idempotency.replayed` with the address of the first result, and other content under the same key gets 422 `idempotency.mismatch`. Changes name the version they are based on; an old one gets 409 `version.conflict`.

Implemented in `8c73283`.

## Alternatives Considered

### Alternative 1: GraphQL
- **Pros**: Clients choose their fields
- **Cons**: Limits, caching and permissions are harder
- **Why not**: The screens are known

### Alternative 2: Return the first answer again for a repeat
- **Pros**: Easier for clients
- **Cons**: Whole answers have to be stored, with personal data
- **Why not**: An address is enough

## Consequences

### Positive
- A repeated request does nothing twice.
- No change is lost silently.

### Negative
- Clients have to handle the conflict answers.

### Risks
- Old idempotency records are not removed yet.

## Verification

- Integration tests for repeats, parallel repeats and old versions; `docs/reference/errors.md` is compared with the client by a test.

## Amendment 2026-12-26

The naming scan checks the style of JSON fields, API addresses and codes. Old clients stay protected by the comparison
with `tests/openapi-baseline.json` (ADR-0028).
