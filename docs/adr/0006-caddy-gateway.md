# ADR-0006: Caddy as the only entrance

**Date**: 2026-12-25
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The product needs TLS, security headers, limits for floods and one origin for the web client and the API. A small installation should not manage certificates by hand.

## Decision

Caddy 2.11 is the only container with public ports. It gets and renews certificates, serves the web client and passes `/api` on. Its image is built with the module `mholt/caddy-ratelimit` at a fixed version. The API accepts the client address only from the network of the gateway. The ports are published on IPv4 only, because Docker replaces IPv6 addresses by its own when the network has no IPv6, and all those clients would share one limit.

Implemented in `7164540` and `d0961ff`.

## Alternatives Considered

### Alternative 1: Nginx
- **Pros**: Very common
- **Cons**: Certificates need another tool, limits by address only
- **Why not**: More parts for the same result

### Alternative 2: Traefik
- **Pros**: Certificates and limits built in
- **Cons**: Does not serve files, and usually reads the Docker socket
- **Why not**: It would need a second server for the web client

### Alternative 3: Kestrel alone
- **Pros**: One container less
- **Cons**: Certificates and static files in the API process
- **Why not**: The API would face the network directly

## Consequences

### Positive
- Certificates renew by themselves.
- The web client and the API share one origin, so no CORS.

### Negative
- Our own build of Caddy has to follow its releases.
- Clients that have IPv6 only cannot connect. Do not publish an AAAA record.

### Risks
- The rate limit module is young (0.1.0). The limits of the API for passwords do not depend on it.

## Verification

- `tools/test-deployment.sh` checks headers, redirects, published ports, the limit and other spellings of the limited addresses.

## Amendment 2026-12-26

The gateway answers `/assets/…` with a file only when the address has a file ending. Before, a reload of the page of an
asset, such as `/assets/new`, ended with 404, because the built files stand under the same path. Old addresses are not
redirected here but in the client (ADR-0028).
