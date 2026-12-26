# ADR-0036: Versioned procedures with rules of their own

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

A work order template only fills in the fields of a new work order. Checklists, measurements and evidence need more:
ordered questions, conditions between them, limits, and a proof of what was asked at the time. A change to a procedure
must not change work that is already open. A preview must ask the same questions as the real work, and it must not leave
anything behind.

## Decision

The module `Procedures` holds the definition of a procedure and its rules as code without a database, a clock or a
network. The library around them stores drafts and versions and uses these rules. The work order template stays the simple
prefill that it is.

**Definition.** A procedure has sections with ordered fields. Sections, fields and options have ids that stay the same in
all versions. Every field belongs to one part of the work: start, work or hand-over. There are fifteen types, each with
its own class, so a number cannot be without its unit and a choice cannot be without its options. Passed/failed is a
ready-made single choice with known option ids and not a type.

**Limits and expected range.** The limits of a number or a score say what can be entered. A value outside them is a
mistake and is refused. A reading that is only unusual has to be recorded, because it is the finding. So both types have an
optional expected range inside the limits. The evaluation says for each field whether its answer lies outside that range,
without making the answer wrong, and a condition can ask for it.

**Check.** `ProcedureCheck` returns every fault with its field. A comparison that no allowed answer can fulfil is a fault
too. `CheckedProcedure` can only be made from a definition without faults, and a `ProcedureVersion` can only be made from a
`CheckedProcedure`. None of them can change. The size of a definition is limited, also the depth of its conditions.

**Publishing.** `ProcedurePublishing` adds what counts only at that moment: the length of the whole definition, and that the
file storage takes every allowed kind of file. The kinds come from outside, so the rules do not know the storage. The
library passes `FileKinds.Storable`, the same list that an upload is held against. A stored version is not held against these
rules again.

**Conditions.** A condition refers only to fields that come earlier in the order and that belong to the same or an earlier
part of the work. That alone excludes loops; a loop is still named as such, because the person has to see which fields are
part of it. There is no "not": a comparison with a missing answer never holds, and its opposite would then hold for a
question that nobody has answered.

**Evaluation.** `ProcedureEvaluator` goes through the fields once. It takes a checked procedure and answers, and returns
for each field whether it is visible, whether it is required, and what is wrong with its answer. Only a right answer of a
visible field counts in later conditions. A hidden field is never required, and its old answer has no effect. The function
has no way to learn whether a preview or real work calls it.

**Storage.** `ProcedureJson` writes one JSON document with a format number. The reader refuses an unknown format, type or
property, a repeated property and a missing value. A draft can be stored with faults. Only a draft that could not be
written, stored or read again is refused before saving, with the same kind of faults. PostgreSQL sorts the properties
of `jsonb`, so the reader does not depend on their order.

**Library.** `org.procedures` holds a code that is unique in the organization, so two procedures with the same title can be
told apart, with the texts and marks that a person searches by, and the one draft. Its `version` protects all of them against
overwriting. `org.procedure_versions` holds what was published: the title and the description of that moment and the
definition. The application and its database role can add and read a version, and nothing else. A procedure is archived and
never deleted. A copy starts as the draft of a new procedure and has no link to its
source. Whoever manages the lists of the organization writes the library, as with the templates. Whoever plans work reads
it, and a procedure without a published version does not exist for them.

**Interface.** The API takes and gives a definition with the types of this module, and refuses unknown properties of them as
the stored format does. A preview sends its answers with the request. It reads the procedure, calls the evaluation and
writes nothing.

**Sound.** The storage takes MP3, MP4, Ogg and WAV as files of the work. `SoundKind` finds the kind from the content, and the
name and the header of the sender do not count. A container with anything but sound in it is refused. The scanner, the limit
for the size and the delivery as a download are the same as for every other file.

**Circles.** `TemplateLinks` finds out whether a failed step can lead back to its own template, over any number of steps.

## Alternatives Considered

### Alternative 1: Extend the work order template
- **Pros**: No new module and one kind of template for people to learn.
- **Cons**: A template is changed in place, and open work would need a copy of it.
- **Why not**: Versions and conditions would burden every simple prefill, and existing templates would have to be converted.

### Alternative 2: One table each for sections, fields, options and conditions
- **Pros**: The database checks references, and single fields can be queried.
- **Cons**: Publishing copies many rows in several tables, and each new type of field needs a migration.
- **Why not**: A version is always read and written as a whole. The answers are a different matter: they are searched and
  reported on, so they get tables of their own.

### Alternative 3: JSON Schema with a library for its checks
- **Pros**: A known standard with tools for many languages.
- **Cons**: It has no order, no parts of the work and no hidden answers. These would need extensions of our own.
- **Why not**: The rules that matter most would still be our own code, next to a new dependency.

### Alternative 4: Conditions as text in an expression language
- **Pros**: Every rule can be written.
- **Cons**: It needs a parser with limits against misuse, and a form for people who do not write code.
- **Why not**: A tree of a few comparisons covers the known cases, and it can be checked completely before publishing.

## Consequences

### Positive
- Preview and real work use the same function, so they cannot differ.
- All rules are tested without a database.
- An open work order that keeps its version keeps its questions.

### Negative
- An older installation refuses a definition with a newer property or type. That is intended, but it means that a
  definition only moves to an installation of the same or a later release.
- A person who wants "everything except this option" has to list the other options.
- The web client gets the result from the server. It has no copy of the rules, so conditions need a connection until
  offline work is decided.

### Risks
- **A stricter rule or a smaller limit makes published versions unreadable**, because they are checked again when they are
  read. A new rule for publishing belongs into `ProcedurePublishing`.
- The names of the types and properties are the storage format. Renaming a class is safe, renaming a property is not.
