# ADR-0031: Images are decoded in a container of their own

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

An uploaded image is decoded and written again, so that nothing of the original bytes is stored (ADR-0016). SkiaSharp
and the native libraries behind it did this inside the API. A mistake in such a library can let a prepared image run
code, and the API holds the key ring, the password of its database role and the key of the file storage. A decoder that
hangs or crashes would also take the API with it.

## Decision

- The service `images` decodes uploads and does nothing else. It gets the bytes and one of three tasks, `jpeg`, `png` or
  `webp`, and returns the new image with a preview, or one of five refusals. It learns no organization, person or file
  name. It has no database, storage, key ring or secret, and refuses to start with settings for one of them.
- Each image is decoded in a new process that ends after 20 seconds at the latest. One image runs at a time, and the next
  one waits up to 45 seconds. The API waits up to 90 seconds for the answer.
- The container has a read-only file system without a place to write, no root, no capabilities, `no-new-privileges`, the
  default seccomp profile of Docker, and limits for memory, processors and processes.
- The service is process 1 of the container. The kernel lets nobody in the container kill process 1, and the service
  ignores the signals that ask it to end. It marks itself as not dumpable, so that a decoder, which has the same user,
  cannot open its memory. It clears the memory of an image after the answer.
- After each image the service kills every other process of the container and starts the next image only when none is
  left. When something does not end, the service ends itself, and with it the container, which Docker starts again.
- Only the API shares a network with the service, and this network has no way out. The API answers only to its own machine
  and to addresses in `Gateway:Network`. It looks at the real address of the connection before it reads a forwarded one,
  so the image service cannot use the API.
- The API treats the answer as untrusted. It limits the size and checks the kind, the dimensions and the exact end of
  both pictures without decoding them. Whatever could be read in two ways is refused: a second size, a picture without
  pixels, a canvas that differs from its picture, or bytes behind the end. The preview is scanned like the content, its
  size is recorded, and a file opens only when both are clean (ADR-0027).
- In one process of the API, an organization has one image in work at a time. A second one gets `file.busy`. The greatest
  number of files is checked before the decoding and again in the transaction that saves.
- Without the service, an image is refused with `images.unavailable` and nothing is stored. Nothing else decodes in its
  place. Documents are still taken. A test of the architecture fails when other code decodes an image.

The API and the worker still use SkiaSharp to draw PDF files (ADR-0023). They draw only text and lines, and no upload.

## Alternatives Considered

### Alternative 1: A process of its own inside the container of the API
- **Pros**: No further container, no network, and a crash does not reach the API either.
- **Cons**: The process has the user, the files and the networks of the API.
- **Why not**: Code from an image could read the keys and reach the database, which is the danger to be removed.

### Alternative 2: A new container for each image
- **Pros**: Nothing at all is left for the next image, and the decoder shares no user with a service.
- **Cons**: Something must be allowed to start containers, and each start takes time.
- **Why not**: The right to start containers is the control of the whole server. That is worse than the danger here.

### Alternative 3: Decode inside the browser and store what it sends
- **Pros**: No decoding on the server.
- **Cons**: The server cannot know whether the browser did it.
- **Why not**: An attacker sends whatever bytes he likes, and the place in a photo would be stored.

## Consequences

### Positive
- Code that runs through a prepared image finds no secret, no data of others and no way out.
- A decoder that hangs or crashes costs one image and not the API.

### Negative
- One more container, with up to 1 GB of memory while it works.
- An installation needs the service for photos and logos. While it is away, they cannot be uploaded.
- Images from before the upgrade are closed until their preview is scanned. Nothing of them is deleted.
- Two people of one organization who upload at the same moment can get `file.busy`.
- An image whose new version is larger than 25 MB is refused at once. Before, the scanner could never pass it.

### Risks
- A decoder that was taken over sees its own image and decides about the answer for it. It can return another
  picture, but the picture is checked and scanned.
- The decoder and the service have the same user, because giving the decoder another one needs a capability. The decoder
  can still send the service signals that end it by a crash, or use up the memory and processes of the container. That
  stops images for a short time.
- A mistake in the kernel would open the way out of the container.
- An inner network keeps the bridge address of the host. A service of the host that listens on all addresses could be
  reached there. The published ports of the gateway belong to these, and they serve strangers anyway.
- The rule of one image for each organization is counted in one process of the API. With several of them, the
  image service still decodes one image at a time.
