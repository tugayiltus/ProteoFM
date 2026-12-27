# ADR-0070: Translations are a cache beside the source, and critical texts need a person

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

People of one organization write and read in different languages. They have to understand work that somebody wrote in
another language. The text can be sensitive, a machine can lose a number, and a wrong safety instruction can hurt somebody.
The rights of ADR-0054 hide some work, and the operator decides which hosts the installation may call (ADR-0011).
Side effects run in the worker through the outbox (ADR-0032).

## Decision

- Translation is off until the organization turns it on. It names one source language, target languages, the address of a
  server that it runs itself, a glossary with versions, whether a person reviews, and whether sensitive texts may leave.
- There is one interface for providers and one adapter. The adapter speaks the public HTTP contract of LibreTranslate. The host has to
  be in `Federation:ApprovedHosts`, the client follows no redirect, and the key is stored encrypted for one organization and
  one address. It is removed when the address changes.
- `org.translations` is a cache. Its key is the organization, the kind and id of the source, the part, the SHA-256 of the source text, the
  language and the version of the glossary. The source is never changed.
- Each reading asks for the right to the source first. A lost right therefore closes the cache at once.
- The kinds stand in one place, `TranslationKind`: work and requests, reports of work, comments, templates, notices and
  instructions. A notice keeps no text, so it takes the title of its work.
- Only the worker calls the server, with ten seconds for a call and three calls. Before each call it reads the settings, the source and its
  sensitivity again. After a failure the original stays, and whoever reads the source can ask again.
- Codes, numbers with their units, addresses and the names of people, sites, places and assets are replaced by marks before the call. A
  translation that lost, repeated or invented one is refused. A correction by a person has to keep them too.
- `RequireApprovedTranslationAsync` refuses a step that rests on a critical text whose translation nobody approved. An
  approval is for one exact source text and glossary version.

These readings of the requirement are part of the decision:

- The product has no mark for safety in a procedure, so every published procedure counts as a safety instruction.
- Sensitive means: a sensitive category, an incident, or a type of work that a limit hides from at least one member.
- A reader whose language is no target reads the original. That is what was published, so it needs no approval.
- Until its approval, a translation that needs one is not shown at all. The reader sees the original and why.
- A new version of the glossary also ends approved translations.
- Answers, signatures and other evidence are no source kind. They are never translated.
- A name counts as a whole, as it is written in its record. Shorter forms belong into the glossary.
- Mails keep the original title.

## Alternatives Considered

### Alternative 1: Translate while somebody reads
- **Pros**: No waiting state, no record of open translations.
- **Cons**: A slow server blocks the page, and each reader pays for the same text again.
- **Why not**: A request must not depend on a server outside the installation.

### Alternative 2: A paid translation service
- **Pros**: Better texts in some languages, nothing to run.
- **Cons**: Every text leaves the control of the organization, and each one needs a contract and a key.
- **Why not**: The organization has to be able to keep its texts on its own servers. The interface allows another adapter.

### Alternative 3: Store the translation in the record of the source
- **Pros**: No second right to check.
- **Cons**: A translation would change the version of the source, and evidence would change after its signature.
- **Why not**: The source has to stay untouched.

## Consequences

### Positive
- One text is sent once for each language, whoever reads it.
- An old translation cannot be read after the source changed.

### Negative
- The first reader waits for the worker.
- A phrase with a digit in it, such as `2-year`, stays in the source language.
- A person has to approve each part of a procedure, again after every new version.

### Risks
- A machine translation can be wrong although every code and number is there. Everything that it wrote is marked as such.
- No step calls the approval check yet. Work permits have to call it when they come, and permit texts and messages have to
  join the list of kinds.
