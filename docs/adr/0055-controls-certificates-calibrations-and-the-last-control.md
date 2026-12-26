# ADR-0055: A control runs beside maintenance, and only a new control changes a failed one

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

An asset needs more than maintenance. A law, a standard or the house rules ask that somebody looks at it in a period of its
own: a company comes for the lift, a member tests the smoke detectors, a thermometer is compared with a reference. The papers
that come with it end one day and are replaced by newer ones. Maintenance plans (ADR-0035) and inspections (ADR-0042) do not
fit: a maintenance plan moves on when its work is done, so a control inside it would end with the maintenance.

Some work also needs a second look before anybody relies on it. The person who repaired something is not the right one to
say that it is safe. When that look fails, the finding, its preventive action (ADR-0045) and the next look belong together.

## Decision

**A control plan knows nothing of maintenance.** It names the asset, the type of the control, the standard, a period, the
next day and a reminder. Its inspector is either one member who works at the site or the name of an outside body, never both.
No work order and no maintenance plan refers to it, so nothing there can end, move or delay it.

**Only a control that passed moves the due day.** The next day counts from the day of the control. A failed control is
recorded and leaves the due day, so the plan stays due. A record that is entered late never takes the due day back. Records
cannot be changed.

**One reminder goes out per due day.** The worker tells the inspector and whoever plans at the site of the asset. A new due
day or a new distance starts it again. The page shows what is late.

**A day is a day at the site.** What is late, what ends soon and what lies in the future is decided by the present day in the
time zone of the facility where the asset stands. A reminder goes out there at 06:00.

**An asset out of use sends no reminder.** The worker looks at it again each day, and the due day stays. So a reminder that
became due in the meantime goes out within a day after the asset is back. The pages show the same as before.

**A certificate is a row, its content is a version.** Renewing adds a version with its number, validity and file. No version
changes and none is deleted, also after its end. The list of what ends soon looks at the newest version only.
Whoever plans at the site is told once when the newest version comes into that list, 60 days before its last day. A renewal
starts the reminder again. A version that was replaced or has ended sends nothing.

**The server compares a calibration.** A person sends the reference value, the tolerance and the measured value in one unit.
The server and a check in the database decide whether the value lies inside; the boundary belongs to the inside. A value
outside opens one finding in the same transaction. The same measurement cannot be recorded twice, also with another request.

**A version of a procedure can ask for a last control.** It names the procedure of that control. Submitting the work writes
an event in the same transaction, with the newest version of the control procedure at that moment. The worker makes one last
control from it. A unique index on the work and the moment of its finish holds when the event arrives twice or two workers
run.

**Somebody else makes the last control.** A planner assigns it. Whoever submitted the work, recorded time on it, or ever
had it is refused, also when it went on to somebody else before it began. The stored history of the work tells who had it. The
same holds for whoever corrected or verified a finding of the work, and for its corrective work. The control itself is an ordinary inspection, so its form, evidence, seal and findings are those that exist.

**A result is read, never written.** A last control has passed when its inspection was handed in without a finding, and failed
when it left one. Nothing stores the word. Verifying the corrections does not change a failed control: once every finding of
it is closed, a new last control follows that names the failed one. A correction of such a finding needs a preventive action.
One history of the work shows the controls, their findings, the preventive actions and the repeated controls.

**Work that goes back takes its last control along.** Returning, reopening or cancelling the work cancels a last control
without a result, with the reason. The next finish asks for a new one.

**No answer promises conformity.** Each answer about a control, a certificate or a calibration carries
`compliance.no_guarantee`. The pages show its text: the record is no guarantee that a law or a standard is met.

### Routes

All stand below `/api/v1/orgs/{orgId}`.

| Method and path | Right | Purpose |
| --- | --- | --- |
| `GET /controls`, `GET /controls/{id}`, `GET /controls/{id}/records` | `assets.view` | Plans and what their controls found |
| `POST /controls`, `PUT /controls/{id}` | `assets.manage` | Add or change a plan |
| `POST /controls/{id}/records` | The inspector or `assets.manage` | Record a control |
| `GET /certificates`, `GET /certificates/{id}`, `GET /certificates/expiring` | `assets.view` | Certificates with all versions, and what ends soon |
| `POST /certificates`, `POST /certificates/{id}/renew` | `assets.manage` | Add a certificate or its next version |
| `POST /certificates/{id}/versions/{versionId}/files` | `assets.manage` | Add the file of a version, once |
| `GET /calibrations`, `GET /calibrations/{id}` | `assets.view` | Measurements |
| `POST /calibrations` | A technician of the site or `work_orders.manage` | Record a measurement |
| `GET /last-controls`, `POST /last-controls/{id}/assign` | `work_orders.manage` | Last controls without a result, and who makes them |
| `GET /work-orders/{id}/last-controls` | Whoever may see the work | The history of its last controls |

### Proof

| Sentence | Test |
| --- | --- |
| Closing maintenance does not stop a control | `ControlPlanTests.ClosingMaintenanceNeitherEndsNorMovesAControl` |
| An old certificate stays in the history after its end | `CertificateTests.AnOldVersionStaysAfterItsEnd` |
| No record promises official conformity | `ControlPlanTests.EachAnswerSaysThatItIsNoGuarantee`, `CertificateTests.EachAnswerSaysThatItIsNoGuarantee`, `CalibrationTests.EachAnswerSaysThatItIsNoGuarantee` |
| The reminder of a certificate goes out once and follows its renewal | `CertificateReminderTests` |
| A day is a day at the site | `ControlPlanTests.TheDayIsTheOneOfTheSite`, `CertificateReminderTests.TheDayIsTheOneOfTheSite` |
| Whoever had a part in the work does not make its last control | `LastControlTests.WhoeverHadTheWorkBeforeCannotMakeTheControl`, `LastControlTests.WhoeverCorrectedOrVerifiedAFindingOfTheWorkCannotMakeTheControl` |
| One finish event does not make two controls | `LastControlTests.TheSameFinishOpensOneControlWhenItArrivesTwice`, `LastControlTests.TwoWorkersOpenOneControl` |
| The failed control, the preventive action and the new control stand in one history | `LastControlTests.TheFailureThePreventionAndTheNewControlStandInOneHistory` |
| A failed result does not become a passed one | `LastControlTests.AFailedControlStaysFailedAfterItsCorrection` |

## Alternatives Considered

### Alternative 1: A control as a kind of maintenance plan
- **Pros**: One schedule, one sweep, one page.
- **Cons**: A maintenance plan can move on from the day its work was closed.
- **Why not**: The control would move with the maintenance, which is exactly what must not happen.

### Alternative 2: Store the result of a last control
- **Pros**: A list can filter on one column.
- **Cons**: Two places can disagree, and an update could turn a failure into a success.
- **Why not**: The handed-in inspection cannot change, so reading the result from it needs no rule to protect it.

### Alternative 3: Hold the closing of the work until the last control passed
- **Pros**: Nobody can close work whose control is open or failed.
- **Cons**: A failed control would block its work until a corrective order elsewhere is done.
- **Why not**: The card asks for the control at the finish and for its history, not for a new gate. The history shows an open
  or failed control to whoever closes the work.

## Consequences

### Positive
- Controls, papers and measurements of an asset are kept apart from its maintenance and stay after it.
- Every failure leads to a finding with an owner and a day, with the tools of ADR-0045.

### Negative
- An asset can have a maintenance plan and a control plan for the same day. People see both.
- A last control waits for a planner who assigns it. The server does not choose somebody.

### Risks
- People may read a valid certificate as proof of conformity. Each answer and page says that it is none.
- A wrong record of a control or a measurement cannot be changed. A second record with a note corrects it.
