# K3 Field Work, Closing and SLA Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task by task.
> Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A technician carries out assigned work on a phone and delivers it with evidence, another authorized person
closes it, and deadlines, escalations, notifications and simple recurrence run on their own.

**Architecture:** `WorkOrderRules` stays the only authority about transitions. `WorkOrderExecutionService` serves the
person who does the work, `ClosureService` the person who checks it. SLA time is computed by pure classes from
immutable versions of calendars and policies. The present worker gets one sweep for due events; each sweep locks its
row and writes state, audit event and outbox event in one transaction.

**Tech Stack:** as in K2. Task 11 needs a package for PDF; it is chosen there with an ADR.

**Spec:** `ProteoFM-FINAL.md`, card K3, table of transitions, role matrix, F1-12 to F1-14, F1-16, F1-19, F1-26,
API-035 to API-044, API-074 to API-106, API-110 to API-113 (API-109 exists since K2), SRC-L018 to L034, L082, L084.

## Global Constraints

- `Assigned` becomes `Viewed` only by the explicit action of the assignee, never by a GET, a list or another person.
- Start: `Assigned` or `Viewed` to `InProgress`. Hold with a reason: `OnHold`. Resume: `InProgress`. Submit with a
  summary and the required evidence: `PendingReview`. Close: `Closed`. Return with a reason: `InProgress`.
- A return starts no timer. `Closed` work is only reopened, with a reason: `Assigned` when the assignee is still
  eligible, else `Open` without a person.
- Who did the work or is assigned to it never closes, returns or reopens it, also not with an additional planner role.
- One open timer per organization and member, enforced by the database. A second one gives 409. Start and resume open
  it; hold, submit, reassignment and cancellation close it.
- Time entries are `Timer` or `Manual`. A manual one is positive and at most 1440 minutes.
- Only `Open`, `Assigned` and `Viewed` work can be postponed, to a time in the future.
- Published calendars and policies never change. Without a policy there is no target.
- One open SLA period per piece of work. Closing exactly at the target is in time, one minute later is a breach.
- Warnings and escalations only in `Open`, `Assigned`, `Viewed`, `InProgress`, `OnHold`; one record per work, period
  and level.
- Recurrence: every 1 to 365 days, weeks or months, by calendar or after closing, with an optional end. Calendar mode
  needs a local minute from 0 to 1439. Missed periods are not produced in bulk.
- A comment mentions at most 20 authorized people. A PDF goes to at most 10 authorized members, only by a planner, and
  access is checked again when it is sent.
- One notification per event and recipient, in the language of the recipient and by their present rights. A failure of
  mail does not stop it.

## Decisions

- "Who did the work" is the assignee, whoever submitted it, and everybody with a time entry on it.
- Evidence counts when the assignee uploaded it after the latest start of the current round. A round begins with the
  first start, with a return and with a reopening. So an earlier photo stays visible and does not count again.
- Requirements for evidence stand on the request category: photo, closure code, least minutes. A solution summary is
  always required. Work without a category needs only the summary.
- Hold reasons are fixed keys: `parts`, `access`, `vendor`, `approval`, `other`. The policy names those that pause it.
- The escalation levels are 1 to 3. A level has a threshold in percent of the resolution time and its recipients.
- The simple recurrence copies the fields of the source work, not its evidence, comments or times.
- Drawing on a photo (SRC-L033) is shared with M3. K3 stores photos as evidence; the drawing tool is built in M3.
- Push messages (SRC-L082) belong to N1. K3 has application notifications and mail.

## Review Focus

- The phone loses its connection after "Submit": the same key sent again gives one delivery, not two (Task 3).
- Two devices of one person start different work at the same moment: one timer, the other gets 409 (Task 2).
- The person loses the role while the timer runs: the timer is closed, and the work can be reassigned (Task 2).
- A period runs across the change to summer time, a holiday and a night: the target is right (Task 6).
- The worker was off for three days: due work returns once, levels are recorded once, recurrence gives one piece of
  work and not three (Tasks 5, 8 and 10).

## Tasks

Every task: failing tests first, then code, `tools/lint.sh`, the named tests, own review, full check, local commit,
progress record and dashboard. Interface texts in five languages, new codes in `errors.md`, screens in `screens.md`,
new tables with row-level security, column rights, isolation test and notes.

### Task 1: Rules of field work and closing

**Files:** `WorkOrderRules.cs`; unit `WorkOrderRulesTests`.
**Produces:** `WorkOrderAction` with `View, Start, Hold, Resume, Submit, Close, Return, Reopen, Postpone`;
`WorkOrderRules.MayReview(Guid userId, Guid? assigneeUserId, IReadOnlySet<Guid> workers) : bool`.

- [ ] Failing test: a table of all 11 states times all actions, written out from the constraints.
- [ ] Failing test: the assignee and every worker may not review; another person may.
- [ ] Implement. The rules have no use on their own, so they are committed together with Task 2.

### Task 2: View, start, hold, resume and time

**Files:** `WorkOrderExecutionService.cs`, `TimeEntry.cs`, migration `TimeEntries`; `AssignmentService`,
`WorkOrderService` (close the timer); `ExecutionTests`. API-100 to API-103, API-105, API-106.
**Produces:** `TimeEntry(Id, TenantId, WorkOrderId, UserId, Kind, StartedAt, EndedAt?, Minutes?, Note?)`, partial unique
index `(tenant_id, user_id) WHERE ended_at IS NULL`; `TimeEntries.CloseOpenAsync(Guid workOrderId, CancellationToken)`.

- [ ] Failing tests: GET and another person leave `Assigned`; view by the assignee gives `Viewed`; start opens a timer;
  two parallel starts give one 200 and one 409; hold without a reason gives 422; hold, reassignment and cancellation
  close the timer; 0 and 1441 minutes give 422, 1 and 1440 pass; a technician without the assignment gets 403 or 404;
  the end of the role closes the timer.
- [ ] Implement.

### Task 3: Evidence, closure codes and submission

**Files:** `ClosureCode.cs`, `ClosureCodeService.cs`, `RequestCategory` (`RequiresPhoto`, `RequiresClosureCode`,
`LeastMinutes?`), `StoredFile` (`FilePurpose.Work`), migration `Evidence`; gateway rule for uploads in
`deploy/Caddyfile`; page `/admin/closure-codes`; `SubmissionTests`. API-035 to API-039, API-074, API-075, API-104.

- [ ] Failing tests: each missing requirement gives 422 with its own code; a photo of the planner, of the requester or
  of the round before a return does not count; a new one does; an inactive code gives 422; submission closes the timer;
  the same key twice gives one delivery; a requester cannot list or open work files; the deployment test sends a work
  photo above 1 MB.
- [ ] Implement.

### Task 4: Close, return and reopen

**Files:** `ClosureService.cs`, `ClosureTests`. API-076, API-078, API-079.
**Consumes:** `MayReview`, `TimeEntries`.

- [ ] Failing tests: assignee, submitter and a former worker with a planner role get 403; another planner closes; close
  and return at the same moment let one win; a return keeps evidence and starts no timer; reopening gives `Assigned`
  or, with an ineligible assignee, `Open` without a person; closing and reopening appear in the history of the asset;
  the portal shows the new state.
- [ ] Implement.

### Task 5: Postponing and the sweep of the worker

**Files:** `PostponeService.cs`, `DueSweep.cs`, `src/ProteoFM.Worker/SweepWorker.cs`, migration `Postponement`;
`PostponeTests`. API-110.
**Produces:** `DueSweep.RunAsync(CancellationToken) : Task<int>`, one transaction per row with
`FOR UPDATE SKIP LOCKED`; Tasks 8 and 10 add their own due rows to it.

- [ ] Failing tests: a past time and work in progress are refused; at the time it returns to the eligible person or to
  the queue; two workers at once give one audit event.
- [ ] Implement.

### Task 6: Calendars and the computation of time

**Files:** `Sla/WorkCalendar.cs`, `Sla/WorkingTime.cs`, `Sla/CalendarService.cs`, migration `Calendars`; page
`/admin/calendars`; unit `WorkingTimeTests`, `CalendarTests`. API-080 to API-084.
**Produces:** `WorkingTime.Add(DateTimeOffset from, TimeSpan working, CalendarVersion) : DateTimeOffset`;
`WorkingTime.Between(DateTimeOffset, DateTimeOffset, CalendarVersion) : TimeSpan`.

- [ ] Failing tests: night, weekend, holiday, both changes of summer time, start outside working hours, a calendar
  without working time refused; a published version cannot be changed or deleted (409), a draft can.
- [ ] Implement.

### Task 7: Policies and periods

**Files:** `Sla/SlaPolicy.cs`, `Sla/SlaPeriod.cs`, `Sla/PolicyService.cs`, `Sla/SlaClock.cs`, migration `Sla`; calls in
approval, assignment, execution, closing, postponing, change and cancellation; page `/admin/sla`; `SlaTests`. API-085
to API-089. ADR: immutable versions and periods.
**Produces:** `SlaClock` with `StartAsync, RespondAsync, PauseAsync, ResumeAsync, CompleteAsync, CancelAsync,
RecalculateAsync`, all inside the transaction of the caller.

- [ ] Failing tests: a request starts with the priority of its category; the first response is the decision, for
  manual work the first person; no policy, no target; a manual due date hides the target and its removal brings it
  back; a new version leaves running work alone; a new priority uses the same version and is recorded; only pausing
  reasons stop the clock; closing at the target is in time, a minute later is a breach; reopening opens a new period
  without a response target and leaves the old one as it is; two open periods are refused by the database.
- [ ] Implement.

### Task 8: Escalation

**Files:** `Sla/EscalationRuleSet.cs`, `Sla/EscalationService.cs`, `DueSweep`, migration `Escalations`; page
`/admin/escalations`; `EscalationTests`. API-077, API-090 to API-093.

- [ ] Failing tests: a written timeline with a holiday, a pause and three levels; each level once, also with two
  workers and after three days off; nothing in `Postponed`, `PendingReview`, `Closed`; manual escalation needs a
  reason and `ManageWorkOrders`.
- [ ] Implement.

### Task 9: Comments, notifications and preferences

**Files:** `WorkOrders/CommentService.cs`, `Notifications/*`, migration `Notifications`; mail texts in five languages;
pages `/notifications`, `/profile/notifications`; `CommentTests`, `NotificationTests`. API-094 to API-099, API-111 to
API-113.

- [ ] Failing tests: 21 mentions and a person without access give 422; candidates are only people with access; an event
  delivered twice gives one notification; "read" touches only the own ones; a lost right hides text and link; each
  preference works alone; a mail server that is down leaves the notification in place; the text is in the language of
  the recipient; a comment never reaches the portal.
- [ ] Implement. This includes the reminder of a work order that K2 left open (SRC-L017).

### Task 10: Recurrence

**Files:** `WorkOrders/Recurrence.cs`, `RecurrenceService.cs`, `RecurrenceSweep.cs`, migration `Recurrence`;
`RecurrenceTests`. API-040 to API-042.

- [ ] Failing tests: calendar and closing mode apart; 31 January plus a month; the local minute across summer time; 0
  and 366 refused; the end date; stop; a changed rule is a new version; two workers give one piece of work; three
  missed periods give one.
- [ ] Implement.

### Task 11: PDF and mail

**Files:** `WorkOrders/WorkOrderPdf.cs`, `PdfMailService.cs`; `PdfTests`. API-043, API-044. ADR: the package, with its
licence, its fonts for all five languages and its work in the container.

- [ ] Failing tests: the text of the PDF has number, title and Turkish letters; no access, no PDF; 11 recipients and a
  technician as sender are refused; a recipient who lost access before sending gets nothing.
- [ ] Implement.

### Task 12: Pages of the field and of the review

**Files:** `/field/my-jobs`, `/field/my-jobs/:id`, actions, times, files, comments, SLA and history on the page of the
work order; `field.test.tsx`, `field.spec.ts`.

- [ ] Failing tests: only the own work, ordered by priority and due date; only possible actions are offered; a lost
  connection is never shown as saved, and the retry sends the same key; reasons are required; keyboard, narrow screen
  and accessibility check in both browsers.
- [ ] Implement.

### Task 13: Acceptance K3-T and review of the card

- [ ] `web/live/field.spec.ts` on a fresh installation in Chromium and WebKit: two technicians, one claims; view,
  start, hold, resume, photo, submit; own closing refused; return with the old evidence kept; close; reopen with the
  first SLA period unchanged; the notification arrives.
- [ ] Review of the whole card, ledger rows, full check, commit.

## Order and coverage

Tasks run in the order above; 12 may take a page forward when its server part is ready. F1-12 and F1-13: Tasks 2, 3,
12. F1-14: Task 4. F1-16 and F1-26: Task 9. F1-19: Tasks 6 to 8. K3-T: Task 13.
