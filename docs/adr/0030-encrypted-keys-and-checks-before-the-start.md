# ADR-0030: Encrypted keys, and checks before the start

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The API and the worker share a ring of keys for cookies, reset links and stored secrets, such as the second factor and
the secret of an identity provider. The keys lay readable in a Docker volume. Whoever got a copy of that volume and of
the database could open all of it.

The example settings run ProteoFM on one computer, with a mail box that sends nothing and mail without encryption.
Nothing kept a real installation from starting with them. The database, the file storage, the API, the worker and the
migrator shared one network, although the API and the worker never call each other.

## Decision

- The key ring is encrypted with a certificate that `tools/server.sh setup` generates as `deploy/.secrets/key_ring`.
  It reaches the API and the worker as a secret file. `DataProtection:CertificateFile` is required in every
  environment; there is no mode without encryption.
- At the first start with the certificate, readable keys are encrypted in place. The keys themselves stay the same, so
  sessions, links and stored secrets go on working. A key that belongs to another certificate stops the start.
- Invitations do not depend on the ring. Their code is random, and the database holds only its hash.
- The limits of a session are settings, `Session__IdleMinutes` and `Session__AbsoluteMinutes`, with 8 and 10 hours as
  default. A provider can only shorten them.
- The API and the worker refuse to start with the mail box for development, mail without encryption, known or short
  passwords, or reserved names in addresses. Only `Installation__Development=true` turns this off. The message names the
  settings and never a value.
- Each pair of services that talk to each other has an inner network of its own.

## Alternatives Considered

### Alternative 1: Keep the ring readable and protect the volume
- **Pros**: Nothing to generate, keep or lose.
- **Cons**: Every copy of the volume opens the stored secrets.
- **Why not**: Copies are made for backups, and those travel further than the server.

### Alternative 2: A key service outside the server
- **Pros**: The key never lies on the machine. Rotation and an audit come with it.
- **Cons**: Another service to run or to pay for, and no start without it.
- **Why not**: The product has to run on one machine without outside services.

### Alternative 3: Warn about unsafe settings in the log
- **Pros**: No start fails after an upgrade.
- **Cons**: A warning in a log is easy to miss.
- **Why not**: Mail without encryption carries links that open accounts.

## Consequences

### Positive
- A copy of the volume alone opens nothing.
- An installation cannot go into service with the settings of the example by accident.

### Negative
- An existing installation that uses the example settings needs one new line before its next start.
- After the keys are encrypted, an older version of ProteoFM cannot read them, so there is no way back to it.

### Risks
- Without `key_ring` the stored secrets are lost: second factors and the secrets of providers have to be set up again.
  It belongs into the backup, apart from the volume.
- Backups from before the upgrade still hold the readable keys. They need the same protection as before.
- The certificate cannot be exchanged yet. If it leaks, the ring has to be replaced, with the loss named above.
- Whoever controls the server can read both the certificate and the ring.
