# ADR-0008: SeaweedFS for files

**Date**: 2026-12-25
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Photos and documents do not belong in the database. A customer must be able to run the store on the same server, or use a cloud service later.

## Decision

SeaweedFS 4.57 in one container, used only through the S3 interface, with one key limited to one bucket. Its other services listen inside the container only. The S3 process also opens port 18333, which manages keys and cannot be bound separately, so all internal connections need a certificate that `tools/server.sh setup` creates. No card stores files yet; the client library comes with the first one that does.

Implemented in `7164540` and `d0961ff`.

## Alternatives Considered

### Alternative 1: MinIO
- **Pros**: Best known
- **Cons**: Its community edition lost features and prebuilt images
- **Why not**: Uncertain future for a free installation

### Alternative 2: Files in a folder
- **Pros**: No service at all
- **Cons**: No common interface, hard to use from two servers
- **Why not**: A move to a cloud store would need new code

### Alternative 3: Files in PostgreSQL
- **Pros**: One backup for everything
- **Cons**: Large backups and memory use
- **Why not**: Photos would soon be most of the database

## Consequences

### Positive
- Any S3 service can replace it.

### Negative
- One more container and volume, with its own backup.

### Risks
- The internal certificate ends after ten years. Delete `storage_certificate` and `storage_key` in the state folder and start again to renew it.

## Verification

- `tools/test-deployment.sh` stores and reads a file, tries without a key, and tries the management port without a certificate.
