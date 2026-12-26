# ADR-0048: Each approval leaves a record, and the worker prints it

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Closed maintenance work and a handed-in inspection are what an organization shows later: what was asked, what was answered,
what was wrong, who corrected it and who looked at it again. The prints of ADR-0044 and of work orders are drawn from the
present data at each request, so work that is opened again changes its print. The file store can fail, and a closing must
not wait for it or be lost with it.

## Decision

**When.** The approved closing of maintenance work and each hand-in of an inspection write one row into
`org.compliance_documents`, in the transaction of the approval. Maintenance work is work of a system kind other than
`emergency` and `service_request`, or work that a maintenance plan made. Other work gets no record.

**What it holds.** The row has a snapshot as JSON: the forms with the version of the procedure, the answers with their notes,
the names of the files and pieces of evidence, the score, the nonconformities, and each finding with its responsible person,
due time, corrections and decisions. It also has the names of persons, because a record without them proves nothing
(ADR-0025). Nothing changes a snapshot. The files themselves are named and not copied.

**One for each version.** `number` counts the approvals of one record from 1, and an index allows each number once. Work that
is opened again and closed again gets the next number. The new row names the one before in `previous_id`, and the first one
keeps its file. A finding that closes after the approval changes no record. The finding itself shows that.

**The file.** The same transaction puts an event into the outbox. The worker draws the PDF from the snapshot alone, stores it
under a key made of the organization and the id, and marks the row. A repeated event finds the mark and does nothing. A
worker that stopped between the store and the mark writes the same content to the same place. The PDF uses the layout of the
printed work order and the printed inspection. It begins with the findings and says how many of them are not closed.

**Faults.** The worker tries eight times in about 21 minutes. The approval is not touched by any of it. An hour after the last
request, somebody with `ManageWorkOrders` can ask for the file again. The row is locked for that, so two clicks make one
request.

**Access.** Whoever sees the work or the inspection now sees the list of its records. Whoever manages work orders at the
facility opens each of them. Everybody else opens one only when they see every form and every finding that it names. A
technician does not see each finding of their work, and a team that gets reopened work into its queue does not see the forms
that somebody filled before. `form_ids` and `finding_ids` name them, and one that is not found counts as not seen. The record
stays whole: a print with gaps would be no evidence. The refusal is `compliance_document.hidden_content`, and it does not say
what is hidden or how much. The list says with `canOpen` what the same query decides. The rights are read at each
request, and there is no link that works without them. The API can add a row without a file and change only `requested_at`. The worker can change
only `size` and `stored_at`.

**Words.** Each page says that this is an internal record and not an official certificate. No text in the five languages calls it
a certificate, an approval of an authority or a proof of conformity.

**Data.** The migration does not go back while a record exists, because the version before cannot keep it.

**Routes**, below `/api/v1/orgs/{tenant}`: `GET compliance-documents` with either `workOrderId` or `inspectionId`,
`GET compliance-documents/{id}` for the file, and `POST compliance-documents/{id}/retry`.

**What proves it.**

| Sentence | Test |
| --- | --- |
| Closed maintenance work gets one document with its form and its open finding | `ComplianceDocumentTests.ClosedMaintenanceWorkGetsOneDocument` |
| A handed-in inspection gets one that shows the open finding | `ComplianceDocumentTests.TheHandInOfAnInspectionShowsTheOpenFinding` |
| Corrections and decisions are in it | `ComplianceDocumentTests.TheDocumentOfCorrectiveWorkHasTheDecisionsBefore`, `CompliancePdfTests.AnOpenFindingIsShownWithItsHistory` |
| A repeated event makes one document | `ComplianceDocumentTests.ARepeatedEventMakesOneDocument` |
| Reopened work keeps the first one, and the new one names it | `ComplianceDocumentTests.ReopenedWorkKeepsItsFirstDocument` |
| A fault of the store does not lose the closing | `ComplianceDocumentTests.AFaultOfTheStoreDoesNotLoseTheClosing` |
| Other work gets none | `ComplianceDocumentTests.WorkThatIsNoMaintenanceGetsNone` |
| The rights are read each time | `ComplianceDocumentTests.TheRightsAreAskedForEachTime` |
| A form that a person may not see keeps the document closed for them | `ComplianceDocumentTests.AFormThatAPersonMayNotSeeKeepsTheDocumentClosed` |
| A finding that a person may not see keeps the document closed for them | `ComplianceDocumentTests.AFindingThatAPersonMayNotSeeKeepsTheDocumentClosed`, `ComplianceDocumentTests.AFindingThatIsNotFoundKeepsTheDocumentOfAnInspectionClosed` |
| It says that it is no certificate, in each language | `CompliancePdfTests.EveryLanguageSaysThatItIsNoCertificate` |
| The database keeps a snapshot from changing | `FindingIsolationTests.TheRecordsOfBeforeStay`, `FindingIsolationTests.TheWorkerOnlyAddsTheFileToARecord` |

## Alternatives Considered

### Alternative 1: Draw the PDF from the present data when somebody opens it
- **Pros**: No table and no file.
- **Cons**: Reopened work, a changed name or a later finding changes what was approved.
- **Why not**: A record that changes is no record.

### Alternative 2: Make the file inside the approval
- **Pros**: The file is there at once.
- **Cons**: A fault or a slow store stops the closing of work.
- **Why not**: The closing matters more than its print.

### Alternative 3: Let the worker read the data when it makes the file
- **Pros**: No snapshot in the database.
- **Cons**: Between the approval and the worker the work can be opened again, and the worker would need rights to read forms,
  answers and findings.
- **Why not**: The file would sometimes describe another state than the approved one.

### Alternative 4: Leave the hidden content out of the file for this reader
- **Pros**: Everybody who sees the work gets a file.
- **Cons**: Two people hold two different files of the same record.
- **Why not**: Nobody could tell which of them is the record.

## Consequences

### Positive
- What was approved can be shown as it was, also after the work was opened again.
- The worker needs no new rights to read work.

### Negative
- The names of persons stay in the snapshots after a member leaves.
- Each approval stores its content twice, as rows and as a snapshot.

### Risks
- A photo is only named. When its file is deleted later, the record still says that there was one.
- A file that somebody removes from the store by hand is not made again, because the row says that it is there.

## Amendment 2026-12-26: sensitive categories

A planner opens every record of a site, except one that names a form or a finding of sensitive work of other teams. The
record names corrective work only by its number
(`ComplianceDocumentTests.AFindingOfSensitiveWorkKeepsTheDocumentClosedForPlannersToo`).
