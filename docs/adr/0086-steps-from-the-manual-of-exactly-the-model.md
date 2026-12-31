# ADR-0086: Steps come only from the manual of exactly the model, and a person copies them

**Date**: 2026-12-31
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Manufacturers write down how their machines are looked after. A planner wants these steps in a procedure without typing them from a PDF. A server can read the PDF and suggest steps. It can also mix up models, invent a step, or read a manual that is no longer valid. Such a step looks as trustworthy as a real one, and a technician follows it on a machine.

## Decision

- A manual is a stored and scanned PDF that a person enters for one manufacturer and one model, with an edition, a first day in force and an end. A new edition ends the one before. A manual can be withdrawn with a reason. It is never deleted or changed, because steps refer to it.
- A manual fits an asset only when manufacturer and model are the same. Only upper and lower case and spaces around the words are ignored. An asset without a manufacturer or a model gets no suggestion, and the answer says why.
- Steps are suggested by the drafting server of the organization (ADR-0080), with the same gate, key, limits and delivery. It has a switch of its own that is off at first. Without it manuals are kept, opened and used by hand.
- Only the file of a manual that fits, is in force and passed the virus scan is sent. This is looked at with the request, right before the call and again after it. Otherwise nothing is sent and no step is made up.
- Each suggested step names the edition, the page and the quote. A step without a page or a quote is dropped, and so is a page behind the last one when the number of pages is known. The content of the PDF is data: only the fields of a step are read from the answer.
- The product has no reader for PDF text. So the server cannot compare a quote with the page, and each step says that its quote was not checked.
- A person copies chosen steps into a new draft or into a draft that is open. The source stands beside the field of the draft. A published version is never changed, and publishing goes the way it always goes. A suggestion is copied once.
- When a manual ends, by a new edition, a withdrawal or its date, each draft with steps from it needs a review. It cannot be published until somebody with the right to publish has confirmed the review for exactly the versions of the manuals that they saw. A later change of the manual asks again. Published procedures with such steps are listed and stay as they are.

These readings of the requirement are part of the decision:

- A planner asks for steps. Copying needs the right to change procedures as well, because every draft needs it today.
- A replaced edition counts as ended for a review as soon as the next one is entered, also when that one starts later. For suggestions it stays in force until then.
- The need for a review is computed from the manual, not stored. So the last day of a manual needs no job at night.
- The source belongs to the field. It goes with a copy of the procedure, without the review, and it stops counting when the field is removed.
- A suggestion from a picture asks the person when the picture shows something else than the asset of the report, also when the person had named the asset before.

## Alternatives Considered

### Alternative 1: Match by manufacturer and similar model names
- **Pros**: More assets get a suggestion.
- **Cons**: Two models of one series can differ in pressure, torque or oil.
- **Why not**: The requirement forbids it, and a wrong step can hurt somebody.

### Alternative 2: Read the text of the PDF in the product and compare each quote
- **Pros**: An invented quote is found at once.
- **Cons**: A new dependency that opens files of strangers. Scanned manuals have no text at all.
- **Why not**: It can come later behind the same field. Until then the product claims nothing.

### Alternative 3: Change the published procedure when the manual changes
- **Pros**: Procedures stay current without work.
- **Cons**: Technicians would follow steps that nobody approved.
- **Why not**: The requirement forbids changing an approved procedure by itself.

### Alternative 4: Store the source inside the definition of the procedure
- **Pros**: No table of its own.
- **Cons**: Every published version would carry it, and the drafts of one manual could not be found by a key.
- **Why not**: A withdrawal has to find its drafts at once.

## Consequences

### Positive
- Each copied step leads to its edition, its page and its quote.
- A manual that is not valid any more cannot reach a new version unnoticed.

### Negative
- Manufacturer and model have to be written the same way on the asset and on the manual.
- A person has to compare the quote with the page.
- Steps that somebody typed from a manual have no source, so a withdrawal does not find them.

### Risks
- A server can name a real page with a wrong quote. The mark "not checked", the open manual and the person who copies are the protection.
- A manual can be protected by copyright. The organization decides whether its server may read it, and the switch is off at first.

## References
- ADR-0080 (suggestions that a person decides).
