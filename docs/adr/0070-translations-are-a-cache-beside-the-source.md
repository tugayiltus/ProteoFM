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
  sensitivity again. After the call it holds the work and the translation and reads them once more. It drops the answer when the text,
  its author or its permission changed. After a failure the original stays, and whoever reads the source can ask again.
- Codes, numbers with their units, addresses and the names of people, sites, places and assets are replaced by marks before the call. A
  translation that lost, repeated, invented or changed one is refused. For this the values are read out of both whole texts in the same
  way and compared exactly, with signs, separators and units, in any order. The answer of the server and the text of a reviewer pass
  the same check. Only terms of the glossary are left out, because a person may inflect them.
- Clearing a person deletes the translations of all work that the person created, handed in in any round, commented on or changed, with
  the translations of every comment on it. The audit events name who handed in an earlier round. The sources stay.
- `RequireApprovedTranslationAsync` refuses a step that rests on a critical text whose translation nobody approved. An
  approval is for one exact source text and glossary version.

These readings of the requirement are part of the decision:

- The product has no mark for safety in a procedure, so every published procedure counts as a safety instruction.
- Sensitive means: a sensitive category, an incident, or a type of work that a limit hides from at least one member. What is not known
  to be open counts as sensitive.
- An instruction is sensitive as soon as one use of any version of its procedure is: its own kind of work, a template, a revision of a
  maintenance plan, work with it as a form or a last control, and every use of a procedure that names it as its last control. A
  template is sensitive as soon as work from it is.
- A program and an inspection without work have no category and no kind of work, and a rule names no procedure. These uses cannot be
  sensitive, so they decide nothing.
- A number in the way of another language counts as changed: `1,5` for `1.5` is refused, and so is `5%` for `5 %`.
- A reader whose language is no target reads the original. That is what was published, so it needs no approval.
- Until its approval, a translation that needs one is not shown at all. The reader sees the original and why.
- A new version of the glossary also ends approved translations.
- Answers, signatures and other evidence are no source kind. They are never translated.
- A name counts as a whole, as it is written in its record. Shorter forms belong into the glossary.
- Mails keep the original title.
- After the end of a trial that leaves people reading only (ADR-0039), they still read the translations that are
  stored, but nothing new is requested, and the worker drops what still waits instead of sending it. Nobody could turn the
  sending off any more.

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
- A new translation has to be asked for when a person hands in the same report again.
- A phrase with a digit in it, such as `2-year`, stays in the source language.
- A person has to approve each part of a procedure, again after every new version.

### Risks
- A machine translation can be wrong although every code and number is there. Everything that it wrote is marked as such.
- Words for a number or a sign, such as `minus five`, and units outside the list of `ProtectedText` are not compared.
- A template can change in the moment in which its answer is stored. The answer then belongs to the old text, and nobody reads it.
- No step calls the approval check yet. Work permits have to call it when they come, and permit texts and messages have to
  join the list of kinds.

## Amendment 2026-12-27: vendors

A person of a vendor (ADR-0063) reads, asks for, retries and reviews no translation. The portal shows the original. The API
refuses these addresses, and the policy `not_for_vendors` on the three tables says the same without the API.
