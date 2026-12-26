# ADR-0040: The files of a procedure are shared by its copies and kept by its versions

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The library of procedures publishes versions that never change (ADR-0036). A step can explain the work with a picture, a
document or a video, name a responsible person or role, a web page and an asset. Until now a procedure could have no file, so
publishing refused every picture.

Four things have to hold together:

- A published version never loses a file, whatever happens to the draft, to the procedure or to a copy.
- A draft can name any file while it is written, also one that is still being checked.
- A copy can use the files of its source, and archiving the source changes nothing for it.
- Whoever reads a version reads its files, and for everybody else they do not exist.

## Decision

**Files.** Files get the purpose `Procedure` and go through the same upload, type check, image service and scan as all others.
`org.procedure_files` says which procedures have a file. `org.procedure_version_files` says which files a version uses. Its
foreign keys lead to the version and to the row of the same procedure in `org.procedure_files`, and that row leads to the
file. So the database itself refuses to delete a file that a version uses, and refuses a version with the file of another
procedure. No role of the application can change or delete a row of `org.procedure_version_files`.

**Draft.** The draft names its files in the definition only. Everything that changes the draft, the versions or the files of a
procedure takes the row of the procedure first. A file that the draft names cannot be deleted, and a deletion never falls
between the check and the storing of a version.

**Publishing.** Publishing looks up what the definition refers to: the files that this procedure has, the active members and
the assets in use. A picture needs an image, a document a PDF, a video an MP4, and each has to be clean. The draft shows the
same faults while it is written.

**Copy.** A copy gets rows of its own for the files that it uses. The file goes with the last procedure that has it. A copy
has no responsible person, because that person was chosen for the source; a role stays.

**Reading.** A person who writes the library reads all files of the procedures. A person who plans work reads the files of
published versions, as the versions themselves. A person who sees work reads the files of the version that the work is bound to,
and loses them with the work. Everybody else gets `not_found`, which is also the answer for an unknown id.

**Contents of a step.** They are optional properties of every field. A definition without them is written as before, so the
number of the format stays 1. The web address has to start with `https://` and has only visible ASCII characters, no backslash
and no `@` before the path. Letters of other alphabets can look like a slash or like another host, so the browser writes them
as `xn--` or in percent form before it sends the address. The server never opens it.

**Playing a video.** The page reads the whole file and plays it from the memory of the browser (`media-src blob:`). The server
offers no ranges: with 20 MB at most, they are not worth a second way to a file.

**Video.** A video is an MP4 with at least one picture track and nothing but pictures and sound. The same reader of the
container that recognizes a sound checks this. The limit is 20 MB, as for every file. The content is not decoded.

**Clean-up.** A refused file is deleted at the end of its quarantine. The worker takes it away from the procedures in the same
transaction. Only a draft can name such a file, and it shows then that the file is missing.

## Alternatives Considered

### Alternative 1: A column with the procedure in the table of the files
- **Pros**: One table less, as with assets and work.
- **Cons**: A file has one owner. A copy would need a second object in the store, or would lose the file with its source.
- **Why not**: The copy has to go its own way, and copying objects inside a transaction can leave content without a record.

### Alternative 2: Look for the file in the stored definitions before each deletion
- **Pros**: No table for the versions.
- **Cons**: Only the code would keep the file. The clean-up and every later change would have to know the format.
- **Why not**: The promise of a version that never changes belongs in the database, as in ADR-0036.

### Alternative 3: Only a web address for a video
- **Pros**: No large files, and no new kind of file.
- **Cons**: The page can change or disappear, so a published version would no longer show the same thing.
- **Why not**: The container can be checked as safely as that of a sound, which is accepted already.

## Consequences

### Positive
- Foreign keys keep the files of a version. A mistake in the application cannot delete one.
- A copy needs no second object in the store.
- One lookup gives the same faults in the draft and at the moment of publishing.

### Negative
- A file of a version stays for ever and counts for the 100 files of its procedure.
- A video of 20 MB is short. A film of a phone is usually HEVC or QuickTime: the container of QuickTime is refused, and a
  browser may not play every MP4.
- The responsible person and the asset are checked when a version is published. Later changes do not reach the version.

### Risks
- The container of a video is checked and its pictures are not. A player with a flaw could be attacked by a prepared film. The
  scan runs before anybody can open the file, and the answer tells the browser not to guess the type.
- A web address was sound when it was written, and what stands there can change. The client has to open it without giving away
  where the person comes from.
