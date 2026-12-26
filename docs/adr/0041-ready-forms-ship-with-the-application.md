# ADR-0041: Ready forms ship with the application

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

An organization that opens its library for the first time finds it empty. Many checks are nearly the same everywhere, so
people should be able to start from a ready form. A form that an organization uses must stay as it is until somebody of the
organization changes it. Two forms can have the same title, for example the service of two different pumps. A ready form must
not bring data of anybody into an organization.

## Decision

**Files in the code.** Each ready form is one file under `src/ProteoFM.Modules/Procedures/Gallery`, built into the
application. It is the same for every organization, and nobody can change it while the application runs. There is no table
for ready forms. All texts are written for this project. No form claims to fulfil a law or a standard.

**One definition, five languages.** A file holds the definition once, in the format of the library (ADR-0036), with keys in
the place of texts. Each language brings a text for each key. A missing text, an unused text and a definition with faults
stop the start of the API, so no request meets a faulty file. A unit test takes every form in every language through the
check of the publishing. The fields have the same ids in all languages.

**Code and version.** The code of a form never changes and is never given to another form. The version counts up with each
change of the file. The code, the sub sector, the kind of equipment and the description tell forms with the same title apart.

**A copy is an ordinary procedure.** It is made by the service of the library, with its right, its check of the code, its
idempotency key and its audit event. The copy takes one language, notes the code and the version of the ready form, and has
no other tie to it. The two columns can be written only when the row is made. The person sends the version that was on the
screen; when the application has another one by then, the copy is refused with `version.conflict`. A copy that the library
makes of such a procedure has no origin, because the library keeps no link to a source.

**Marks.** Sector and kind of work are those of the library. A kind of work that the organization does not use any more is
left out of the copy. The sub sector becomes a text in the chosen language. The kind of equipment stays empty in the copy,
because the asset categories belong to the organization and have no common key.

**Suggestions.** For a title the list shows the forms that share a word with it. Case and accents do not count, a word also
matches a longer one that starts with it, and a word that few forms have counts more. No outside service is asked.

## Alternatives Considered

### Alternative 1: Write the ready forms into the library of each new organization
- **Pros**: No second list and no second address.
- **Cons**: Every organization starts with procedures that nobody chose. A new form of a later release reaches nobody.
- **Why not**: The library should hold only what the organization works with.

### Alternative 2: A table that all organizations read
- **Pros**: Forms can change without a release.
- **Cons**: It needs rights and a screen for whoever maintains it, a migration for each change, and a table without an
  organization next to the row level security.
- **Why not**: Only a release changes the forms, and then a file does the same with a review and a test.

### Alternative 3: A copy that follows the ready form
- **Pros**: An organization gets improvements by itself.
- **Cons**: The questions of a check would change without anybody of the organization deciding it.
- **Why not**: The organization answers for its procedures. The noted version is enough to offer a comparison later.

## Consequences

### Positive
- A copy cannot be changed by an update of the application.
- The gallery holds nothing of an organization, so nothing can leak through it.
- A faulty form fails a unit test and does not reach a release.

### Negative
- A change of one text needs a release.
- Nobody is told that a newer version of a copied form exists. The origin only makes it possible to show that later.
- All forms are read when the application starts, and they stay in memory.

### Risks
- A form that is removed from the application leaves origins behind that name nothing. The copies work on, but the code must
  not be used again.
- Whoever changes a file and forgets the version makes two different forms look the same. The review has to look at it.
