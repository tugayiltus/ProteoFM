# ADR-0042: Inspections keep every answer as a revision, and the server alone decides what is complete

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

ADR-0036 gives procedures with rules, ADR-0038 binds a version to work, and ADR-0040 keeps the files that explain a
procedure. Nobody can fill a procedure yet. A person in the field answers one question at a time over a bad connection, two
people can work on the same form, and the result has to stand later as evidence. It has to be clear who answered what, what a
signature covers, and why a form counted as complete.

## Decision

**What an inspection is.** It belongs to a work order with a bound version, or it stands alone with a published version at a
facility, and there at a location or an asset if wanted. It names the version, and nothing can change that. Its states are
`Open`, `HandedIn` and `Cancelled`. "Late" is computed from the due time and never stored. An inspection of work has no due
time, place or person of its own: those of the work count. A work order has at most one open inspection.

**When work needs one.** Work without a procedure goes on as before, and so does work whose procedure nobody has begun to
fill. Once an inspection was begun, the work can be delivered only when that inspection is handed in or cancelled. Cancelling
the work cancels its open inspection. After a hand-in the same round takes no other inspection. Work that was returned or
opened again gets a new inspection, and the old one stays.

**Who.** The assigned person writes: for work the person of the work, otherwise the person whom the inspection names, as long
as they are a technician of the facility. A planner reads everything in the facility, creates inspections that stand alone
for a technician, and cancels open ones. A planner does not answer. A technician can begin one that stands alone, only for
themselves. A requester sees nothing. There is no new permission: `ViewWorkOrders` and `ManageWorkOrders` decide.

**Time.** The clock of the server gives the time in and out. For work, the work has to be in progress when somebody begins,
answers or hands in, so its present time records cover the filling and there is no second timer.

**Answers are revisions.** Each change of an answer adds a row with the next number for that field. No role of the
application has the right to change or delete one. The highest number counts. A request names the number that the person has
seen. When another person was faster, the answer is refused with `version.conflict` and nothing is lost. Different fields
never collide. The rules of ADR-0036 check each answer before it is stored. A hidden field takes no answer, and an answer that
was given before the field was hidden is neither shown nor counted.

**Not applicable.** This is an answer of its own with a reason, and it fulfils a required field. The field has to allow it in
the procedure. A question for the position always allows it, so nobody has to give away where they are. A position carries its
accuracy when the device tells one. The server never asks for a position elsewhere.

**Evidence.** A photo or file belongs to a field, goes through the present file store and its scan, and can carry a note. For a
photo, sound or file question it is the answer. For every other question it stands beside the answer. An edited photo is a
new piece that names its original, and the original stays as it was. Evidence that is taken away before the hand-in keeps its
row and its file, and no longer counts. All of it has the access rule of its inspection. A file that waits for its scan counts
only until the hand-in. A file that the scan refuses does not count, and after its quarantine the row stays without the file.
An inspection has at most 200 pieces that count, and at most 1,000 with those that were taken away and old signatures.

**Marked photos.** Arrows, lines and words are drawn on a copy, and the copy is a file of its own with its author, its time and
its type. The server names the category of each piece: a photo, a marked photo, a sound, a file or a signature. Nobody can send
one, so a marked photo never passes as an original. The newest marked copy that counts stands for its photo. Taking it away
brings back the copy before it, and in the end the original. An original cannot be taken away while a marked copy of it stands
(`inspection.original_in_use`), because a drawing without the photo below it proves nothing. The two files have the same
readers, and nothing of this is possible after the hand-in.

**Signature.** It is a picture with a role, a declaration, a time and the number of the state that it covers. This number goes
up with every answer and every other piece of evidence. When it has moved on, the signature stays and no longer counts, and a
new one is needed. The same happens when the scan refuses evidence that was there at its time: a person has to look again
at what is left. Refused evidence has to be taken away before anybody can sign. It is a drawn signature and never called a qualified electronic one.

**Handing in.** One transaction checks everything: the required visible answers, their form, the photo that a failed item asks
for, and the signatures. It is refused while the scan of evidence at a visible question, or of the present signature, is not
finished, because a later refusal would change a form that nobody can change any more. Only evidence that the scan let through
counts then. It stores the result, and for work also the place and the asset of that moment, so a later change of the work
does not move what was inspected. Afterwards neither the application nor a policy of the database lets
anything change.

**Judged items.** Passed/failed, yes/no, a checkbox, a score, and a number with an expected range can fail. "No" and a
checkbox that is not set fail, as do values outside the expected range. In the procedure such an item can have a weight
from 1 to 100, can be critical, and can ask for a photo when it fails. These are optional properties, so the format stays 1
and present versions keep their meaning: without a weight an item does not count for the score.

**Score.** Each item gives a share between 0 and 1 of its weight. A score question gives its place between its lowest and its
highest value, everything else gives 0 or 1. The score is the sum of these shares divided by the sum of the weights of all visible
items that were not marked as not applicable, in percent with two places. A visible item without an answer gives nothing and
stays in the divisor. Without any weight there is no score. A failed critical item is a nonconformity, whatever the score.

**Print.** `GET {id}/pdf` draws an inspection with the PDF of the server (ADR-0023) for whoever can read it, in the language that
the person has open: the version of the procedure, the visible answers, the score, the nonconformities, the evidence with its
caption, author and time, and the signature with its role, time, declaration and the state that it covers. Of a photo it shows
one copy and says which one it is, the original or a marked one. Beside a signature stands that it is drawn and no qualified
electronic signature. A signature that no longer covers the answers is not printed. A handed-in inspection prints the same
content each time: it carries the time of the hand-in and not that of the print, and `org.inspections.heading` keeps the names
of that moment, which are those of the organization, the place, the asset and the work, and the time zone. An open or cancelled
inspection says that it is not handed in. The file is made anew for each request and is never stored. The pictures themselves are
not in it, only their names, because only the service for images decodes them (ADR-0031).

**Personal data.** The rule of ADR-0025 stays: a clearing takes the profile of a person, and leaves the records of the
organization. In an inspection personal data stands in these places, and a clearing does not touch them today:

| Place | What it holds |
| --- | --- |
| `org.inspection_evidence.signer_role`, `declaration`, `signed_at`, `signed_answers_version` | The words and the time of a signature |
| `org.inspection_evidence.file_id`, with `org.files` and the file store | The drawn picture of a signature, and photos that can show people |
| `org.inspection_evidence.note` | A caption that somebody writes |
| `org.inspection_answers.content` | A position with its accuracy, free text, and the reason of an answer that does not apply |
| `org.inspections.cancel_reason` | A reason that somebody writes |
| `answered_by`, `created_by`, `removed_by`, `handed_in_by` | The account. The name comes from the profile when it is read |

The heading holds no name of a person. A print reads the names of people from their profiles, so it follows a change of a name, and
after a clearing it shows the mark that ADR-0025 puts in place of the name.

**Data.** `org.inspections`, `org.inspection_answers` (only added to) and `org.inspection_evidence`. The migration does
not go back while there is an inspection, a file of one, or a procedure with one of these marks, because the version before cannot
read them.

**Routes**, below `/api/v1/orgs/{tenant}/inspections`: `GET` with `mine`, `state`, `facilityId`, `workOrderId` and pages,
`POST`, `GET {id}`, `GET {id}/procedure`, `GET {id}/pdf`, `POST {id}/start`, `PUT {id}/answers/{field}`, `POST {id}/evidence`,
`PUT {id}/evidence/{piece}`, `POST {id}/evidence/{piece}/sign`, `DELETE {id}/evidence/{piece}`, `POST {id}/submit` and
`POST {id}/cancel`.

**What proves it.**

| Sentence | Test |
| --- | --- |
| It keeps its version for good | `InspectionTests.ANewerVersionChangesNothing` |
| One open inspection for each work order | `InspectionTests.WorkHasOneOpenInspection` |
| A repeated send makes one answer | `InspectionAnswerTests.TheSameRequestTwiceMakesOneAnswer` |
| Nobody loses an answer without a notice | `InspectionAnswerTests.TheSlowerPersonHearsOfIt` |
| An old answer of a hidden field gives no success | `InspectionAnswerTests.AHiddenFieldKeepsNoAnswer` |
| A repeated send makes no second evidence | `InspectionEvidenceTests.ARepeatMakesNoSecondPiece` |
| An answer after the signature needs a new declaration | `InspectionEvidenceTests.ALaterAnswerEndsTheSignature` |
| Taking the markings away leaves the original | `InspectionEvidenceTests.AnEditedPhotoLeavesItsOriginal` |
| Each marking is a copy with its author and type, and the original stays | `InspectionEvidenceTests.AMarkedPhotoNeverChangesItsOriginal` |
| No marking after the hand-in | `InspectionHandInTests.NothingChangesAfterwards` |
| A handed-in inspection prints the same each time | `InspectionPrintTests.AHandedInInspectionPrintsTheSameEachTime` |
| The print has the answers, the score and the nonconformities | `InspectionPdfTests.ItHasTheAnswersTheScoreAndTheNonconformities` |
| The print names the copy of a photo | `InspectionPdfTests.OfAPhotoItNamesTheCopyThatIsShown` |
| An open inspection prints as open, without an old signature | `InspectionPrintTests.AnOpenOneSaysSoAndShowsNoOldSignature` |
| Only a reader prints it | `InspectionPrintTests.OnlyAReaderOfTheInspectionPrintsIt` |
| Refused evidence ends the signature that covered it | `InspectionEvidenceTests.ASignatureEndsWhenTheScanRefusesWhatItCovered` |
| The hand-in waits for the scan | `InspectionHandInTests.ItWaitsForTheScan` |
| Work is inspected once in a round | `InspectionHandInTests.ARoundHasOneHandIn` |
| A later change of the work leaves the place and the asset | `InspectionHandInTests.ItsPlaceStaysWhenTheWorkMoves` |
| A failed item without its photo is refused | `InspectionHandInTests.AFailedItemNeedsItsPhoto` |
| A missing signature keeps the form open | `InspectionHandInTests.AMissingSignatureKeepsItOpen` |
| Nothing changes afterwards | `InspectionHandInTests.NothingChangesAfterwards` |
| Two valid items and one not applicable give the divisor two | `InspectionResultTests.NotApplicableLeavesTheDivisor` |
| A divisor of zero gives no score | `InspectionResultTests.WithoutADivisorThereIsNoScore` |
| A critical failure is a nonconformity | `InspectionResultTests.ACriticalFailureCountsWhateverTheScore` |
| Another facility or organization sees nothing | `InspectionListTests.OthersSeeNothing`, `InspectionIsolationTests` |

## Alternatives Considered

### Alternative 1: One document with all answers
- **Pros**: One row and one version for a form.
- **Cons**: Every answer rewrites all others, and two people always collide.
- **Why not**: One field at a time is what a bad connection needs, and the history would need a second place.

### Alternative 2: One row for each field that is overwritten
- **Pros**: Less data, and the present answer needs no search for the highest number.
- **Cons**: What a signature once covered would be gone, or kept in a second table.
- **Why not**: Revisions give the history, the check for a collision and the protection against changes at once.

### Alternative 3: Demand an inspection from all work with a procedure
- **Pros**: No work could be delivered with its questions unanswered.
- **Cons**: Work that is under way today would stop, and there are no pages to fill a form yet.
- **Why not**: The binding must not stop present work. The category can demand it later as a rule of its own.

## Consequences

### Positive
- The table of the answers is the history. The page, a print and later figures read the same rows.
- A policy of the database keeps a handed-in inspection as it is, also when the application has a mistake.
- One calculation gives the figures while the form is filled and the stored result.

### Negative
- A form that is corrected often has many rows.
- A technician can deliver work without ever opening the form of its procedure. The planner sees that no inspection is there.
- A yes/no question that asks for something bad cannot be judged. It has to be turned around, or use passed/failed.
- The print names the photos and does not show them.

### Risks
- The hand-in waits for the scan of the evidence. When the scanner stands still, nobody can hand in a form with photos.
- The role in a signature is what the person writes. Who drew it stands beside it as the account that sent it.

## Amendment 2026-12-26

The print shows photos and signatures as pictures now (ADR-0047). This replaces the sentences here that it only names them.
