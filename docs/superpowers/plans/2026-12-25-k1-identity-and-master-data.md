# K1 Identity and Master Data Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task by task.
> Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Members, teams, departments, invitations, joining by QR, locations, categories, assets, files and labels work
in the API and the web client, with each action limited to the organization and the facilities of the person.

**Architecture:** Each task is one vertical slice: tables with row-level security, a service in `ProteoFM.Modules`,
endpoints, generated client types, screens in five languages. Every operation of an organization goes through
`OrganizationAccess`, which checks the permission in the transaction of the work. Changes, audit events and outbox
events are saved together.

**Tech Stack:** as in F0, plus AWSSDK.S3 4.1.4.3 (SeaweedFS), SkiaSharp 4.159.0 (thumbnails), QRCoder 1.9.0 (labels),
qr-scanner 1.4.2 (camera).

**Spec:** `ProteoFM-FINAL.md`, card K1, role matrix, screens F1-01 to F1-06 and F1-20 to F1-25, operations API-003 to
API-009, API-013 to API-029, API-122 to API-172.

## Global Constraints

- The role matrix decides. Grants of one person at different facilities are never combined into a wider scope.
- A facility administrator manages roles of the own facility only, cannot grant `OrgAdmin`, cannot deactivate a
  membership and cannot change grants of another facility.
- A lead or manager title gives no permission. Being responsible for an asset gives no right to take a work order.
- A QR code gives no permission. A supplied tenant, domain, claim or code never creates a membership.
- Warranty start, warranty end and installation date are calendar days without a time zone (`DateOnly`, `date`).
- An inactive target cannot be used in a new relation.
- A changed category never deletes values.
- Every file request is authorized: download, thumbnail and deletion.
- Public registration stays hidden until B2, phone verification until G3.
- Maintenance plan and inspection period belong to M1 and M5. The two plan checks of the K1 extra test are done there.
- Lists use `page` (from 1) and `pageSize` (1 to 100, default 25) and return `items` and `total`.
- Every update carries `version`. A mismatch gives 409 `version.conflict`.
- Names are at most 200 characters, codes at most 50.
- A new table needs a policy, column rights, an isolation test and a line in `docs/reference/database-notes.json`.
- A new error code goes into `docs/reference/errors.md` and five locales, a new screen into `docs/reference/screens.md`.

## Review Focus

1. Someone with grants at facility A asks for a record at facility B by its id: 404, the same answer as for an unknown
   id. Tasks 2, 8, 9 and 10.
2. Two administrators remove each other's `OrgAdmin` role at the same moment: one succeeds, one gets
   `member.last_admin`. Task 3.
3. An invitation is accepted twice at once, or by an address that already has an account: one membership, and the
   existing password is never replaced. Task 5.
4. An uploaded file claims to be an image and is not, or is an image with enormous dimensions: refused before it is
   decoded in full. Task 9.
5. Someone switches the organization in one tab while a list loads in the other: the old result never appears. Task 11.

## Decisions

- `org.facilities` stays the root, because role grants refer to it. `org.locations` holds buildings, floors and areas,
  each with a `facility_id`. The API shows both as locations: a facility is a location of kind `facility`. An asset has
  a required facility and an optional location, tied by a composite foreign key. A location cannot move to another
  facility, because that would silently change who may see its assets.
- Parents by kind: a building stands in a facility, a floor in a building, an area in a facility, building, floor or
  area. Only areas can form a cycle. The check runs under a lock on the facility row.
- `org.asset_attribute_values` stores one row per asset and attribute definition. After a category change the values of
  the old category stay stored and are listed as unused.
- History is read from `platform.audit_events`. It needs no second table.
- Invitation and join codes are random 32-byte values. Only their SHA-256 hash is stored.

## Tasks

### Task 1: Facility scope and organization access

**Files:** `Identity/OrganizationAccess.cs`, `Identity/AccessRules.cs`, new `Identity/AccessScope.cs`, new
`Api/Organizations/OrganizationEndpoints.cs`; tests `UnitTests/AccessScopeTests.cs`,
`IntegrationTests/OrganizationAccessTests.cs`.

**Interfaces, used by every later task:**

- `sealed record AccessScope(bool WholeOrganization, IReadOnlySet<Guid> FacilityIds)` with `bool Includes(Guid facilityId)`.
- `AccessRules.ScopeOf(IEnumerable<Grant> grants, Permission permission) : AccessScope?`, null when nothing is allowed.
- `OrganizationAccess.ExecuteAsync<T>(ActiveSession, Permission, Func<AccessScope, CancellationToken, Task<T>>, CancellationToken)`.
  The present overload stays for actions that need the whole organization.
- `GET /orgs/{orgId}` (API-013), `GET /orgs/{orgId}/access` (API-014): permissions, each with `wholeOrganization` and
  `facilityIds`.

- [x] Failing tests: a planner at A and technician at B has `ManageAssets` at A only; a requester has no
  `ViewAssets` scope; an inactive membership gets 403 on the next request; another organization's id gives the same
  answer as an unknown one.
- [x] Implement, regenerate the types, run `tools/test.sh unit` and the new class, review, commit.

### Task 2: Locations

**Files:** new `Locations/{Location,LocationService,LocationRules}.cs`, `Api/Locations/LocationEndpoints.cs`, migration
`Locations` (adds `is_active` to `org.facilities`); web `features/locations/`; tests `LocationRulesTests`,
`LocationTests`, `locations.spec.ts`.

**Interfaces:** `Location(Id, TenantId, FacilityId, ParentId?, Kind, Code, Name, IsActive, Version)`;
`LocationReader.PathAsync(ids)` returns the names from the facility down, for lists of assets. API-015 to API-022.

- [x] Failing tests: cycle gives `location.cycle`; wrong parent kind gives `location.parent_kind`; parent of another
  organization gives 404; two parallel moves cannot build a cycle; duplicate code in one facility gives
  `location.code_taken`; inactive parent gives `location.inactive`; the impact lists counts of active locations and
  assets below; a facility administrator sees and changes only the own facility; only the whole organization scope
  creates a facility.
- [x] Implement server, screens `/locations` (tree) and `/locations/:id`, check, review, commit.

### Task 3: Members and roles

**Files:** new `Identity/MemberService.cs`, `Api/Members/MemberEndpoints.cs`; web `features/members/` with
`/admin/members` and `/admin/roles`; tests `MemberTests`, `RoleMatrixTests` extended, `members.spec.ts`.

**Interfaces:** `PUT members/{id}/roles` takes `{ version, grants: [{ role, facilityId? }] }`. API-146 to API-149.

- [x] Failing tests: `OrgAdmin` with a facility and another role without one give `member.grant_scope`; removing or
  deactivating the last `OrgAdmin` gives `member.last_admin`, also in parallel and for oneself; the last emergency
  administrator gives `member.last_emergency_admin`; a facility administrator who sends grants of another facility or
  `OrgAdmin` gets 403; deactivation ends the sessions in that organization only; search and pages reach the last member.
- [x] Implement, check, review, commit.

### Task 4: Departments and teams

**Files:** new `Organizations/{Department,DepartmentService,Team,TeamService}.cs`, endpoints, migration
`DepartmentsAndTeams`; web `/admin/departments`, `/admin/teams`; tests `DepartmentTests`, `TeamTests`, `teams.spec.ts`.

**Interfaces:** `Department(Id, ParentId?, ManagerMembershipId?, Code, Name, IsActive, Version)`, organization-wide;
`Team(Id, FacilityId, LeaderMembershipId?, Name, IsActive, Version)`. API-150 to API-162.

- [ ] Failing tests: department cycle, inactive and foreign parent, manager and member; leader outside the team gives
  `team.leader_not_member`; leaving members lose the lead; a leader gets no additional permission; a team member must
  have a grant at the facility of the team or in the whole organization.
- [ ] Implement, check, review, commit.

### Task 5: Invitations

**Files:** new `Identity/Invitations/{Invitation,InvitationService,InvitationAcceptance}.cs`, endpoints, migration
`Invitations`, mail text in five languages; web `/admin/invitations`, `/invitations`, `/invitations/accept`; tests
`InvitationTests`, `invitations.spec.ts`.

**Interfaces:** `Invitation(Id, Email, Grants, CodeHash, ExpiresAt, Status, InvitedBy)`, valid for 7 days. The grants
rule of Task 3 is reused. API-006, API-163 to API-166.

- [ ] Failing tests: revoked, expired and used codes give the same `invitation.invalid`; resending makes the old code
  invalid; parallel acceptance creates one membership; a new person sets a password and is signed in; an existing
  account has to sign in and keeps its password; an account with another address is refused; an inviter who lost the
  right before acceptance gives no grant; a facility administrator cannot invite an `OrgAdmin`; the code is in no log
  and no audit event.
- [ ] Implement, check, security review, commit.

### Task 6: Joining by link and approval

**Files:** new `Identity/Joining/{JoinLink,JoinRequest,JoinService}.cs`, endpoints, migration `Joining`; web `/join`,
`/join/request`, `/admin/join-requests`; tests `JoinTests`, `join.spec.ts`.

**Interfaces:** `JoinLink(Id, FacilityId, Role, CodeHash, ExpiresAt, MaxUses, Uses, RevokedAt?)`, only for `Requester`
and `Technician`. API-007 to API-009, API-167 to API-172.

- [ ] Failing tests: the preview shows the names of organization and facility and nothing else; a request gives no
  access before approval; revoked, expired and used-up links give `join.invalid`; one open request per person and
  organization; two parallel approvals create one membership; a rejection creates none; a new account needs a
  confirmed address before the request reaches the administrator; requests are limited per address.
- [ ] Implement, check, security review, commit.

### Task 7: Categories and attributes

**Files:** new `Assets/{AssetCategory,AttributeDefinition,CategoryService,AttributeValues}.cs`, endpoints, migration
`AssetCategories`; web `/admin/categories`; tests `AttributeValueTests`, `CategoryTests`, `categories.spec.ts`.

**Interfaces:** `AttributeDefinition(Id, CategoryId, Group, Key, Label, Type, Unit?, Options, IsRequired, IsActive)` with
groups `physical` and `functional`, types `text`, `number`, `boolean`, `date`, `choice`;
`AttributeValues.Validate(definitions, values) : IReadOnlyList<AttributeError>`. API-023 to API-029.

- [ ] Failing tests: number with a wrong unit, unknown choice, missing required value; a removed definition with stored
  values becomes inactive and keeps them; the type of a used definition cannot change (`category.attribute_in_use`).
- [ ] Implement, check, review, commit.

### Task 8: Assets

**Files:** new `Assets/{Asset,AssetService,AssetSearch,AssetHistory}.cs`, endpoints, migration `Assets`; web `/assets`,
`/assets/new`, `/assets/:id`, `/assets/:id/edit`, `/assets/critical`; tests `AssetTests`, `AssetSearchTests`,
`AssetScopeTests`, `assets.spec.ts`.

**Interfaces:** `Asset` with code, name, category, brand, model, serial number, facility, location, parent,
criticality (`low`, `medium`, `high`, `critical`), operating status (`running`, `down`, `faulty`, `in_maintenance`,
`not_tracked`), dates, department, responsible person, maintainer, inspector, `IsActive`, `Version`. A copy is a create
request with `copyOf`. API-122 to API-131.

- [ ] Failing tests: duplicate code gives `asset.code_taken`; end before start gives `asset.warranty_range`; dates are
  equal in `Pacific/Auckland` and `America/Los_Angeles`; parent cycle and parent of another facility are refused;
  a responsible person without a grant at the facility gives `asset.person_scope`; a category change previews the
  values that no longer fit and keeps them; a copy needs a new code and takes no label, file, history or plan; a
  requester gets name, code and path only; filters stay in the URL; leaving a changed form asks first; a disabled
  control writes nothing.
- [ ] Implement, check, review, commit.

### Task 9: Files, logo and settings

**Files:** new `Files/{StoredFile,FileService,ObjectStorage,Thumbnails}.cs`, `Organizations/SettingsService.cs`,
endpoints, migration `Files`; web `/admin/organization` and the files tab; ADRs for storage access and SkiaSharp; tests
`FileTests`, `SettingsTests`, `files.spec.ts`.

**Interfaces:** `IObjectStorage` with `PutAsync`, `OpenAsync`, `DeleteAsync`; keys are `{tenantId}/{fileId}`. Images
JPEG, PNG, WebP and documents PDF, at most 20 MB; the gateway limit is raised for these two routes only. A setup step
is computed from the data, so it survives a reload. API-136 to API-145.

- [ ] Failing tests: content that does not match the type gives `file.type`; an image above 50 megapixels gives
  `file.dimensions`; location data is removed from photos; download, thumbnail and deletion by a person without the
  facility give 404; a foreign logo is never served; deletion removes the object through the outbox; a storage outage
  gives 503 and leaves no row.
- [ ] Implement, check, security review, commit.

### Task 10: Labels and scanning

**Files:** new `Assets/{AssetLabel,LabelService}.cs`, endpoints, migration `AssetLabels`; web `/assets/:id/label`,
`/scan`, `/q/:code`; ADR for the QR libraries; tests `LabelTests`, `labels.spec.ts`.

**Interfaces:** `AssetLabel(Id, AssetId, Code, CreatedAt, RevokedAt?)`, one valid label per asset, code of 10 characters
without look-alikes. API-003, API-132 to API-135.

- [ ] Failing tests: a new label revokes the old one; a revoked code gives `label.revoked` to people who may see the
  asset and 404 to others; the SVG holds the address and no script; after sign-in the person returns to the asset;
  without camera permission the code can be typed.
- [ ] Implement, check, review, commit.

### Task 11: Acceptance

- [ ] K1-T in the browser with two organizations: switching the organization during a slow request never shows the old
  result; revoked QR, cycle, reversed dates and loss of the last administrator are refused; a category change keeps data.
- [ ] F1-25 on every new route: forbidden, not found and offline states with a way back.
- [ ] `tools/verify.sh` with exit code 0, ledger, screens, progress log, dashboard, separate review pass, commit.
