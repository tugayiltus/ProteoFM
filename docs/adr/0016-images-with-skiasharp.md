# ADR-0016: Images are decoded and encoded again with SkiaSharp

**Date**: 2026-12-25
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Photos from a phone hold the place where they were taken. A file can also look like an image and carry something else.
Lists need small previews. The API runs in an Alpine container on x64 and arm64.

## Decision

- Every JPEG, PNG and WebP upload is decoded with SkiaSharp and encoded again. Only the pixels are kept, turned the right
  way up and in sRGB. A WebP preview of at most 480 pixels is made in the same step.
- An image has at most 50 megapixels. The size is read before anything is decoded, and one image is decoded at a time.
- `SkiaSharp.NativeAssets.Linux.NoDependencies` brings the native library, so the container needs no font packages.
- A PDF is stored as it is. It is only ever sent as a download.

## Alternatives Considered

### Alternative 1: ImageSharp
- **Pros**: Managed code only, no native library.
- **Cons**: Its license asks for a paid license in some commercial uses.
- **Why not**: ProteoFM is open source, and those who run it must not need another license.

### Alternative 2: Remove the metadata only
- **Pros**: No loss of quality and little memory.
- **Cons**: Every format hides data in its own places, and one missed place is a leak.
- **Why not**: Decoding answers the question for all formats at once.

### Alternative 3: Magick.NET
- **Pros**: Many formats.
- **Cons**: A large native library with a long list of past security problems.
- **Why not**: Three formats are enough.

## Consequences

### Positive
- The place of a photo and anything hidden in the file never reach the store.

### Negative
- A JPEG loses a little quality. An animated image keeps its first picture only.
- Images wait for each other, because decoding one takes up to 200 MB.

### Risks
- The decoder is native code that reads untrusted bytes. Security updates of the package have to follow quickly.
