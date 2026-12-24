# ADR-0014: One manifest owns the brand

**Date**: 2026-12-25
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Name, descriptions and artwork appear in the client, mail, reports and documents. Copies drift apart.

## Decision

`branding/brand.json` holds the product name, the owner, the repository, the descriptions in five languages and the paths of approved artwork. Code reads the name from there or from one constant that a test compares with it. The product shows its name as text until Tugay İLTUŞ approves a logo.

Implemented in the commit that adds this record.

## Alternatives Considered

### Alternative 1: Write the name where it is needed
- **Pros**: No extra file
- **Cons**: A change has to find every copy
- **Why not**: Drift is certain

### Alternative 2: Use a draft logo now
- **Pros**: Looks more finished
- **Cons**: People would take it for the approved one
- **Why not**: The specification forbids to imply approval

## Consequences

### Positive
- One place to change the brand.

### Negative
- Text instead of a logo for now.

### Risks
- The name has not been checked for trademarks.

## Verification

- A test compares the manifest with the client and the mail texts.
