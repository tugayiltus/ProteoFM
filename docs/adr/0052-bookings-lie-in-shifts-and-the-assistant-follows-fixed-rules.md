# ADR-0052: Bookings lie in shifts, and the assistant follows fixed rules

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Planners have to see who has time and the right skill, and to book work for a person at a time. An assistant may
propose a person or give out the work by itself. Two planners can plan the same person at the same moment, a shift can
pass midnight, and the clock changes twice a year. Work already has a person, a team or a department, and a state.

## Decision

### Shifts

- A shift belongs to a site and has a name, weekdays, a start and an end as minutes of the local day. An end that is not
  after the start lies on the next day. The shift of a date is one occurrence, named by the date on which it starts, also
  when it passes midnight.
- Start and end are turned into points in time with the time zone of the site. The length is the time that really passes,
  so a night shift from 22:00 to 06:00 has 7 or 9 hours when the clock changes.
- An absence is a period of a person, without a reason: the reason can be health data, and nobody needs it to plan.
- Skills and allowed kinds of work stand in the profile of a person. A profile that names no kind of work allows all of
  them. A skill names the kinds of work that need it.
- Skills, allowed kinds of work and absences belong to the person and not to a site. They count in every site where the
  person works, because a person who is away or cannot do something is so everywhere.

### Bookings

- A booking gives one piece of work to one person for one period, inside one occurrence of a shift of this person. Work has
  at most one booking that counts, and the person of the booking is always the person of the work.
- An exclusion constraint refuses two overlapping bookings of one person, so also two servers cannot store both. It needs
  the extension `btree_gist` that comes with PostgreSQL. A lock for each person lets the second request wait and get a
  clear answer instead of a deadlock.
- What is left of a shift is its length without the absences and the bookings. It is calculated when somebody reads it and
  is stored nowhere. Whatever takes the person away from the work, postpones, cancels, delivers or closes it releases the
  booking in the same transaction.
- Whoever loses the role of a technician in a site, or the access to the organization, also loses the bookings there that
  have not ended, in the same transaction. The work keeps its person and stands among the work without a time, where a
  planner finds it. Bookings in sites where the person is still a technician stay.
- A move changes the person, the time or both, and never the state of the work. The version of the booking comes from the
  server and has to come back. A handover is a move to another shift with a reason. It ends the first booking, stores the
  reason, the note and the former person, and tells the new person. The record of the work and its times stay.
- The first booking is an assignment. When it changes the person, the work becomes assigned and a running timer stops, as
  with every other assignment. When the person already has the work, its state stays.
- An entered time that the clocks show twice is refused, because nobody knows which one is meant. A time that the page
  offered and nobody changed keeps its instant.

### Order of candidates

The filters come first, in this order: right to do the work, kind of work, skill, shift with enough free time. The first
filter that leaves nobody is the reason that people read. Among the rest the earliest start wins, then the smallest
number of booked minutes in the next 14 days, then the identity of the membership. The same data always give the same person.
The filters hold for a booking by hand too.

Work in the queue of a team or a department goes only to its members. The distance is not part of the order. Nothing in
the application says that a person agreed to share a location, so it is not shown either.

### Assignment by site

- The policy of a site is off, proposal or automatic. Without a policy it is off.
- A proposal is calculated and stored nowhere. It changes nothing until a planner dispatches it. A dispatch names the
  version of the policy that the planner has seen, and each work is checked and stored by itself.
- In automatic mode the worker gives out work and books it in one transaction. The history says that the assistant did it
  and by which rule.

What the automatic assignment never does: it does not touch work that has a person, work that a planner took from a person,
samples, or work that waits for an approval. It moves no booking, sets no estimate, and passes no filter. Without a
candidate the work stays without a person, and the pool shows the reason.

### Plan of the acceptance

| Sentence | Test |
| --- | --- |
| M8-T: of two overlapping bookings of one person at the same moment one is refused | `BookingTests.OfTwoOverlappingBookingsAtTheSameMomentOneIsStored`, `WorkforceIsolationTests.TheDatabaseRefusesASecondBookingAtTheSameTime` |
| M8-T: a proposal does not change the assignment | `DispatchTests.AProposalChangesNothing` |
| M8-T: postponing and cancelling show in the capacity | `CapacityTests.PostponedAndCancelledWorkGivesItsTimeBack` |
| M8-E: the freer person without the skill is not chosen | `CandidateOrderTests`, `AutomaticAssignmentTests.TheFreerPersonWithoutTheSkillIsNotChosen` |
| M8-E: without a candidate the work stays unassigned with a warning | `AutomaticAssignmentTests.WithoutACandidateTheWorkStaysAndSaysWhy` |
| M8-E: an assignment by hand does not change silently | `AutomaticAssignmentTests.WhatAPersonDecidedStays` |
| A08-T: a shift that passes midnight is one shift | `ShiftTimesTests`, `CapacityTests.ANightShiftIsOneShift` |
| A08-T: a handover to a team that does not fit is refused | `ShiftHandoverTests.ATeamThatDoesNotFitIsRefused` |
| A08-T: the record of the work and its times stay | `ShiftHandoverTests.TheRecordAndItsTimesStay` |
| A32-T: of two moves of the same card the first stays, and the other person sees the present row | `BookingTests.OfTwoMovesTheFirstStays`, the browser test of the page |
| Work of a person who is no longer a technician goes back to the pool | `CapacityTests.WorkOfAPersonWhoIsNoLongerATechnicianGoesBackToThePool`, `CapacityTests.ARoleThatEndsInOneSiteLeavesTheTimeInTheOther` |
| The first booking for another person is an assignment | `BookingTests.AFirstBookingForAnotherPersonStartsLikeAnAssignment` |
| A32-T: a failed move goes back | the test of the page |
| E04-T: of three works one conflicts and two are assigned | `DispatchTests.OneConflictDoesNotStopTheOthers` |
| E04-T: a repeat doubles neither the notification nor the assignment | `DispatchTests.ARepeatChangesNothingTwice` |

## Alternatives Considered

### Alternative 1: Check overlaps only in the application
- **Pros**: No extension and no constraint that the model of the data access layer does not know.
- **Cons**: A path that forgets the lock stores two bookings, and nobody notices.
- **Why not**: The order of work and the capacity both build on this rule. The database keeps it.

### Alternative 2: Store the remaining capacity of each shift
- **Pros**: Reading a month costs less.
- **Cons**: Each change of work, shift, absence or booking has to correct the number.
- **Why not**: A number that is calculated cannot be out of date.

### Alternative 3: A weighted score for candidates
- **Pros**: Skill, distance and load could balance each other.
- **Cons**: Nobody can say why a person was chosen, and a weight can beat a missing skill.
- **Why not**: The history has to name a reason that a person can check.

## Consequences

### Positive
- A planner and the assistant follow the same filters, and the page can say which one refused.
- Work that is postponed or cancelled gives its time back at once.

### Negative
- Work that is longer than a shift needs a booking for each part, one after another.
- A planner of one site changes the skills, the kinds of work and the absences of a person for all sites of that person. The
  planners of the other sites see the change and are not asked.
- A migration needs the right to create a trusted extension. The owner of the database has it.

### Risks
- A shift or an absence that changes later does not move the bookings. The remaining time can become negative, and the page
  shows that.
- A site with much open work costs the worker time. It looks at a site once a minute and at 50 works at most.
