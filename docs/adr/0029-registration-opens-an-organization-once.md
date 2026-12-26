# ADR-0029: A person with a confirmed address opens an organization once, and only where the operator allows it

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Until now only the operator made organizations, with the Migrator (ADR-0002, ADR-0011). Card B2 lets a person register,
confirm an email address and open an organization. Three things can go wrong: a repeated request makes a second
organization, a failure leaves half of one behind, and a public form becomes a way to send mail to strangers or to find
out who has an account. The card names an outside identity server for the registration. ADR-0001 decided against one.

## Decision

- **Off by default.** `Onboarding__Enabled` is false for every installation, also for those that exist already. The
  Migrator keeps working in both cases.
- **The address comes first.** `RegistrationService` sends a code, stored as a hash. The answer is the same for every
  address. A person with an account also proves the password and the second factor, because a mailbox alone must not open
  an account. Only then the browser gets the key of an onboarding session in a cookie of its own. It opens no
  organization's data.
- **A boundary for providers.** `OnboardingAccess` turns a session or a key into an `OnboardingPerson`. A provider that
  confirms addresses can take the place of `RegistrationService` without a change in `OnboardingService`. For card G3 the
  confirmation of a phone number stays open: it needs a provider for text messages and a second kind of registration row.
- **One attempt, one organization.** The browser makes an `Idempotency-Key` and keeps it in the address of the page.
  `identity.onboarding_attempts` holds the key for each person and points to the organization. All requests of one person
  wait for the lock on that person, so a repeat reads what the first request made. Organization, first site, starting
  rules, membership and role are written in one transaction. `TenantStart.cs` holds the starting rules, and the
  Migrator uses the same ones.
- **The database checks the founder.** Row-level security lets a person become the first administrator only in an
  organization that this person's own attempt points to.
- **No conclusion from the domain.** Nothing looks at the part after the `@`. Open invitations are found by the whole
  confirmed address and are shown before the form.
- **One limit for early mail.** In its first 7 days an organization that was opened this way may cause 25 messages to
  unconfirmed addresses: invitations, invitations sent again, imported people and proofs of join links together. The
  count reads audit entries, which last, under the lock of the organization. At the limit the page of a join link answers
  as always and sends nothing. Only the administration sees it. A person may open 3 organizations in 30 days.
- **The active session counts.** On a shared browser the signed-in person is the founder. The key of somebody else is
  refused, deleted and its cookie cleared. Signing in, signing out and ending all sessions end the onboarding sessions of
  the person.
- **Handing over before leaving.** An administrator gives another active member the role for the whole organization, and
  the emergency access if needed, in one transaction with audit entry and message. The rule that an organization keeps
  one administrator stays as it was.
- **The tour stores no progress.** Only whether it is open is stored. The steps follow from the records.

## Alternatives Considered

### Alternative 1: An outside identity server for the registration
- **Pros**: Confirmation of email and phone, and social sign-in, come ready.
- **Cons**: One more server with its own database, updates and backups for every installation.
- **Why not**: ADR-0001 decided against it, and the boundary keeps the way open.

### Alternative 2: The general table for repeated requests
- **Pros**: No new table.
- **Cons**: Its rows belong to an organization, which does not exist yet at the first request, and they expire.
- **Why not**: A repeat after days would open a second organization.

### Alternative 3: Sign the founder in at the end
- **Pros**: One step less.
- **Cons**: A second way to a session beside the sign-in, with its own rules for the second factor and providers.
- **Why not**: The page shows the short name and leads to the sign-in, so there stays one way.

### Alternative 4: Offer to join an organization with the same mail domain
- **Pros**: Fewer organizations that were opened by mistake.
- **Cons**: It tells strangers that an organization exists, and public mail domains belong to nobody.
- **Why not**: It would break the separation of organizations.

## Consequences

### Positive
- Loading the page again, a lost connection and two clicks lead to the same organization.
- An installation does not change until its operator decides so.
- Organizations of the Migrator and of founders start with the same rules.

### Negative
- A founder signs in once more after opening.
- Two people who need the emergency access must both have a local password.

### Risks
- A stranger with a join link can use up the messages of a new organization. The administration sees the warning and can
  withdraw the link. The organization gets its full freedom after 7 days.
- The limit for a person counts accounts. Somebody with many mailboxes can have many accounts. The limit for each
  network slows that down but does not prevent it.
