# ADR-0069: Dangerous work begins only under a started permit

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Hot work, work at height and work in a confined space can kill. A facility lets such work begin only when somebody has looked at
the risks, somebody else has agreed, and the people at the place have checked the measures. The product has approvals of
requests (ADR-0043) and conditions at the start of work, but none of them ends by time, names a crew, or stops work
that is already running. Work can begin in several ways: by the button of the technician, by the dispatcher, by a visit, by an
inspection, or by a return after the review. A rule that holds on one of these ways only is no rule.

In the product the word is always "work permit". It has nothing to do with the leave of a person.

## Decision

**A type says what is dangerous.** `org.work_permit_types` holds three types of the system and the types of the organization.
A version has risks, preconditions, measures, the documents that the crew needs (the skills of the workforce profile, with their
end dates) and a longest time of 1 to 168 hours. A published version never changes. A permit keeps the version with which it was
written.

**What needs a permit.** `org.work_permit_requirements` ties a type to a kind of work, to a category or to one work order. A new
requirement by kind or category counts from the next start of such work. A requirement for one work order counts at once and
stops work that is running.

**The course.** Draft, submitted, reviewed, approved, active, handed back, closed. A permit can be refused, withdrawn, suspended,
renewed, or run out. Approval and start are two actions with two rights: `ApproveWorkPermits` and `StartWorkPermits`. The start
confirms every precondition. Approval and hand-back need a signature: a new picture of the person's own among the files of the
work, used once. There is no new address for files, so whoever sees the work sees the signature and nobody else.

**One rule for whoever decides.** Review, approval, refusal, closing and lifting a requirement take somebody without a part in
the work. A part has: the applicant of any permit of the work, anybody in the crew of any of its permits, the assignee now or
earlier, and anybody with a time entry on it. The rule asks for the person, not for the role, so a second role changes nothing.
The reviewer and the approver may be the same person. Whoever handed the place back does not close the permit. The database
refuses the applicant as reviewer, decider or closer, and the same person as closer and as the one who handed back.

**One gate for every start.** `PermitGate` stands before the start, before resuming, before the dispatcher continues work, before
the arrival of a visit, before an inspection of the work begins and before each of its steps. A return after the review goes back
to "assigned" when a permit is missing, so that it passes the gate again. The gate asks for a started permit of each needed type,
in its period, with the same place, asset and kind of work, with the newest version of the type, with the person in the crew, and
with valid documents of the whole crew. Assigning work is no start, and adding time for the past is a correction, not a start.
A round of inspections has no work order and needs no permit.

**A permit that ends stops the work.** When a permit is suspended, runs out, or loses its place, asset or kind of work, the
running timer is stopped and the work is put on hold. At the end of the period the time counts up to that moment, also when the
sweep of the worker runs later. A suspended, expired or refused permit never comes back. A renewal is a new draft with the same
crew and measures and goes through every step again. A new version of a type refuses the next start; a timer that runs goes on
until the period ends, because stopping every crew of an organization at the publication would leave places unsafe.

**The place is handed back.** Work cannot be submitted or cancelled while a started permit is not handed back.

**A change does not take a permit away.** When a change of the category or the kind of work would drop a needed type, the type
stays as a requirement of that work order. This holds for every place that writes these fields: the change of a work order and
the approval of a request. The place and the asset do not decide which types are needed, but their change ends the approval. A
change that adds a type counts at once.

**Lifting a requirement.** Somebody with `ApproveWorkPermits` at the site and without a part in the work can lift it, with a
reason that stays on the work. From then on this person never starts the work, resumes it, arrives for it or inspects it, also
when the work is assigned to them later and also under a later permit. The assignment is not refused, the start is.

**A site with only one entitled person.** That person cannot approve, lift or close anything for work in which they have a part.
There is no exception and no way for an administrator around it. Such a site has to give the right to a second person.

**The server decides.** Every step needs a connection. The page offers no step without one, keeps nothing to be sent later, and
says so. A permit is seen exactly by those who see its work. Notices name no content of the work. The notices of a submitted and
of an ended permit cannot be turned off.

## Alternatives Considered

### Alternative 1: A condition of the field rules
- **Pros**: the rules, their versions and their pages exist already.
- **Cons**: a condition is fulfilled once by the person who does the work. It has no period, no crew and no second person.
- **Why not**: the central rule, that somebody else decides, would not fit into it.

### Alternative 2: The approval chain of the requests
- **Pros**: levels, deputies and escalation exist already.
- **Cons**: it ends before the work order exists, and a deputy or an escalation could bring the decision back to the applicant.
- **Why not**: a permit belongs to one place and one period, and has to stop work long after the approval.

### Alternative 3: Checking the permit only at the start button
- **Pros**: one line of code at one place.
- **Cons**: the dispatcher, a visit, an inspection and a return after the review would begin work without it.
- **Why not**: the requirement speaks of every surface.

### Alternative 4: Dropping a requirement when the kind of work changes
- **Pros**: the needs always equal the rules of the organization.
- **Cons**: whoever may edit the work changes the kind and begins without a permit.
- **Why not**: it is a way around the rule that somebody else decides.

## Consequences

### Positive
- Every way that begins work asks the same question, and each one has a test.
- Nobody can approve, close or lift for their own work, whatever roles they have. The database keeps the core of the rule.
- An old permit still shows the terms under which people worked.

### Negative
- A site needs two entitled people. With one, dangerous work stands still.
- A small change of the place costs a whole new validation.
- A new version of a type refuses the start for all permits of the older one, also for the ones approved a minute ago.

### Risks
- An administrator with `ManageCategories` can take a requirement away from a kind of work or a category. This is a rule of the
  organization and not a change of one work, and it stays in the log. It has no second person.
- Whoever lifted a requirement can still add time for the past to that work. The time entry shows it.
- The worker ends permits in a sweep. Until it runs, a timer is still shown as running, but no new start passes the gate.
- There is no export of permits yet.
- The migration does not go back while a requirement or a permit exists.

## Amendment 2026-12-27

Vendors with a portal of their own (ADR-0063), own roles (ADR-0065), costs and translations (ADR-0070) came under this decision.

- **Vendors.** Nobody of a vendor is a member, so nobody of a vendor is in the crew of a permit. A job whose work needs a permit
  does not begin in the portal: the first progress and a direct submission are refused with `vendor_job.needs_permit`. What was
  submitted and comes back waits as an accepted job. Work that is done can still be submitted. When a need appears while a job
  goes on, the job keeps its state and the next progress is refused.
- **Database.** All five tables have the policy `not_for_vendors`. The portal asks the function `org.needs_work_permit`, which
  answers yes or no.
- **Own roles.** The three permissions of permits are offered to own roles. The rules about persons hold for them as for the
  roles of the app: nobody decides about work in which they have a part. Who holds the approval by an own role is asked too.
- **Costs.** The worker may read rates and write cost entries, because the end of a permit stops a timer, and that time is labour.
- **Translations.** The texts of a permit are not a kind of translation yet. People read the original that was published.
