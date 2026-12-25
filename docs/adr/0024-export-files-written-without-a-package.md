# ADR-0024: Export files written without a package

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

A report of work can be downloaded as CSV and as XLSX. The XLSX needs text, numbers and dates in cells of the right
type, and a second sheet that states the filters. It needs no charts, formulas, merged cells or reading of files.
Titles and names come from users, so a cell must never run as a formula. The product is open source, so a package has
to allow that use, also for people who host the product for others.

## Decision

- `XlsxFile` writes the file with `ZipArchive` and `XmlWriter` from .NET. It writes six kinds of parts: the content
  types, the relations, the workbook, its relations, the styles and one part for each sheet.
- Text goes into cells of the type `inlineStr`, so a program shows it and never computes it. Characters that XML
  cannot hold are left out.
- `CsvFile` writes UTF-8 with a byte order mark and semicolons. CSV has no types, so text that begins like a formula
  gets an apostrophe in front.
- Both files hold the local time of the site, with a column for its time zone.
- A file holds at most 10,000 records. A larger one is refused with `report.export_too_large` and is not cut.

## Alternatives Considered

### Alternative 1: DocumentFormat.OpenXml
- **Pros**: The official library for the format, with a licence that allows this use (MIT).
- **Cons**: A large package for a table without formatting. The code would still name each part by hand.
- **Why not**: It saves little for two plain sheets and has to be kept up to date.

### Alternative 2: ClosedXML
- **Pros**: Short code, and an MIT licence.
- **Cons**: It brings several more packages, among them some for fonts, and keeps the whole workbook in memory.
- **Why not**: Its strengths, such as formats and formulas, are not needed here.

### Alternative 3: Only CSV
- **Pros**: The simplest code.
- **Cons**: No types, no second sheet for the filters.
- **Why not**: The product promises both kinds of file.

## Consequences

### Positive
- No new package, licence or security notice to follow.
- The tests check each part of the file directly.

### Negative
- The project keeps the code of a small part of the format itself.
- A file is built in memory. The limit of 10,000 records keeps it small.

### Risks
- A spreadsheet program may be stricter than the tests. Before a release, a file has to be opened once in the common
  programs.
- When charts or formats are asked for, this decision has to be looked at again.
