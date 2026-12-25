# K4 Dashboard and Reports Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task by task.
> Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Everybody sees the figures of the work they are responsible for, opens exactly the records behind a figure, and
people with the right for reports download them as CSV or XLSX.

**Architecture:** `WorkOrderReader.QueryAsync` is the only query for the list, the cards, the report and the export.
`WorkMeasures` holds the state sets, the date fields and the days of a site. The services in `Modules/Reports` only count,
group and format what that query returns. Rights are read in the transaction of every request, so nothing is cached.

**Tech Stack:** as in K3. No new package: XLSX is written with `ZipArchive` and `XmlWriter` (ADR-0024).

**Spec:** `ProteoFM-FINAL.md`, card K4, rules of measurement, role matrix, F1-15, F1-17, F1-26, F1-27, API-114 to API-118.

## Measures

| Measure | States | Date field for a period |
| --- | --- | --- |
| `Open` | `Open`, `Assigned`, `Viewed`, `InProgress`, `OnHold`, `Postponed`, `PendingReview` | none, as of now |
| `Unassigned` | as `Open`, without a person | none, as of now |
| `Overdue` | as `Open`, due date before now | none, as of now |
| `DueToday` | as `Open`, due on the present day of the site | due date |
| `WaitingForApproval` | `PendingApproval` | none, as of now |
| `Completed` | `Closed` | `ClosedAt` |
| `Cancelled` | `Cancelled` | time of the audit event of the cancellation |

- The due date is the one that a planner has set, otherwise the resolution target of the latest SLA period. While that
  period is paused, its target is compared with the beginning of the pause.
- `Overdue`, `Unassigned` and `DueToday` are parts of `Open` and may overlap. They are never added up.

## Period

- `today=true`, or `from` and `to`. The first day begins at midnight of the site, the last day ends before the next
  midnight. Two sites with different time zones have different moments for the same day.
- Work belongs to a period when it was created before the end and was not closed or cancelled before the beginning.
  Every measure narrows this set, so each record counts once in the total, however many measures, teams or persons show it.
- Requests that wait are not work and only part of the measure `WaitingForApproval`.
- A request that was rejected, or withdrawn before anybody approved it, never was work. It is in no figure, no report and
  no export, with and without a period. The plain list of work still shows it. A list that is opened with a measure or a
  period shows the same records as the card.
- Days outside 1900 to 2999, `from` after `to`, and `today` together with a day give 400 `validation.failed`.

## Endpoints

All below `/api/v1/orgs/{orgId}`.

| ID | Request | Answer | Right |
| --- | --- | --- | --- |
| API-114 | `GET /work-orders/summary` `GetWorkOrderSummary` | `WorkOrderSummary` | `ViewWorkOrders` |
| API-115 | `GET /activities` `ListActivities` | `Page<ActivityItem>` | `ViewWorkOrders` or `ViewAssets` |
| API-116 | `GET /dashboard` `GetDashboard` | `Dashboard` | member; each part needs its own right |
| API-117 | `GET /reports/work-orders` `GetWorkOrderReport` | `WorkOrderReport` | `ViewReports` |
| API-118 | `GET /reports/work-orders/export` `ExportWorkOrderReport` | file | `ViewReports` |

`GET /work-orders` gets `measure`, `today`, `from` and `to`. The report takes `facilityId`, `teamId`, `assigneeId`,
`workTypeId`, `status`, `priority`, `measure`, `today`, `from`, `to`; the export also `format` (`Csv`, `Xlsx`) and `language`.

- `WorkOrderSummary(Open, Unassigned, Overdue, DueToday, WaitingForApproval?, Completed, Cancelled, AsOf)`
- `Dashboard(Summary?, DueToday, OpenByWorkType, CriticalAssets?, RepairTime?, Activities, Shortcuts)`
- `WorkOrderReport(AsOf, Totals, ByTeam, ByPerson, Rows)`; `Totals` has the counts, `WorkMinutes`, `SlaAttainment` and
  `RepairTime`, each with its sample size.
- `ActivityItem(Id, Action, Subject, SubjectId, Label, Title, FacilityId, TimeZone, ActorName?, OccurredAt)`

## Decisions

- The time of a cancellation comes from the audit event, written in the same transaction. No column. A partial
  index on the audit events holds only the cancellations, and only figures that need the time read it.
- MTTR is the average of `SubmittedAt - (DecidedAt ?? CreatedAt)` in hours over completed work of the kinds `corrective`
  and `emergency`. The model has no separate moment of activation: a request becomes active with its approval, direct
  work with its creation.
- SLA attainment counts periods that ended by closing, inside the period of the report. Response and resolution have
  their own denominators. A denominator of zero means no data. Old periods are never computed again.
- Working time counts entries that began inside the period. The total is the sum of the rows.
- A report is limited to the facilities with `ViewReports` and to the work that the person sees.
- `WaitingForApproval` is empty for people who approve nowhere. `PendingReview` is open work, not an approval.
- Without a period, the dashboard uses today. The page sends the same parameters to the list as to the card.
- A site outside of the rights gives an empty result, as in the list of work, and does not tell that it exists.
- The text of the exports comes from the server, in the five languages, because the file is written there.
- The second sheet of an XLSX names a site or a team only inside of the scope for reports, and a person only when a record
  of the file names them or they have a role at a site of that scope. Otherwise it shows the id from the address.
- The date in the name of a file is the day at the chosen site, and the day in UTC without a site or with one that the
  person may not read.
- The answers of one report come from several queries. The session reads committed data and does not hold one state of the
  database, so a change between two of them can make the total differ from the rows for that one answer. The next reading
  is right again. One state for all would need another isolation level in the session that every module uses.
- A number instead of a name in the address, such as `measure=99`, gives 400 `validation.failed` with the field.
- The activity list has no index of its own for the subject. It is sorted by time, its two kinds of records are joined
  by OR, and the index by organization and time serves that. The plans and times on a large database were not measured.
- CSV puts an apostrophe before text that begins like a formula, also behind a comma, semicolon, tab, line break or
  quote, because a program may split there. White space before the sign does not matter. `Pump,=1+1` becomes
  `Pump,'=1+1`; `Pump, -5 C` gets one too, while `Pump, 2-3 m` and numbers stay as they are. XLSX has typed text cells, which are never formulas, so
  the text stays as it is.

## Review Focus

- A record is closed one second before midnight of a site far from UTC (Task 1).
- The day of the change to summer time has 23 hours (Task 1).
- The person loses the role between opening the report and the download (Tasks 2 and 3).
- A title is `=HYPERLINK(...)`, has a line break, a semicolon or a control character (Task 3).

## Tasks

Every task: tests together with the code, build and lint here, tests only on GitHub Actions.

### Task 1: One query, measures and summary

**Files:** `WorkOrders/WorkMeasures.cs`, `WorkOrders/WorkPeriod.cs`, `WorkOrderReader.cs`, `Reports/DashboardService.cs`,
`WorkOrderEndpoints.cs`; unit `WorkPeriodTests`; integration `DashboardTests`. API-114.

- [x] Tests written, first run open: one second before and at midnight of a site; day with 23 hours; card and list give the same records; states
  and date fields of each measure; overdue work is still open; invalid periods.
- [x] Implement.

### Task 2: Activity and dashboard

**Files:** `Reports/ActivityService.cs`, `Reports/DashboardService.cs`, `Api/Reports/ReportEndpoints.cs`;
`ActivityTests`, `DashboardTests`. API-115, API-116.

- [x] Tests written, first run open: filters by person, site and day; a technician sees no event of work they cannot open; shortcuts by role; a
  right taken away narrows shortcut, count and detail with the next request; two organizations stay apart.
- [x] Implement.

### Task 3: Report and export

**Files:** `Reports/WorkOrderReportService.cs`, `Reports/ReportExportService.cs`, `Reports/CsvFile.cs`,
`Reports/XlsxFile.cs`, `Reports/export-texts.json`, `errors.md`, five locales, ADR-0024; unit `ExportFileTests`,
`ExportTextsTests`; integration `ReportTests`. API-117, API-118.

- [x] Tests written, first run open: totals and SLA denominators against figures computed by hand; one record once in the total; the technician
  gets 403; 10,000 rows pass and 10,001 give 422 `report.export_too_large`; byte order mark, semicolons and safe text;
  cell types and filters of the XLSX; report and file show the same records; two organizations stay apart.
- [x] Implement.

### Task 4: Contract and pages

Waits for the generated contract and client types.

- [ ] Run the generators on GitHub and take the patch.
- [ ] Pages `/dashboard`, `/activity` and `/reports/work-orders`, `screens.md`, guide, browser and accessibility tests.
- [ ] Link from the profile menu to `/activity` (F1-27).

### Task 5: What waits for the notifications of K3

- [ ] Link to `/profile/notifications` (F1-26): the page belongs to K3 Task 9.
- [ ] Unread notifications on the dashboard, when that task offers their count.

Scheduled reports and the mail that carries them belong to S6.
