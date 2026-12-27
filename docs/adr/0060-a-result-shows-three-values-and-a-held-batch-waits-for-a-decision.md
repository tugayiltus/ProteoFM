# ADR-0060: A result shows three separate values, and a held batch waits for a decision of its own

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

A finished inspection (ADR-0042) has answers, evidence, a score and findings (ADR-0045), but no single page that says how much was
filled, how good it was and whether something critical failed. People mix these up: a form that is 100% filled can still have failed.
Customers want to read one result without an account. When a check of goods fails, the batch has to be put apart, and nobody may use
it because some work order was closed. The application records what people measured against the limits of their organization. It
cannot know whether a product is safe.

## Decision

- **Three values, none of which changes another.** Completion counts the visible questions that apply and are answered. The
  conformity score comes from the weights of the procedure. A critical failure is its own mark. The page also shows whether the
  inspection is nonconforming. 100% appears only when nothing is open.
- **Open questions are listed with a reason**: required, left empty, photo missing, file refused or not valid. Optional gaps are
  listed too. A required gap refuses the hand-in, as before. A question that somebody marked as not applicable is listed with the
  reason of that person and is not counted.
- **The result is read, not stored.** Everything comes from the version of the procedure that was filled and from the last revision
  of the answers. Neither can change after the hand-in, so a new version of the procedure changes no old page and no old PDF.
- **A link shares one result with one named recipient.** It uses the means of the links for guests (ADR-0049): a random code that is
  shown once, of which only the hash is stored, and a database policy that finds the row by this hash. It ends after 1 to 90 days
  and can be withdrawn. Withdrawing waits for a reader who is opening it, and nobody opens it afterwards. Each opening and each print
  is a row. A wrong, an ended and a withdrawn code get the same answer `result_link.invalid`.
- **A link shows less than the organization sees.** It leaves out the instructions, responsible roles and files of the procedure and
  everything about work orders. Work of a sensitive category cannot be shared, and an existing link closes when the category becomes
  sensitive.
- **A hold is a case of its own.** `hold_rules` says for a procedure which failures hold a batch and which question names it. The
  organization sets the rule; without one nothing is held. The hand-in opens the case in the same transaction, makes the corrective
  work of the findings and one work order to put the batch apart. A unique index allows one case for each inspection.
- **Isolation and decision are two rows.** Somebody who works on the isolation or plans it confirms that the batch stands apart.
  Somebody with the permission `DecideQualityHolds` releases or rejects it with a reason. A release needs the confirmation, a
  rejection does not. Each row is only added, and the state of the case follows from them. The state of a work order is never asked.
- **The application makes no promise.** The result page, the shared page and the page of a held batch carry the notice
  `inspection.no_safety_decision`. No page speaks of a block in another system, because there is no confirmed integration.

| Method and path | Who | What it does |
| --- | --- | --- |
| `GET /inspections/{id}/result` | Readers of the inspection | The page |
| `GET`, `POST /inspections/{id}/result-links` | Planners of the site | Lists the links, makes one |
| `GET /result-links/{id}/openings`, `POST /result-links/{id}/revoke` | Planners of the site | The record of openings, the withdrawal |
| `POST /guest/results/open`, `POST /guest/results/print` | Whoever has the code | The shared result, its PDF |
| `GET`, `PUT /procedures/{id}/hold-rule` | Administrators of procedures | The rule |
| `GET /quality-holds`, `GET /quality-holds/{id}` | Readers of the inspection | The queue, one case |
| `POST /quality-holds/{id}/confirm-isolation` | The assignee of the work, planners, quality | The confirmation |
| `POST /quality-holds/{id}/decide` | `DecideQualityHolds` | The decision |

## Test plan

| Sentence | Test |
| --- | --- |
| 12 of 14 applicable questions are 86% | `InspectionSummaryTests.TwelveOfFourteenAreEightySixPercent` |
| Two empty optional questions and a failed critical item stay separate | `InspectionResultPageTests.CompletionScoreAndCriticalFailureStandApart` |
| A new version changes no old PDF and no old label | `InspectionResultPageTests.ANewVersionChangesNoOldResult` |
| A withdrawn recipient opens nothing | `ResultLinkTests.AWithdrawnRecipientOpensNothing` |
| Without a quality decision the hold stays | `QualityHoldTests.OnlyAQualityDecisionLiftsTheHold` |
| Closed work releases nothing | `QualityHoldTests.ClosingTheWorkReleasesNothing` |
| A repeated event makes one case | `QualityHoldTests.ARepeatedEventMakesOneCase`, `QualityHoldTests.TwoHandInsAtOnceMakeOneCase` |
| The database keeps what was shared and decided | `ResultIsolationTests` |

## Alternatives Considered

### Alternative 1: One percentage for the whole result
- **Pros**: One number is quick to read.
- **Cons**: A complete form with a critical failure looks good, and an empty optional question looks like a failure.
- **Why not**: The three questions have different answers.

### Alternative 2: Release the batch when its work is closed
- **Pros**: No further step and no further table.
- **Cons**: Whoever closes a work order would release a product without being asked about it.
- **Why not**: The work says that something was done, not that the batch is good.

### Alternative 3: Send the PDF as an attachment
- **Pros**: The recipient needs no link.
- **Cons**: A sent file cannot be withdrawn, never ends, and nobody knows who opened it.
- **Why not**: The link has to end and to leave a record.

## Consequences

### Positive
- Food, technical and general checks use the same engine. A hold is a setting of the organization, not a sector.
- Who isolated and who decided can always be shown, because the rows never change.

### Negative
- The application does not send the link. The planner copies the address, which is shown once.
- Two inspections of the same batch make two cases, and each needs its decision.
- A wrong decision cannot be corrected in the application. A new inspection opens a new case.

### Risks
- A recipient is named, not checked. Whoever gets the address opens the result until it ends or is withdrawn.
- The PDF of the recipient is the one of the organization and holds the names that stand in the record.
- The same person may confirm the isolation and release the batch when the roles of an organization allow both.
- A batch whose question was left empty is held without a name. The case shows that the name is missing.
