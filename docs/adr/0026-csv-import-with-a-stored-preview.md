# ADR-0026: CSV import with a stored preview, all rows or none, and only new records

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

An organization that starts has its people, locations and assets in a spreadsheet. A file can be wrong in many rows, can
be sent twice, and can hold personal data. Between looking at a result and confirming it, rights and records can change.
The rules for each kind of record exist already in their services.

## Decision

- An import has two steps. The preview checks the whole file and stores only the result and, if no row is faulty, the
  mapped values. The apply creates every record in one transaction. One faulty row blocks the file.
- An import only adds. A code that exists already is skipped, and so is a person who is a member or invited. People get
  invitations, never accounts or memberships.
- The apply checks everything again and compares a hash of the results and of the versions of the records behind them.
  After a difference a new preview is needed.
- The same site, kind, file and mapping have one applied import. A unique index in the database keeps this true. A repeat
  gets the first result.
- The services for locations, assets and invitations create the records through a method for many records, with the rules
  they use for a single one.
- `org.import_batches` keeps the counts. `org.import_rows` keeps the values until the apply, or until the worker clears an
  old preview after a day. The file itself is never stored.
- Only values that the second check needs are stored: the name of a person is checked and not stored, and a skipped row
  keeps only its code or its email address. An apply also empties the other open previews with the same content.
- A preview can be applied for 24 hours. The apply checks this itself and does not depend on the worker.
- Values have the form that the present API uses, in every language: `true` and `false`, a point as the decimal sign, and
  dates as `2030-01-31`.
- A column without a header and without any value is ignored, because spreadsheets add them.
- A small parser of our own reads UTF-8 with commas or semicolons. A file that is not clear is refused and not guessed.
- Answers, reports and logs name rows, fields and reasons, and no value of the file. A person maps headers that are not
  known.
- `Imports:Enabled` closes new previews and applies. Records that were imported stay.

## Alternatives Considered

### Alternative 1: Send the file again for the confirmation
- **Pros**: No values wait in the database.
- **Cons**: The browser has to keep the file, and what is confirmed can differ from what was shown.
- **Why not**: The confirmation has to be about exactly the result that a person saw.

### Alternative 2: Create the good rows and report the others
- **Pros**: A large file is useful even with a few errors.
- **Cons**: Locations and assets miss their parents, and the corrected file overlaps with the first one.
- **Why not**: Nobody can say afterwards which part of a file is in the system.

### Alternative 3: A library for CSV
- **Pros**: Many formats and options without code of our own.
- **Cons**: One more package, and most of its leniency has to be switched off.
- **Why not**: The accepted format is narrow, and one small class with its own tests is enough for it.

### Alternative 4: Update existing records as well
- **Pros**: A spreadsheet can stay the place where data is kept.
- **Cons**: An old file overwrites newer work, and an empty cell can mean "unchanged" or "remove".
- **Why not**: The first version is for the start of an organization. An update needs its own decision.

## Consequences

### Positive
- A failed or repeated import leaves no half of a file and no double records.
- New rules in the services count for imports as well.

### Negative
- One wrong row stops 4,999 right ones until the file is corrected.
- The apply holds the lock of the organization for the time of the largest file.

### Risks
- Values of a preview, also addresses of people, wait in the database for up to a day. The worker can delete them and
  cannot read them. A stopped worker leaves them there longer, but nobody can apply them any more.
- The limit of files per account counts in each instance of the API, so more instances allow more files.
