# C1: rights and data integrity

Goal: tests on a real PostgreSQL, with the database roles of the API and the worker, prove that no request, worker step
or relation crosses an organization or a site. Each gap found on the way is closed where it comes from.

## What exists

| Rule | Proof |
| --- | --- |
| Each product table forces row level security, the runtime roles own nothing and cannot bypass it | `TenantIsolationTests` |
| Rows of another organization are invisible, table by table from a list written by hand | `TenantIsolationTests` |
| A pooled connection forgets its organization | `TenantIsolationTests` |
| Invitations, join links and proofs open to who holds the code | `TenantIsolationTests`, `JoinTests` |
| Only the person reaches the account | `AccountIsolationTests` |
| A site role sees and changes only its site | `AssetScopeTests`, `FileTests`, `WorkOrderTests` |
| A label code gives no right | `LabelTests` |
| Switching to a foreign organization keeps the session | `SessionTests`, `OrganizationAccessTests` |

## What is missing

| Gap | Fix |
| --- | --- |
| Fourteen entities have no query filter, among them work orders, files and labels | Filters, and a test over the model |
| The worker keeps its wide discovery policies while it works for one organization, so a step can read postponed work, due periods and events of another one | The policies hold only while no organization is chosen, and a test over the catalog keeps it so for later ones |
| Work can name a team of another site | The site becomes part of the foreign key |
| A join request can name a link of another site | The site becomes part of the foreign key |
| Work can name an asset of another site when it is written | Trigger. A foreign key would stop an asset with a history from moving (ADR-0018) |
| A period can name a service level policy of another site | Trigger. A policy without a site is valid everywhere |
| A new table is not covered by the isolation tests | Tests driven by the catalog of the database |

## Steps

1. Filters, policies, keys and triggers, with one new migration. Check: build and lint.
2. `IsolationCatalogTests`: every table with an organization, both roles, without and with an organization, and the rules
   for policies and foreign keys. Check: a table without a row in the seed fails.
3. `IsolationModelTests`: every entity with an organization has a filter, and the worker does not read a postponed record
   of another organization.
4. `CrossingRelationTests`: relations to another organization and to another site are refused, the same relation inside
   is accepted.
5. `CrossingRequestTests`: files, labels, joining and sign-in with two organizations and several roles.
6. Notes on the columns and the row of the card in the test ledger.

## Decisions

- The worker finds due work, due periods and waiting events of all organizations while none is chosen. This is a declared
  operation of the system. It then chooses the organization of one record and sees nothing else.
- Columns that name a user without a foreign key (`created_by`, `submitted_by`, `actor_user_id`, `time_entries.user_id`)
  stay so, like in the audit log. They outlive the membership.
- Which role an assignee needs at a site stays a rule of the application, because roles change after the assignment.
- The triggers run with the rights of the caller. A step of the worker that inserts work with an asset, or changes the
  asset or the facility of work, needs `SELECT (tenant_id, id, facility_id)` on `org.assets`. Without it, the insert ends
  with "permission denied". The branch for recurrence has such a step, so the merge must add the right for
  `proteofm_worker` there.
