# K2 Requests and Work Orders Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task by task.
> Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A requester reports a problem in the portal, a planner decides about it, and planners create, assign, change
and cancel work orders, all on one kind of record with one number.

**Architecture:** One table `work_orders` holds requests and manual work. `WorkOrderRules` is a pure class and the only
authority about transitions. The portal has its own service and its own answer type, so an internal field cannot reach
it by accident. Changes, audit events and outbox events are saved in one transaction through `OrganizationAccess`.

**Tech Stack:** as in K1. No new package.

**Spec:** `ProteoFM-FINAL.md`, card K2, role matrix, table of transitions, F1-07 to F1-11, API-030 to API-034,
API-045 to API-073, API-107 to API-109.

## Global Constraints

- One record and one identity: approval, rejection, cancellation and reopening never change the id or the number.
- Requests and manual work take their number from one atomic counter per organization and year.
- States: `PendingApproval`, `Open`, `Assigned`, `Viewed`, `InProgress`, `OnHold`, `Postponed`, `PendingReview`,
  `Closed`, `Rejected`, `Cancelled`. `Rejected` and `Cancelled` are final.
- A person gives `Assigned`. No person, also with a queue, gives `Open`.
- Assignment in `Open`, `Assigned`, `Viewed`, `InProgress`, `OnHold`. Editing and cancelling in these and `Postponed`.
- A conflict of version or transition gives 409, an invalid target 422.
- Type keys, once per organization: `preventive`, `corrective`, `predictive`, `calibration`, `inspection`,
  `compliance`, `emergency`, `service_request`. An organization can add own types.
- Priorities: `None`, `Low`, `Medium`, `High`, `VeryHigh`.
- Title 200, description and solution 4000, reason 1000, comment 2000 characters. Estimate 1 to 10,080 minutes.
- A bulk action takes 1 to 50 different records. A wrong size or id refuses everything before the first write. After
  that each record is authorized, saved and reported on its own.
- Only a member of the queue with an active `Technician` role at the facility can be assigned from it or claim.
  A planner or administrator role alone does not make a technician.
- The portal never returns an internal note, a file of the work, a cost or details of staff.

## Decisions

- The number is shown as `2026-00042`: year in the time zone of the organization, then the count with at least five
  digits. The specification names no form.
- Claiming (API-109) is listed under K3, but the card K2 describes its rules. It is built here, with the queue.
- Comments (API-111, API-112), work files, start, hold, delivery, closing, deadlines from SLA and recurrence belong to
  K3. K2 keeps an internal note and a message for the requester with the decision.
- A request needs a facility, a category, a title and a description. Location and asset are optional.
- The type of a request is `service_request` until the planner chooses another one at the approval.
- An assignment names at most one person and at most one queue, which is a team or a department.
- A technician sees the work assigned to them and the open work without a person in their own queues.
- "Similar" are undecided or running records of the same facility with the same asset, or without an asset the same
  category and location, at most five.
- The due date is an instant. The page takes date and time in the time zone of the facility.

## Review Focus

- The same photo or form sent twice by an impatient person: one request, no second number (Task 3).
- A person whose role ends while they are assigned: the work stays, the planner sees that the person is inactive, and
  the person cannot open it any more (Task 6).
- An asset moved to another facility after the request: the record keeps its facility and an edit says why the asset is
  refused (Task 5).
- Two records of a bulk action are changed by someone else meanwhile: these two report a conflict, the others are saved
  (Task 7).
- The first number on New Year's Eve in another time zone than UTC (Task 2).

## Files

New module folder `src/ProteoFM.Modules/WorkOrders/`: `WorkOrder.cs`, `WorkOrderRules.cs`, `WorkOrderNumbers.cs`,
`WorkOrderReader.cs`, `WorkOrderService.cs`, `AssignmentService.cs`, `BulkService.cs`, `RequestService.cs`,
`ApprovalService.cs`, `RequestCategory.cs`, `WorkType.cs`, `WorkOrderTemplate.cs`, `CatalogService.cs`,
`TemplateService.cs`. Endpoints in `src/ProteoFM.Api/WorkOrders/`. Pages in `web/src/features/{requests,approvals,
workOrders,workCatalog}/`.

Each task ends with: `tools/api-types.sh` and `tools/reference.sh` when the contract or the database changed, the named
test classes, `tools/lint.sh`, a review of the own diff, the full check `tools/verify.sh`, a line in
`docs/execution-progress.md`, a local commit with named paths. New tables get `tenant_id`, a policy, column rights, an
isolation test and a line in `database-notes.json`. New errors, screens and texts go into their documents and the five
languages.

### Task 1: Request categories and work types

**Files:** `RequestCategory.cs`, `WorkType.cs`, `CatalogService.cs`, `TenantBootstrapper.cs`, migration `WorkCatalog`;
pages `/admin/request-categories`, `/admin/work-types`; `WorkCatalogTests`, `workCatalog.test.tsx`.

**Produces:** `enum WorkPriority`; `RequestCategory(Id, TenantId, Name, Priority, IsActive, Version)`;
`WorkType(Id, TenantId, Key?, Name?, IsActive, Version)`: a system type has a key and is named by the translations, an
own type has a name. API-030 to API-034 and API-045 to API-049. Reading: `CreateRequests` or `ViewWorkOrders`; writing:
`ManageCategories`.

- [ ] Failing tests: a new organization and one that existed before the migration have the eight keys once; a system
  type cannot be renamed (409 `work_type.system`); `service_request` cannot be deactivated (409); a name used twice
  gives 409; a requester reads active categories and changes none; another organization sees nothing.
- [ ] Implement service, migration with the eight rows for present organizations, endpoints, pages. Check and commit.

### Task 2: The record, its number and its rules

**Files:** `WorkOrder.cs`, `WorkOrderRules.cs`, `WorkOrderNumbers.cs`, migration `WorkOrders`; unit
`WorkOrderRulesTests`, `WorkOrderNumbersTests`. ADR-0018: one record for requests and work.

**Produces:**

- `WorkOrder`: `Id, TenantId, Year, Sequence, IsRequest, Status, FacilityId, LocationId?, AssetId?, CategoryId?,
  WorkTypeId, Priority, Title, Description, DueAt?, EstimateMinutes?, AssigneeId?, TeamId?, DepartmentId?, CreatedBy,
  CreatedAt, DecidedAt?, RequesterMessage?, InternalNote?, CancelReason?, Version`. Unique `(tenant, year, sequence)`.
  Check: not both team and department; `Assigned` needs an assignee; `Open` has none.
- `enum WorkOrderAction { Approve, Reject, CancelRequest, Assign, Edit, Cancel, Claim }`;
  `WorkOrderRules.Allows(WorkOrderStatus, WorkOrderAction) : bool`;
  `WorkOrderRules.StatusFor(Guid? assigneeId) : WorkOrderStatus`.
- `WorkOrderNumbers.TakeAsync(Guid tenantId, CancellationToken) : Task<(int Year, int Sequence)>`, one
  `INSERT ... ON CONFLICT DO UPDATE ... RETURNING` in the transaction of the record.

- [ ] Failing unit test: a table of all 11 states times all 7 actions, written out from the constraints above.
- [ ] Failing tests against PostgreSQL: 20 parallel numbers are 1 to 20 without a gap; a rolled back record leaves no
  gap; two organizations count apart; at 2026-12-31 22:30 UTC an organization in Istanbul gets year 2027.
- [ ] Implement. Check and commit.

### Task 3: Requests of the portal, server

**Files:** `RequestService.cs`, `FileService.cs`, `StoredFile.cs` (`FilePurpose.Request`, `WorkOrderId?`), migration
`RequestFiles`; `RequestTests`.

**Produces:** `NewRequest(FacilityId, LocationId?, AssetId?, CategoryId, Title, Description)`;
`PortalRequest(Id, Number, Status, Title, Description, CategoryName, Place, Asset?, Message?, CreatedAt, DecidedAt?,
Files, CanChange, Version)` with `enum PortalStatus { Waiting, Accepted, InProgress, Done, Rejected, Cancelled }`.
API-056 to API-062. A photo is an image, at most ten for one request.

- [ ] Failing tests: a location or asset of another facility gives 422; a facility without the right gives 403; an
  inactive category gives 422; the same idempotency key gives one record; the request of another person gives 404; the
  JSON of the answer has exactly the names above, also with an internal note on the record; a photo and a cancellation
  after the decision give 409; a PDF gives 422; the request asset of an unseen facility gives 404; a file of a request
  is refused to other requesters.
- [ ] Implement. Check and commit.

### Task 4: Approvals

**Files:** `ApprovalService.cs`, `ApprovalTests`; pages `/portal/requests`, `/portal/requests/new`,
`/portal/requests/:id`, `/operations/approvals`; `web/src/features/requests/requests.test.tsx`, `approvals.test.tsx`,
`requests.spec.ts`.

**Consumes:** Task 2 rules, Task 3 requests. **Produces:** `Assignment(AssigneeId?, TeamId?, DepartmentId?)`;
`AssignmentRules.RequireAsync(Assignment, Guid facilityId, CancellationToken)`, used by Tasks 5 to 7;
`Approval(Version, Priority, WorkTypeId, Assignment, Message?, InternalNote?)`; `Rejection(Version, Reason,
InternalNote?)`. API-063 to API-065. Filters: facility, category, age, search.

- [ ] Failing tests: two approvals at the same time give one 200 and one 409, one record and the same number; approval
  and cancellation at the same time let one win; a rejection without a reason gives 422; a person of another facility,
  an inactive person, a person without the role `Technician` and a team of another facility give 422 and leave the
  request waiting; a planner of another facility gets 404; the requester reads the message and not the note.
- [ ] Failing page tests: the form is filled from the address of a scanned asset; leaving a filled form asks; the queue
  shows similar records; a decision that came too late shows the conflict and loads again.
- [ ] Implement server and pages. Check and commit.

### Task 5: Work orders: list, details, create, edit, cancel

**Files:** `WorkOrderReader.cs`, `WorkOrderService.cs`, `WorkOrderTests`; pages `/work-orders`, `/work-orders/new`,
`/work-orders/:id`; button on the page of an asset.

**Produces:** `WorkOrderFilter(Search, Status, Priority, FacilityId, AssetId, TeamId, DepartmentId, AssigneeId,
WorkTypeId, CategoryId, DueFrom, DueTo, Unassigned, IsRequest, Group)` with `enum WorkOrderGroup { AssignedToMe, MyTeams,
MyDepartments, MyRequests, CreatedByMe }`; `WorkOrderReader.Visible(AccessScope, ActiveSession)`, the single source of
what a person sees; `WorkOrderDetails`; API-066, API-067, API-069 to API-071, API-073.

- [ ] Failing tests: planner at A and technician at B sees all work at A and only own work at B; waiting requests are
  not in the list of work; a manual record starts `Open` or `Assigned` and `IsRequest` is false; asset and location of
  another facility give 422, also after the asset has moved; estimate 0 and 10,081 give 422; editing with an old
  version gives 409; each final state refuses edit and cancel with 409; a cancellation needs a reason; the history
  names who did what; every filter and group with two records.
- [ ] Implement server and pages. Check and commit.

### Task 6: Assignment and queues

**Files:** `AssignmentService.cs`, `AssignmentTests`; the assignment dialog in `workOrders/`.

**Produces:** `AssignAsync(ActiveSession, Guid id, AssignmentChange, WriteKey?, string, CancellationToken)`,
`ClaimAsync(ActiveSession, Guid id, int version, ...)`; API-068, API-072, API-109. API-068 lists only active
technicians of the facility, for `ManageWorkOrders`; this closes the open point that a planner cannot choose people.

- [ ] Failing tests: a new person takes the access of the old one and the history keeps both; removing the person gives
  `Open`; a reassignment in `InProgress` gives `Assigned`; `Postponed` refuses; two claims at the same time give one 200
  and one 409, and the other member no longer sees the work; a member of the queue without `Technician` at the facility
  and a technician outside the queue cannot claim; a person whose role ended cannot open the work.
- [ ] Implement server and pages. Check and commit.

### Task 7: Bulk assignment and cancellation

**Files:** `BulkService.cs`, `BulkTests`; selection in the list.

**Produces:** `BulkItem(Id, Version)`; `BulkResult(Id, IsDone, Code?)`; API-107, API-108.

- [ ] Failing tests: 0, 51, a repeated and an empty id give 422 and change nothing; of four records one is changed
  meanwhile, one is out of scope and one is final: the fourth is saved and the three have their own code; the same
  idempotency key gives the same results; the page keeps the refused records selected and names the reason of each.
- [ ] Implement server and pages. Check and commit.

### Task 8: Templates

**Files:** `WorkOrderTemplate.cs`, `TemplateService.cs`, migration `WorkOrderTemplates`; page `/admin/templates`;
`TemplateTests`, `templates.test.tsx`.

**Produces:** `WorkOrderTemplate(Id, TenantId, Name, Title, Description, WorkTypeId, Priority, EstimateMinutes?,
IsActive, Version)`; API-050 to API-055. Reading: `ManageWorkOrders`; writing: `ManageCategories`. A template fills the
form of a new work order; later changes of the template do not touch the record.

- [ ] Failing tests: name used twice gives 409; an inactive type gives 422; an inactive template is not offered; the
  form keeps what the person had typed until they confirm the template.
- [ ] Implement server and page. Check and commit.

### Task 9: Acceptance K2-T and final review

**Files:** `web/e2e/k2.spec.ts`, `web/src/shell/problems.test.tsx` (new pages), `docs/reference/test-ledger.md`.

- [ ] Browser test in Chromium and WebKit: a requester files a request with a photo, a planner approves it for a team,
  a member claims it, and the requester sees the same number and no internal note.
- [ ] Ledger lines for F1-07 to F1-11, SRC-L015 to SRC-L020, SRC-L029, SRC-L038, SRC-L039.
- [ ] Review of the whole card, fixes with a failing test first, full check, commit.
