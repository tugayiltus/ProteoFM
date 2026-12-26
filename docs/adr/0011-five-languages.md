# ADR-0011: Five languages from the start

**Date**: 2026-12-24
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

People on site work in their own language. Adding languages later means searching all code for text.

## Decision

English is the source. Turkish, German, French and Spanish are complete before a card is done. The client uses i18next with one file for each language and typed keys. The API sends codes and never sentences; the client translates them. Mail texts are in the worker. Each person chooses a language and a time zone, and all times are stored in UTC.

Implemented in `c2b9228`.

## Alternatives Considered

### Alternative 1: English first, others later
- **Pros**: Faster at the start
- **Cons**: Layouts and texts have to be done again
- **Why not**: The specification requires five

### Alternative 2: Texts from the API
- **Pros**: One place for texts
- **Cons**: The API would need the language for each request, and other clients would parse sentences
- **Why not**: Codes are stable, sentences are not

## Consequences

### Positive
- A missing or extra key fails a test.

### Negative
- Each new text is written five times.

### Risks
- Nobody whose first language it is has checked the German, French and Spanish texts.

## Verification

- `web/src/i18n/i18n.test.ts` compares keys and placeholders; browser tests open pages in all five languages.

## Amendment 2026-12-26

ESLint refuses a text that is fixed in a component, and the naming scan checks the translation keys (ADR-0028).
