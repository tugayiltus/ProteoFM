# ADR-0028: English technical contract, and old links that keep working

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Drafts of the product had Turkish addresses. Code, addresses, database, JSON fields, codes, logs and technical documents
are English today, but only by agreement. Nothing stopped a Turkish name or a second list of addresses. People may still
hold old links: printed QR codes, invitations and bookmarks.

## Decision

- `web/src/routeManifest.ts` names every address of the client. `routes.test.tsx` compares it with the routes, with the
  headings of `docs/reference/screens.md`, and with every link in the client and the server.
- `web/src/oldAddresses.ts` is the table of old and new addresses. The client leads an old address to its page, keeps the
  values, the query and the part behind the `#`, and replaces the entry in the history. Targets are fixed in the code.
- Pages that do not exist yet stand in the same file as planned. Their old address shows the page for an unknown address.
  A test fails as soon as such a page exists without its redirect.
- The table of the specification names only lists for some records. The pages of single work orders, assets, locations,
  requests and jobs have a redirect too, because those are what people save.
- `tools/naming-scan.mjs` reads every file that Git knows. It refuses Turkish words and letters in paths, code, comments,
  logs and technical documents, old addresses, and a wrong style of database names, codes, JSON fields, API addresses and
  translation keys. The few exceptions stand at its top, each with a reason. `tools/lint.sh` runs it, so the part `code`
  of `tools/verify.sh` does too.
- Analyzers hold what they can: `.editorconfig` the names in C#, ESLint the names in TypeScript and texts that are fixed
  in a component.
- The API had no Turkish names. The comparison with `tests/openapi-baseline.json` protects its clients (ADR-0012).

## Alternatives Considered

### Alternative 1: Redirects in the gateway
- **Pros**: An old address is answered before the client loads.
- **Cons**: A second table of addresses in another language. The gateway never sees what stands behind the `#`.
- **Why not**: The client knows its pages, and one test can compare both.

### Alternative 2: Recognize the language of every word with a package or a dictionary
- **Pros**: It would find words that nobody thought of.
- **Cons**: A new dependency, and false alarms for names and technical terms.
- **Why not**: Letters and a list of words of the trade find the likely cases in about one second.

### Alternative 3: Show the new page under the old address
- **Pros**: No redirect.
- **Cons**: Two addresses for one page, and old ones spread further through copied links.
- **Why not**: An old address should disappear from use.

## Consequences

### Positive
- A Turkish name, an old address or an undocumented page breaks the check, with file, line and reason.
- Old links work, also through the sign-in.

### Negative
- A new page needs a line in the manifest and in `screens.md`.
- Test data in Turkish needs quotation marks around it, or the scan takes it for code.

### Risks
- The scan knows only the words in its list. A Turkish word without Turkish letters that is not there passes.
- A word that is the same in both languages, such as `plan`, is not found.

## Verification

- `routes.test.tsx`, `tools/naming-scan.test.mjs`, `lintRules.test.ts`, `ContractCompatibilityTests`,
  `tools/test-deployment.sh`.
