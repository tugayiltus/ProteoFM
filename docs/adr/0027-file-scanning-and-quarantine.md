# ADR-0027: Files stay closed until a scanner has passed them

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

People upload photos and PDF files, and other people open them. Images are decoded and written anew (ADR-0016), but a PDF
is stored as it is. Nothing looked for harmful content, and nothing cleaned up objects whose record was gone when a
deletion broke off. Installations have files from before this change that nobody may lose.

## Decision

- Each file has a state: `Waiting`, `Clean`, `Refused`, `Failed` or `Uncheckable`. Content and preview are given out only when
  it is `Clean`. The database lets the API add only waiting files and change none, so only the worker can open one.
- ClamAV runs as a container of its own, pinned by version and digest. The worker sends the content over TCP (`INSTREAM`)
  behind the interface `IFileScanner`. The scanner has no password, so its network is shared with the worker only and has no
  way out. A second container fetches signatures. The image brings a first set, so an installation can start without the
  internet.
- An answer opens a file only when it is exactly `stream: OK`. Every other answer that is not known, a time-out and a
  broken connection leave the file closed as `Failed`. It is tried again after 10 seconds, and the pause doubles up to 5 minutes.
- By default ClamAV answers OK also for what it did not look at. `deploy/scanner/clamd.conf` therefore sets `AlertExceedsMax`,
  `AlertEncrypted` and every limit. Files behind a password or beyond a limit become `Uncheckable`: closed for good, not
  tried again, and not called harmful. They stay until a person deletes them, because old documents can be among them.
- The worker proves these settings before it opens anything: at the start of each run, after each failure and
  after a minute it sends the EICAR text, an archive nested deeper than any allowed setting and one that is marked as encrypted. All are made
  while the program runs. When one of them passes, no file is opened. The same proof runs every minute for the log.
- A refused file is kept for 30 days (`Scanner__QuarantineDays`). Nobody can open it. The person who added it is told, and the
  audit log keeps the finding. Then record and content are deleted.
- Files from before the upgrade become `Waiting` and stay closed until they are checked, the newest first. Opening them meanwhile
  would give out the files about which the least is known, and the time without them is short: seconds per file.
- Content is deleted through the table `org.file_deletions`, in the transaction that removes the record. Before each deletion the
  worker looks whether a record uses the content. Once a day it lists the store and writes down objects without a record;
  they are deleted a week later, if there is still no record.
- Images are still decoded inside the API, one at a time, with at most 50 megapixels, 15 seconds of waiting and 20 seconds of
  work. After that the upload is refused.

## Alternatives Considered

### Alternative 1: Scan during the upload
- **Pros**: The person gets the result at once, and there is no state in between.
- **Cons**: Uploads stop when the scanner is away. A scan can take longer than a request may.
- **Why not**: People in the field must be able to add a photo while the scanner loads its signatures.

### Alternative 2: Leave old files open until they are checked
- **Pros**: Nobody notices the upgrade.
- **Cons**: An unchecked file can be downloaded for as long as the scanner is away.
- **Why not**: It breaks the one rule that this decision is about.

### Alternative 3: Treat files that cannot be checked as harmful
- **Pros**: One state less.
- **Cons**: Contracts with a password would be deleted after the quarantine, and their owners accused for nothing.
- **Why not**: Closed is safe enough, and nothing is lost.

### Alternative 4: A scanning service of another company
- **Pros**: No 3 GB of memory on the own machine.
- **Cons**: Documents leave the installation, and it costs money.
- **Why not**: ProteoFM must work on one machine without other services.

## Consequences

### Positive
- No unchecked byte leaves the store, also when the scanner is away, restarts or has wrong settings.
- A deletion survives a crash, and two workers do not disturb each other.

### Negative
- The machine needs up to 3 GB of memory more, and the first start takes a minute or more longer.
- A new file opens some seconds after the upload.
- Images are decoded inside the API, not in a process of their own. A fault in the image library ends the API, not only
  one upload. It starts again by itself.

### Risks
- A scanner knows only what its signatures know. A clean file is not a proof. PDF files are still only sent as a download.
- Without internet the signatures get old. The worker warns in its log after 7 days, but goes on with them.
- A decoder that runs longer than its limit cannot be stopped from outside; the next images get `file.busy` until it ends.
