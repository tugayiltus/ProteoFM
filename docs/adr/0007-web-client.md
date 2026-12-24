# ADR-0007: React with Astryx for the web client

**Date**: 2026-12-24
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The client needs many forms and tables, five languages, a phone layout and accessibility at WCAG 2.2 AA.

## Decision

React 19 with TypeScript 5.9 and Vite 8. Astryx supplies all components and the theme. React Router loads each page separately. TanStack Query holds server data; there is no global store. `openapi-typescript` creates types from the contract and `openapi-fetch` uses them. The content security policy allows inline styles, because Astryx writes its theme into style elements without a nonce. Scripts stay limited to our own files.

Implemented in `c2b9228`.

## Alternatives Considered

### Alternative 1: Blazor
- **Pros**: One language for server and client
- **Cons**: Large download or a permanent connection, fewer components
- **Why not**: Astryx is chosen, and phones on site need a fast start

### Alternative 2: Next.js
- **Pros**: Server rendering
- **Cons**: Another server process
- **Why not**: Every page is behind a sign-in, so search engines and first paint gain nothing

### Alternative 3: Own components
- **Pros**: Full control
- **Cons**: Accessibility for each one would be our work
- **Why not**: Astryx has it

## Consequences

### Positive
- A changed contract breaks the type check instead of the browser.
- Same look and keyboard behaviour on all pages.

### Negative
- Astryx is before 1.0; an update can change components. Versions are exact.

### Risks
- Inline styles weaken the policy against injected styles. React escapes text and the client renders no HTML from data.

## Verification

- Vitest, Playwright with Chromium and WebKit, and axe on every page in `web/e2e`.
