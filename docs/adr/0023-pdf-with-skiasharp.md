# ADR-0023: PDF files drawn with SkiaSharp and bundled Noto Sans

**Date**: 2026-12-25
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

A work order can be downloaded as a PDF and sent by mail. ProteoFM is open source, and organizations of any size and
kind run it, public ones too. The package that writes the PDF must allow that without a fee or a declaration by the
operator. It has to run in the Alpine container, which has no fonts, and show every letter of the five languages.

## Decision

- SkiaSharp 4.159.0 (MIT) writes the PDF with its own PDF backend. The project already uses it for thumbnails, so no
  package is added to the product, and its native library already runs in the container.
- Noto Sans 2.015 Regular and Bold (SIL Open Font License 1.1) are embedded in `ProteoFM.Modules`, with the licence text
  beside them. The container needs no font package, and the page looks the same everywhere.
- `PdfPages` breaks lines and pages. `WorkOrderPdf` says what stands on the page.
- The PDF is made from the present state each time and is not stored. For mail, the outbox event carries only ids. The
  worker checks again that the recipient sees the work, and writes the PDF in the language of the recipient.
- The internal note, the message to the requester, the reason for a hold and the review note are not on the page,
  because a file can be passed on to anybody.
- The tests read the PDF with PdfPig 0.1.16 (Apache-2.0). It is not part of the product.

## Alternatives Considered

### Alternative 1: QuestPDF 2026.9.2
- **Pros**: Tables, headers and page breaks are ready to use.
- **Cons**: The free Community licence has a limit of yearly revenue and leaves out public and publicly traded
  organizations.
- **Why not**: Many operators of ProteoFM would need a paid licence.

### Alternative 2: PDFsharp and MigraDoc
- **Pros**: Paragraphs and tables, written in C# alone.
- **Cons**: Since 6.5.0 the licence is AGPL-3.0 or commercial. The last version under MIT is 6.2.4.
- **Why not**: The AGPL would bind the whole product, and the MIT line gets no more corrections.

### Alternative 3: Print the page with a browser without a window
- **Pros**: The layout is HTML and CSS.
- **Cons**: A browser adds hundreds of megabytes to the image, much memory, and a program that needs frequent updates.
- **Why not**: Too much for one page of text.

## Consequences

### Positive
- No new package in the product, and no licence that depends on who runs it.
- The text of the PDF can be selected and searched.

### Negative
- Line and page breaks are our own code. A table with borders or a picture needs more of it.
- SkiaSharp embeds the whole font, so even a short PDF has about 460 KB.

### Risks
- Noto Sans covers Latin, Greek and Cyrillic. Emoji and letters of other scripts appear as empty boxes. Another script
  needs another font, and Arabic or Hebrew also needs text shaping.
- The PDF has no tags for screen readers. The page of the work order in the application stays the accessible form.
