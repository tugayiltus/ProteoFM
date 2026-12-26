# ADR-0037: The request catalog sits on the categories and on the field engine

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The portal asks everybody the same: a category, a place, a title and a description. A fault of a payment terminal needs
its device number, a transport needs a pickup and a destination. An organization wants to describe such services itself, and
an open request must stay readable the way it was asked, also after the form has changed. Some subjects, such as a personal
complaint, may only be read by the team that handles them.

Requests already have categories, one way to create them, and one record with the work order. The engine of ADR-0036 already
knows fields, conditions, checks and versions.

## Decision

**Categories.** `RequestCategory` stays the one category. It gets a parent, a position, a description and an icon, so the
categories form a tree. The existing operations keep their bodies. The new values have an operation of their own, so a
client that does not know them cannot clear them.

**Services.** A `RequestDefinition` is one service of the catalog and belongs to one category. It holds the only draft as
JSON of `ProcedureJson`. Publishing adds a `RequestDefinitionVersion` with a number, the title, the description and the
fields. No role of the application has the right to change or delete a version. There is no second form engine: check,
conditions and evaluation come from the module `Procedures`. The catalog allows less than the engine: every field belongs
to the start of the work, there are no pictures, and a file field takes only what a request can store. Such a field is
reported with the faults of the draft.

**Who sees a service.** A service can be limited to facilities and to departments. The limits belong to the service and not
to a version, because they answer who may ask today and not what was asked. The portal shows only the newest version of an
active service that is open to the person. It answers "not found" for everything else.

**One way to create a request.** `NewRequest` takes an optional `definitionVersionId` and `answers`. The server evaluates
them with the fields of that version and refuses an answer for a hidden or unknown field. An older version of an open
service is refused with an error of its own, because the client has to load the form again. When a category has a service
that is open to the person at that facility, a request without a form is refused there; otherwise nobody would have to fill
in a required field. There is no switch for the catalog: as long as nothing is published, the simple form works as before.

**Answers.** A `RequestAnswerSet` belongs to one work order and names its version. It holds only the values. Titles, labels
and options are read from the version, which never changes.

**Files.** A file for an answer is uploaded before the request exists. Until then it belongs to nobody but the person who
uploaded it. Creating the request ties it to the work order in the same transaction, and from then on the rules for the
photos of a request apply. A photo that was not sent goes when its owner deletes it, when it is older than a day, or when
the personal data of its owner is cleared. A person keeps at most ten of them, and an eleventh replaces the oldest one. A
form can be published with at most ten file fields, because a request takes ten photos. Answers that were sent and their
photos are treated like the title, the description and the photos of a request: they belong to the record of the work and
stay when personal data is cleared.

**Sensitive categories.** A category can be sensitive. For each facility it names the teams that may handle its requests.
The rule only takes away: to read or change such work, a person needs the rights as always and also has to be a member of
one of these teams. This counts for administrators too. The person who asked keeps the view of the portal. One condition
in the query of visible work carries the rule, so lists, search, reports, notifications and files follow it. Such work can
be given only to these teams and their members. A category can become sensitive, but never the other way round, and work does
not leave it for a category that is not. Only a person with rights for the whole organization changes the members of such a
team.

When a category becomes sensitive or changes its teams, or when a person leaves such a team, unfinished work follows in the
same transaction. A person or a team that may not handle it any more is taken off, with an entry in the history, and a
running timer of such a person stops. The change is refused when a facility with unfinished work or a waiting request would
have no active team with a member. Whoever gives a category to work holds the category for that moment, so that work cannot
slip into a category that becomes sensitive at the same time.

## Alternatives Considered

### Alternative 1: A catalog with categories of its own
- **Pros**: Free of the fields and names of today's categories.
- **Cons**: Two lists for one thing; reports, service levels and approval work with the present categories.
- **Why not**: Every request would need a mapping between the two, and the old form and the catalog would drift apart.

### Alternative 2: Copy the fields and labels into each request
- **Pros**: A request can be read without its version.
- **Cons**: The same text is stored thousands of times and can differ from what was published.
- **Why not**: A version that nobody can change gives the same proof once.

### Alternative 3: A permission for sensitive work instead of teams
- **Pros**: Fits into the table of roles.
- **Cons**: A role counts for all categories. Whoever handles complaints would also read personnel matters.
- **Why not**: The boundary runs between subjects and not between roles.

## Consequences

### Positive
- Old and new requests are one kind of record, with the same numbers, approval and reports.
- An improvement of the engine reaches the procedures and the catalog.
- A new place that reads work gets the rule for sensitive categories from the query that it has to use anyway.

### Negative
- A service cannot be limited to a person or a role, only to facilities and departments.
- Publishing the first service of a category closes the simple form for that category.
- A sensitive category needs a team in each facility before anybody can use it there.
- The last team of a facility cannot be emptied or switched off while work of a sensitive category waits there.

### Risks
- A person who may manage the teams of the whole organization can join a sensitive team. The audit trail shows it.
- A query on work orders that does not use the common one would miss the rule. The tests go through every way of reading.
- The way back of the migration opens sensitive work to all planners, because the older version does not know the mark. Take
  a backup and settle who may use the system before you go back.
