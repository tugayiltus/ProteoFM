# ADR-0063: People of a vendor are members with a limit

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

An organization gives work to outside companies. Their people should answer a job, say when they come, report progress and add
evidence. They must not see approvals, private notes, other jobs or another vendor at the same site, and everything has to
close at once when a job, a contract or an invitation ends. The application already has accounts, sessions, invitations and
isolation by row-level security (ADR-0025 for personal data). It has no person yet who belongs to an organization
and still is a stranger there.

## Decision

- **A person of a vendor is a member with `vendor_id`.** The person accepts an invitation like everybody else and uses the
  same sign-in and session. The membership never changes its vendor. A trigger refuses it any role, team or department.
- **Three layers hold the limit.** `VendorGuard` refuses each endpoint that is not marked with `OpenForVendors`, so a new
  endpoint is closed by itself. `OrganizationAccess` refuses such a session in every service of the organization. The
  database knows the vendor in `app.vendor_id`, and restrictive policies hide the rows of others also from a query that
  forgets to ask. A test goes over the whole list of endpoints.
- **What stays open** is the vendor portal and the own account: sign-out, profile, language, phone, password, second factor,
  own data requests, leaving.
- **An access is limited in time and names its jobs.** `org.vendor_accesses` lasts at most 366 days. A job that is not named
  does not exist for the person.
- **One query decides what is open.** `PortalJobs` asks for an open job, a valid access, an active membership, an active
  vendor, a contract that holds today and work that is neither finished nor sensitive. Every read uses it. A write asks again
  after it holds the locks, in the transaction that stores it. The end of an access also ends the sessions.
- **The portal has types of its own.** They never carry the description of the work, a note of the organization or a rating.
  The title, the place, the name of the asset and the instructions written for the vendor do go out.
- **Files are shared by a link.** A file of the work is visible only after somebody shared it with this job. Evidence of the
  vendor is a file of the work like any other, waits for the scanner, and is linked to the job.
- **Sensitive work is never given away.** The people who may see it are named in teams, and nobody from outside is in one. A
  dispatch of such work is refused. Work whose category becomes sensitive later closes for the vendor at once.
- **Two kinds of notes about the outside service.** The requirement to keep the note of a service outside the portal can be
  read in two ways, and both hold. The internal note on a job never reaches the portal. When a vendor does not use the
  portal, the organization records the service itself; the line says who wrote it and when, and that it did not come from the
  portal. The vendor does not see that line either.
- **Rights.** The new role `Purchaser` keeps vendors, contracts and accesses at its facilities. A vendor is one record for all
  its sites, so only somebody who has the right at each of them changes it. Giving work, taking it back, completing and
  rating need the right to manage that work.
- **A rating belongs to one finished job** and is written once. No role of the application may change it.
- **A document and a contract end apart.** Each has a notice of its own.
- **Amounts have a named place.** `IVendorSpending` gets the vendor and the sites that the person may see, and answers nothing
  until there are prices and expenses.

## Alternatives Considered

### Alternative 1: A link for one job
- **Pros**: No account, no password, nothing to remember.
- **Cons**: Whoever has the link is the vendor. A forwarded mail opens the job, nobody knows who accepted it, and a second
  factor is not possible.
- **Why not**: The record has to say who did what, and an end has to reach a person and not only an address.

### Alternative 2: A role "vendor" beside the other roles
- **Pros**: No new idea in the identity module.
- **Cons**: A role opens a facility, and every query would have to remember that this one opens less. One forgotten query
  shows a site to a stranger.
- **Why not**: The limit should fail closed. A role fails open.

### Alternative 3: An application of its own for vendors
- **Pros**: The strongest separation of code.
- **Cons**: A second sign-in, a second session and a second way to the files, all to be kept safe.
- **Why not**: The three layers give the separation without a second copy of the parts that are hardest to keep safe.

## Consequences

### Positive
- A new endpoint, a new table with the usual policy or a new query does not open anything to a vendor by accident.
- The end of a job, a contract or an access needs no clean-up. The next request already finds nothing.
- The people of vendors use the same protection of their accounts, and their data is cleared by the same request.

### Negative
- Each new table has to say whether a vendor may read it. The usual policy of the organization alone does not decide that; the
  guard and the services do.
- A vendor that works for two organizations has a membership in each.
- A person who got a new job hears of it only when the organization tells them. Only the invitation goes out by mail.

### Risks
- The policies for vendors stand on the tables of vendors, on work and on files. The names of members and the invitations are
  held back by the guard and the services alone.
- The title of the work and the name of the place go out. Whoever writes something private there gives it to the vendor. The
  description does not go out for that reason.

## Amendment 2026-12-27

The limits by type of work (ADR-0054), messages, support requests and saved filters came after this decision was written.

- **The record of a vendor follows the limits by type.** The jobs and the figures of a vendor leave out work whose type the
  person may not see. A buyer who may not open work orders still sees the number, the state and the site of the other jobs,
  without title and link. Giving a job, reading it and changing it already went through the visible work.
  An access takes no new job of a hidden type. A job that a live access has already may stay, and the access names it only by its id. Opening
  a closed access again checks every job.
- **A person of a vendor is no candidate.** The list of the limits by type, the target of a routing rule, a condition for
  one person and the responsible person of a procedure accept only members without a vendor. The other lists of people ask
  for a role, and a person of a vendor has none.
- **The later parts stay closed by the guard.** Parts, messages, schedules, support requests and saved filters have no mark
  for vendors, and the test that calls every endpoint of the running API covers them.
