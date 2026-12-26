# ADR-0033: Encrypted, signed backups and an isolated restore

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

An installation keeps its state in three places: PostgreSQL, the file storage and the volume of the key files that the
application encrypts for its key ring (ADR-0030). Copies that are taken at different moments do not fit: a row can name
a file that is missing, or hold text that no key opens. A backup also carries everything that row-level security and
the scanner protect, so it needs a protection of its own. And a restored copy knows the mail server, the sessions and
the links of the original. Without care it would send old mail again and let people in through both.

## Decision

`tools/backup.sh` writes one set, `tools/restore.sh` brings it into an empty installation, and `tools/test-recovery.sh`
rehearses both. The rehearsal is the part `recovery` of `tools/verify.sh`; a failure stops the merge and the pilot.

**Order of the backup.** Only the worker deletes stored files, and the API stores a file before it writes its row. So
the worker rests, one snapshot of the database is taken for the dump, the counts and the list of the files, the files
of that list are copied, and the worker goes on. People keep working all the time. The key files are copied after the
snapshot, because the application only ever adds some. The time in the manifest is taken before the snapshot: whatever
was confirmed until then is in the backup. The folder gets its name only when it is complete, and never replaces another.

**Encryption.** Each backup has a new random key of 256 bits. It lies in the backup only as `data_key.enc`, wrapped for
the certificate in `key_ring` with RSA-OAEP and SHA-256. The dump, the stored files, the key files and all lists go
through `openssl enc` with AES-256-CBC on their way to the disk. That is a stream, so a large backup needs no memory,
and no plain copy ever reaches a file. `openssl cms` would keep a whole message in memory.

**Origin.** Encryption proves no origin, because a certificate is no secret. `SHA256SUMS` names every file with its
checksum, also the manifest and the wrapped key, and the private key in `key_ring` signs it with RSA-PSS. The restore
first copies the backup, still encrypted, into a private folder and reads only that copy from then on. It checks the
signature, then that no file is missing or extra, then every checksum, and only then opens anything. AES-CBC has no
check of its own, so this order is what protects it.

**Key files.** Before anything starts, the restore lists their archive. It takes only regular files with the names that
the application gives them, and only keys that are encrypted for the certificate of this key ring.

**Logs.** Docker writes what a container prints to a log on the disk. So content is read with `docker compose exec` in
the containers that already run, whose output goes to the caller only, and never by a container of its own.

**Roles.** `pg_restore` runs as `proteofm_owner`, which owns the tables and is no superuser. The archive turns row-level
security on after the rows are in, so this role is enough. `pg_dump` has to stay with the superuser `postgres`: the
security is forced, so the owner would see no rows, and `pg_dump` refuses to run instead of leaving them out. It connects
inside the container of the database and never over the network.

**Secrets.** The manifest names the secret files with fingerprints: that of `key_ring` is the one of its public
certificate, the others are mixed with the private key, so nobody can try passwords against them. Only with `--secrets`
are they copied, into one file outside the backup that only its owner reads. A restore needs `key_ring` alone. The
passwords of the database and the storage are made new. Keys reach programs through pipes, never as an argument.

**The restored copy.** It needs another project name and refuses to touch an installation that has containers or
volumes. A backup of an older version is migrated forward; one with an unknown migration or from a newer PostgreSQL is
refused.
- Mail and external identity providers are off (`Outbound__Paused=true`). A waiting mail stays in the outbox, and no try
  is counted. Web push does not exist yet; a test makes everybody who adds a consumer of the outbox decide about it.
- `tools/server.sh outbound on` turns them on and first sets the waiting mail aside as dead letters, because the
  original may have sent it since. `retry-dead-letters` sends it on purpose. `outbound on --send-waiting` is for an
  original that is gone for good.
- All sessions end, and mailed one-time links stop: one that was used or taken back in the original after the backup
  would still be good here. An invitation stays open and can be sent again. Join links of an organization stay.
  A registration that has not opened an organization yet is forgotten, and the person can register again.

## Alternatives Considered

### Alternative 1: Stop everything during the backup
- **Pros**: The simplest proof that the parts fit.
- **Cons**: Nobody works while all files are copied.
- **Why not**: Only deletion can break the set, and only the worker deletes.

### Alternative 2: Copies of the volumes
- **Pros**: One command, no knowledge of the content.
- **Cons**: Bound to one version of PostgreSQL and of the storage, and consistent only while everything is stopped.
- **Why not**: An older backup has to come forward to a newer version.

### Alternative 3: `age` or GnuPG
- **Pros**: Authenticated encryption in one tool.
- **Cons**: Another package on each server and another key to keep.
- **Why not**: OpenSSL is already needed, and the key ring already has to be kept. Encrypt, then sign gives the same
  protection.

### Alternative 4: Continuous archiving of the write-ahead log
- **Pros**: Loses seconds instead of the time since the last backup.
- **Cons**: Covers the database only, and needs a second place that is always reachable.
- **Why not**: Not for the pilot. It can be added without changing this decision.

## Consequences

### Positive
- A backup can lie on storage that others can read. A changed, incomplete or foreign one is refused before it is opened.
- Each merge proves that a restore works, and says how long it takes.

### Negative
- Whatever was confirmed after the last backup is lost. The interval of the backups decides how much that is.
- While the worker rests, mail, scans and sweeps wait. With many files that takes as long as copying them.
- The restore needs space for a second, private copy of the backup.
- OpenSSL 3 is needed. The LibreSSL of macOS cannot read a key from a pipe.
- While mail is off, sign-in through an external provider does not work in the copy.

### Risks
- **Whoever has `key_ring` can read and forge every backup.** It has to be kept apart from the backups. Without it no
  backup can be opened, by anybody.
- One RSA key both wraps the data key and signs. A new key ring needs a new backup at once.
- Whoever can write to the folder can put an older, genuine backup in its place. The restore prints the date of what it
  restores; the operator has to compare it.
- The manifest is signed but readable: project name, versions, times, number of files and names of certificates.
- An administrator of the server, or anybody who may use Docker there, can read the running installation anyway.
- A process that is killed without a signal it can handle leaves its working folder behind. It holds encrypted data only.
