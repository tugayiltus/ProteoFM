# ADR-0015: Files in an S3 store, sent through the API

**Date**: 2026-12-25
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Assets get photos and documents, and an organization gets a logo. The installation already runs SeaweedFS, which speaks
the S3 protocol. Files belong to one organization and mostly to one site, so every read needs the same rights as the asset.

## Decision

- The content goes into one bucket under `<tenant>/<file>`. PostgreSQL keeps the record in `org.files`, with row-level
  security like every other table.
- Files pass through the API in both directions. The store is in the internal network only, and the browser never gets
  an address or a key for it.
- `AWSSDK.S3` is the client, behind the small interface `IObjectStorage`.
- The content is written before the record. Deleting removes the record at once, and the worker removes the content
  through the outbox.
- A file has at most 20 MB. The gateway allows 21 MB on the two upload addresses and 1 MB everywhere else.

## Alternatives Considered

### Alternative 1: Signed addresses, so that the browser talks to the store
- **Pros**: The API does not carry the content.
- **Cons**: The store needs a public address. A signed address works for everybody who has it until it ends. The server
  could not decode an image before it is stored.
- **Why not**: The rights have to be checked at every read, and files of 20 MB do not need it.

### Alternative 2: Content in PostgreSQL
- **Pros**: One transaction and one backup.
- **Cons**: The database and its backups grow with every photo.
- **Why not**: The store is already part of the installation for this purpose.

### Alternative 3: The `Minio` package
- **Pros**: Smaller.
- **Cons**: One more vendor with its own additions to the protocol.
- **Why not**: The client of the protocol's owner is the one that every S3 store is tested with.

## Consequences

### Positive
- One place decides who reads a file. An outage of the store does not touch the rest of the app.

### Negative
- The API holds a whole upload in memory, up to 20 MB each.
- A database backup and a copy of the store can be from different moments.

### Risks
- A crash between content and record leaves content without a record. It is waste, not a leak. Cleaning up belongs to the
  later card C2, together with scanning for malware.
