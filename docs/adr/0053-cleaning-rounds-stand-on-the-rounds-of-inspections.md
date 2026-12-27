# ADR-0053: Cleaning rounds stand on the rounds of inspections

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

A cleaning round goes through the places of a zone in a fixed order. Somebody has to prove that they were at each place, show
what it looked like before and after, and a supervisor looks at the result. Rounds of inspections (ADR-0044) already have
programs, a frequency, a window, ordered checkpoints, a procedure for each place, answers and evidence (ADR-0042). Failed
answers already become findings with corrective work (ADR-0045). A second engine for rounds would repeat all of that and
would drift away from it.

## Decision

**What is shared.** A program of cleaning is a program of inspections, and a cleaning round is a round of inspections. The
frequency, the window, the order, the person of each place, the procedure, the answers, the evidence, the hand-in and the
sweep that makes the rounds are the same code and the same rows. Five tables stand beside them:

| Table | Holds |
| --- | --- |
| `org.cleaning_programs` | The zone, the shift, the products and the equipment of a program |
| `org.cleaning_rounds` | The same as it was when the round was made, what the round repeats, and when its delay is told |
| `org.cleaning_confirmations` | Who confirmed a checkpoint, and when |
| `org.cleaning_checks` | The verdict of the supervisor |
| `org.cleaning_follow_ups` | The work that follows from what was reported at a place |

The row beside it decides what a program or a round is. The lists, the reports and the changes of inspections leave cleaning
out, and those of cleaning show nothing else.

**What a program needs.** Each checkpoint is a place inside the zone, or the zone itself, and stands there once. Its procedure
asks for a photo at the start and one at the hand-over, and both are required. A shift is a name of the round, not a plan of
persons.

**What a confirmed checkpoint is.** The person who is responsible for the next place scans its label or types the code. The
server compares it with the label of that place that is valid now. Every other code gets the same refusal, whether it belongs
to another place or to none. The confirmation and the inspection of the place are made in one transaction. The first
confirmation stays, also when the inspection is cancelled and begun again. The rule stands in the shared code that opens an
inspection, so the route of the inspections is no way around it.

**When a round is complete.** All of its places are confirmed and their inspections are handed in. This is counted at each
request and stored nowhere. A round that ended without a place stays incomplete, also when the supervisor accepts it.

**A place that is left out.** It needs a reason. When the round ends, its open places get one new round that makes up for them,
and the planners are told. A place that is left out there too stays with the planners, so that rounds do not follow each other
without an end. "Does not apply" does not exist in cleaning.

**A round that nobody began.** It is missed when its window ends. The worker that tells of the delay makes one new round with all
of its places in the same transaction, with the reason `NotStarted`, which belongs to the system. It locks the row, and an
index allows one round for each reason, so two workers cannot make two. The missed round cannot begin any more after that. A
missed make-up round makes no further one. There is also none for a round that was made after its own window, for a facility
that is not in use, and after a trial. The planners are told of the delay in each case.

**A delay.** `notice_at` is the end of the window. The worker finds the rounds that passed it, takes the row, clears the
time and tells the planners and the people whose places are open, through the outbox and in one transaction. The end of the
round clears it too.

**The check.** Somebody with `ManageWorkOrders` at the facility accepts a finished round or has some of its places cleaned
again, with a reason. Whoever confirmed a place of the round or handed one in cannot check it. A round is checked once. Cleaning
again makes one round of the named places.

**One follow-up.** A nonconformity makes a finding each time, because each is a fact of its own visit. The work is another
matter: a place of a program has one open follow-up. Whether it is open is decided at the time of the hand-in, and without
asking what the reader may see. A report locks the program, then adds to the open one or makes new work, whatever the rule
for findings says. An index allows one row without an end for each program and place, so two reports at the same moment
cannot make two. The next report after the work ended closes the row and begins a new one. A planner who asks for corrective
work of such a finding is refused while the follow-up is open.

One work belongs to one finding, by an index of the findings. So the later findings do not name the follow-up. A person
corrects and verifies them by hand, and their page says that open work for the place exists.

New work about the same matter takes the category of the earlier work, whether a report or a planner makes it. When that
category is sensitive, the work goes to the same team. A finding keeps the work whose category counts in
`origin_work_order_id`, written in the transaction of the report, also when no work can be made then. It is the open follow-up,
or what the latest finding of the place names that is not closed. When the follow-up has ended and all findings of the place
are closed, a report begins a new matter: it stores nothing, and its work takes no category. While a
matter has no work yet, nothing is stored either. Its first work, made by a report or by a planner, then becomes the origin of
all its open findings that have none, in the same transaction and while the program is held. Closed findings stay as they are.
When a planner orders work for a finding that still has no origin, for example because it was opened again, the origin of the
matter is looked up in the same way and stored first.
Findings from before this column are not filled in, because no installation holds this table yet.

The round shows the follow-up only to people who may open it. Others see neither its number nor its address.

**The report** counts by facility, zone and shift, and by the day on which a round begins: the rounds, the complete ones, the
planned places, the done ones, those that a later round made up for, also after a round that nobody began, and those that
were cleaned again. A round that repeats places adds nothing to what was planned.

**Data.** The migration does not go back while a program of cleaning exists, because the version before cannot keep it.

**Routes**, below `/api/v1/orgs/{tenant}`: `cleaning/programs` and `cleaning/programs/{id}` to read, create and change,
`POST cleaning/programs/{id}/rounds`, `GET cleaning/rounds` and `cleaning/rounds/{id}`,
`POST cleaning/rounds/{id}/checkpoints/{checkpoint}/confirm` and `/leave-out`, `POST cleaning/rounds/{id}/check` and
`GET reports/cleaning`. Answers and evidence use the routes of the inspections.

**What proves it.**

| Sentence | Test |
| --- | --- |
| With two of three places confirmed the round is not complete | `CleaningRoundTests.ARoundWithTwoOfThreePlacesConfirmedIsNotComplete`, `CleaningRoundTests.ARoundWithEveryPlaceConfirmedAndCleanedIsComplete` |
| The label of another place is refused | `CleaningRoundTests.TheLabelOfAnotherPlaceIsRefused`, `CleaningRoundTests.ALabelThatWasReplacedIsRefused` |
| A repeated nonconformity makes one follow-up, also at the same moment | `CleaningFollowUpTests.ANonconformityThatIsReportedAgainMakesOneFollowUp`, `CleaningFollowUpTests.TwoReportsAtTheSameMomentMakeOneFollowUp`, `CleaningIsolationTests.APlaceHasOneOpenFollowUp` |
| After the work ended a new report makes new work | `CleaningFollowUpTests.AfterTheWorkEndedANewReportMakesNewWork` |
| Sensitive work stays the only follow-up and is hidden from others | `CleaningFollowUpTests.ASensitiveFollowUpStaysTheOnlyOneAndIsHidden` |
| New work about a hidden matter is hidden too, and a new matter is not | `CleaningFollowUpTests.WorkAfterAClosedFollowUpStaysHidden`, `CleaningFollowUpTests.WorkThatAPlannerMakesAfterAHiddenFollowUpStaysHidden`, `CleaningFollowUpTests.WorkThatAPlannerMakesStaysHiddenAfterTheEarlierFindingsClosed`, `CleaningFollowUpTests.WorkForAnOldFindingTakesTheCategoryOfItsOwnMatter`, `CleaningFollowUpTests.WorkForAFindingFromBeforeTheFirstWorkStaysHidden`, `CleaningFollowUpTests.TheFirstWorkByHandCountsForTheOtherOpenFindings`, `CleaningFollowUpTests.WorkForAFindingThatIsOpenedAgainStaysHidden`, `CleaningFollowUpTests.ANewMatterTakesNoCategoryFromAFinishedOne` |
| A later finding is closed by hand | `CleaningFollowUpTests.ALaterFindingIsClosedByHandWhileTheWorkGoesOn`, `findings.test.tsx` |
| A round that nobody began is made up for once, also with two workers | `CleaningNoticeTests.ARoundThatNobodyBeganGetsOneMakeUpRoundAlsoWithTwoWorkers`, `CleaningNoticeTests.AMissedMakeUpRoundMakesNoFurtherOne` |
| Other late rounds get no make-up round | `CleaningNoticeTests.ALateRoundThatSomebodyBeganGetsNoMakeUpRound`, `CleaningNoticeTests.ARoundThatAStandstillMadeTooLateGetsNoMakeUpRound`, `CleaningNoticeTests.ARoundThatIsMadeUpForCannotBeginAnyMore` |
| A program has a zone, ordered places, a shift, a frequency, persons, products and equipment | `CleaningProgramTests.AProgramHasAZonePlacesInTheirOrderAShiftAFrequencyPeopleAndLists` |
| The places come in their order | `CleaningRoundTests.ThePlacesComeInTheirOrder` |
| The code can be scanned or typed | `CleaningRoundTests.TheCodeCanBeScannedOrTyped` |
| The routes of the inspections are no way around the label | `CleaningRoundTests.TheRoutesOfInspectionsDoNotLeadAroundTheLabel` |
| A place needs evidence before and after | `CleaningRoundTests.APlaceIsHandedInWithAPhotoBeforeAndOneAfter`, `CleaningProgramTests.TheProcedureAsksForAPhotoBeforeAndOneAfter` |
| A supervisor who did not clean checks the round | `CleaningRoundTests.ASupervisorWhoDidNotCleanAcceptsTheRound`, `CleaningRoundTests.NobodyChecksTheirOwnWork`, `CleaningRoundTests.TwoChecksAtOnceLeaveOne` |
| Places are cleaned again with a reason | `CleaningRoundTests.PlacesAreCleanedAgainWithAReason` |
| A place that is left out has a reason and is made up for once | `CleaningRoundTests.APlaceIsLeftOutWithAReasonAndMadeUpForOnce`, `CleaningIsolationTests.ARoundIsRepeatedOnceForEachReason` |
| A delay is told once | `CleaningNoticeTests.ALateRoundIsToldOnceToThePlannersAndThePeopleOfTheOpenPlaces`, `CleaningNoticeTests.ARoundThatEndedInTimeIsNotLate` |
| The planners hear of a place that was left out | `CleaningNoticeTests.ThePlannersHearOfAPlaceThatWasLeftOut` |
| The report counts by zone and shift | `CleaningReportTests.EachZoneAndShiftCountsPlannedDoneAndCleanedAgain` |
| Organizations stay apart, and history stays | `CleaningIsolationTests`, `IsolationCatalogTests` |
| After a trial only reading is left | `TrialTests.AfterTheEndRoundsOfCleaningCanOnlyBeRead` |

## Alternatives Considered

### Alternative 1: An engine of its own for cleaning
- **Pros**: No row beside another one, and no rule about cleaning inside the code of the inspections.
- **Cons**: Frequency, window, order, answers, evidence, hand-in and findings would exist twice.
- **Why not**: Each correction would have to be made in two places, and one would be forgotten.

### Alternative 2: Columns for cleaning in the tables of the inspections
- **Pros**: One row for each round.
- **Cons**: Most rows leave the columns empty, and the database cannot say which belong together.
- **Why not**: Rows beside them keep their own constraints and rights, and the present tables stay as they are.

### Alternative 3: One finding for repeated reports instead of one work
- **Pros**: The list of findings stays short.
- **Cons**: A finding belongs to one question of one inspection (ADR-0045). The second visit would lose what it found.
- **Why not**: What was seen at each visit is history. Only the work must not be done twice.

### Alternative 4: Prove the presence with the position of the phone
- **Pros**: Nothing has to be scanned.
- **Cons**: It is not exact inside buildings, and the position of a person is personal data.
- **Why not**: The label is already at the place and says enough.

## Consequences

### Positive
- Whatever inspections learn later, cleaning has too.
- The proof, the check and the follow-up hold in the database, not only in the pages.

### Negative
- The shared code of the rounds asks at three places whether a round is one of cleaning.
- A procedure without both photos cannot be used for cleaning, so an organization may need one more procedure.

### Risks
- A label can be photographed and scanned somewhere else. The photos before and after are the second proof.
- The shift is a text. When shifts of persons exist, `cleaning_programs.shift` and `cleaning_rounds.shift` are where they connect.
