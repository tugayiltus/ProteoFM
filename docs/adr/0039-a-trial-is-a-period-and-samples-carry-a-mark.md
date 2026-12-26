# ADR-0039: A trial is a period of an organization, and sample records carry a mark

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Card N3 asks for a free trial: one organization tries the product for a time, with sample data that stays apart from real
work. When the time is over no real data may be lost, and cleaning up the samples may not touch a real record. How long a
trial lasts, how long data is kept and what happens at the end are decisions of the operator, not of the product. The
product makes no commercial promise. It is also installed by people who offer no trial at all.

## Decision

- **Off by default.** The section `Trial` of the settings has the switch, the length (`Days`, 30), the time of keeping
  data (`KeepDataDays`, none, which means without a limit) and what happens at the end (`AtEnd`). When the switch is off,
  nothing is offered and nothing is enforced.
- **One period for each organization.** `identity.trial_periods` has a unique index on the organization. Its administrator
  starts the trial under the lock of the organization. A repeat and a second request at the same moment answer with the
  same period. Its dates are fixed at the start, so a later change of the settings moves no promise that was shown.
- **The state is calculated.** `GET entitlement` compares the period with the clock. There is no job that ends a trial,
  so nothing can end it too late or twice. Every member sees the state, the end and whether writing is possible. Only
  the administrator also sees how to go on.
- **The end deletes nothing.** `AtEnd` is `KeepOpen`, the default, which changes nothing, or `ReadOnly`, which refuses
  changes with `trial.ended`. Signing in and reading always work. Steps that protect people stay open as well: decisions
  on personal data, taking away access, handing over the administration, deleting a file, and removing the samples. The
  roles of a member can become fewer, but a change that adds a role is refused. Teams and departments do not change at
  all, not even to take somebody out: whoever must lose access loses the role or is deactivated. The time of keeping
  data is only shown. The product has no function that deletes an organization, and this one does not add it.
- **After a read-only end the worker makes no work.** Repeated work and maintenance plans rest without any change of
  their own. When the operator lets the organization go on, they follow their usual rule after a standstill. Stopping a
  repetition and suspending a plan stay possible during the rest.
- **An invitation that was sent before the end can still be accepted.** The administrator decided about it while the
  trial ran, and can still revoke it after the end.
- **Going on is a step of the operator.** The command `continue-trial` of the migrator ends the limits of the trial. An
  address for questions (`ContactUrl`) can be shown to the administrator. There is no price and no payment.
- **Samples are ordinary records with a mark.** The services that people use create a site, places, a category, assets
  and work, all in one transaction. The column `sample_set_id` of the five tables names the set in
  `identity.sample_sets`. It is filled only while a record is added, and the API has no right to change it afterwards. So a
  real record can never become a sample. What a person adds later at the sample site is real and has no mark.
- **The database guards the removal.** The API may delete from these tables only rows with a mark. A restrictive policy
  checks it, as for the drafts of service levels. The removal takes each record in a savepoint of its own. A foreign key
  refuses a sample that something else refers to. That sample is kept and named in the answer. The removal can run again
  later. The times that people recorded on sample work go with it. The answers about the samples say how many of them
  carry recorded time, so that a page can warn before the removal.
- **A sample that was kept blocks a second set.** An organization has at most one set, and it ends with its last record.
  Until then `POST samples` answers with the set that is there. The kept samples keep their mark and stay silent.
- **Sample work is silent.** The delivery of notifications leaves out marked work, so there is neither a notification nor
  a mail or text message. Sending such work as a PDF by mail, and repeating it, are refused. A maintenance plan for a
  sample asset is refused too: its work would be real, tell people and keep the asset from being removed.
- **Sample work has no service level.** No period starts for it and nothing escalates, because nobody promised anything
  about it. The removal still deletes periods and escalations, in case a sample has some.
- **Figures count real work only.** The dashboard, the reports and the measures leave samples out. Lists show them.

## Alternatives Considered

### Alternative 1: A second organization for the samples
- **Pros**: Complete separation without a mark. Removing it is one step.
- **Cons**: A person would have to switch between two organizations, and could not try the product with the own site and
  colleagues. Deleting an organization does not exist and is far more dangerous than deleting twelve records.
- **Why not**: The trial would show another product than the one people use afterwards.

### Alternative 2: A table that lists the sample records by kind and identifier
- **Pros**: No new column in five tables.
- **Cons**: No foreign key can check such a list. The policy for deleting would need a subquery, and a row added to the
  list by mistake would open a real record for deletion.
- **Why not**: The column cannot change after the record is added, which is the guarantee that the card asks for.

### Alternative 3: A job that closes the organization at the end
- **Pros**: The state would be stored and easy to read.
- **Cons**: A job can be late, run twice or fail. It would need rights over every organization.
- **Why not**: Comparing two times gives the same answer each time.

## Consequences

### Positive
- A mistake in the application cannot delete a real record of the five tables.
- An installation without a trial behaves as before.

### Negative
- Sample work takes numbers of the organization, so after the removal numbers are missing in the sequence.
- The audit log keeps the entries about samples.
- With `ReadOnly`, each change needs one more query.
- The API may no longer change every column of sites and locations. A new column there needs its own right.

### Risks
- A request that begins just before the end of the trial can still finish just after it. It changes nothing but the time
  of one entry.
- A person can edit a sample until it describes something real. It is still a sample, and the removal deletes it when
  nothing refers to it. The texts of the samples therefore say what they are.
