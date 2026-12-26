# ADR-0047: Prints show pictures as pixels from the image service

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The printed inspection (ADR-0042) names its photos and signatures, but whoever reads it on paper wants to see them. SkiaSharp
draws the PDF inside the API (ADR-0023). It could read the stored images itself, but only the image service decodes images
(ADR-0031): a mistake in a decoder must not run beside the data of all organizations. The print of an inspection that is
handed in also has to look the same each time.

## Decision

**The image service returns pixels.** It has one more task, `POST /prepare/print`. It takes a stored preview, turns it into
pixels on a white background and answers with the width, the height and four bytes for each pixel. The client allows sides of
up to 480 pixels and an answer that has exactly the length that the size asks for, and refuses everything else. Pixels
have no structure that a decoder reads, so the worst that a wrong answer can do is a wrong picture.

**The print uses the previews.** A preview exists for every photo, the scanner has passed it, and it is small. At 144 pixels to
an inch it is up to 8.5 cm wide on paper. The PDF keeps it as JPEG.

**What is shown.** Of a photo that was marked, the marked copy, as before, and the picture of a signature. A file that is not
scanned yet, one whose preview is gone, and everything after the 40th picture is named with the sentence that the picture is not
on this print. Signatures take their places first, so many photos cannot push them out.

**No print with gaps by chance.** While the image service or the store is away, the print is refused with
`images.unavailable` or `storage.unavailable`. The API makes one print with pictures at a time and lets another one wait for up
to 45 seconds, then it answers `file.busy`. An organization has one such print in work or waiting; a second one gets
`file.busy` at once, so nobody can fill the queue for the others.

**The guard is finer now.** The architecture test still refuses every type that decodes. `SKImage` is allowed with the
single member `FromPixelCopy`, and the test looks at each member that the code uses. This changes the sentence of ADR-0031 that
the API draws only text and lines. The rest of that decision stays.

## Alternatives Considered

### Alternative 1: Decode the previews in the API
- **Pros**: No new task and no waiting for another service.
- **Cons**: The API decodes images again.
- **Why not**: The service wrote the previews, but a decoder that was taken over decides what they contain.

### Alternative 2: Print the full images
- **Pros**: Sharper pictures on paper.
- **Cons**: Up to 200 MB of pixels for one photo, and seconds of work for each.
- **Why not**: The original is one click away in the application. A print has to come at once and must not fill the memory.

### Alternative 3: Let the image service draw the whole PDF
- **Pros**: The API needs no drawing library.
- **Cons**: The service would get names, answers and signatures.
- **Why not**: It is built to know nothing (ADR-0031).

## Consequences

### Positive
- The paper shows what the technician saw, also the marks and the signature.
- No process with access to data decodes an image.

### Negative
- An inspection with pictures cannot be printed while the image service is away.
- Fine detail is lost on paper, and an inspection with more than 40 pictures shows only the first ones.
- A print with 40 pictures decodes 40 times and takes some seconds. Uploads go on between them.

### Risks
- The turns count within one process of the API. Several of them would need more memory for prints at the same moment.
