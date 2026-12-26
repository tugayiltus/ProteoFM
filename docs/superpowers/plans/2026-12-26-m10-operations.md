# Operation screens and rights by work type (card M10)

Goal: an administrator can limit a member to some work types, and people see their work as boxes, a week strip, a table and
a board, with a start page for managers and technicians. The decisions stand in
[ADR-0054](../../adr/0054-work-type-limits-labels-and-counts.md).

## Steps

| Step | What | Check |
| --- | --- | --- |
| 1 | Limits by work type and person, in one shared rule | `WorkTypeGrantTests` |
| 2 | The 15 types and 7 sources | `WorkLabelTests` |
| 3 | A handover as part of an escalation level | `EscalationHandoverTests` |
| 4 | Stages, sources and groups in the lists, saved filters | `WorkListTests`, `WorkOverviewTests`, `SavedFilterTests` |
| 5 | Date format and first day of the week, target of the repair time | `UserPreferenceTests`, `RepairTargetTests` |
| 6 | Migration, then the generated files | the run on GitHub |
| 7 | The pages, in five languages | Vitest and Playwright |

## Acceptance

| Sentence | Test |
| --- | --- |
| M10-T: a narrower right narrows list, search, counters, files, PDF and export together | `WorkTypeGrantTests.ALimitNarrowsEverythingTogether` |
| M10-T: a move on the board uses the present transitions | `board.test.tsx`, `workOrders.spec.ts` |
| M10-E: work in two groups does not raise the total | `WorkOverviewTests.WorkInTwoGroupsCountsOnce` |
| M10-E: priority and delay are not told by colour alone | `board.test.tsx` |
| M10-E: a card opens exactly the records that it counted | `WorkOverviewTests.EachFigureOpensItsRecords` |
| A11-T: notification after the first hour, handover after the second | `EscalationHandoverTests.TheFirstLevelTellsAndTheSecondHandsOverOnce` |
| A11-T: work finished in between is not handed over | `EscalationHandoverTests.WorkThatWasHandedInStaysWhereItIs` |
| A11-T: two workers hand over once | `EscalationHandoverTests.TheFirstLevelTellsAndTheSecondHandsOverOnce` |
| E01-T: a test for each of the 22 labels | `WorkLabelTests` (`EachKindOfWorkIsEnteredAndFound` and the tests of the sources), `WorkLabelsTests` |
| E01-T: corrective work from the same template counts once | `WorkLabelTests.CorrectiveWorkFromATemplateIsCountedOnce` |
| E01-T: a safety incident does not switch on physical security | `WorkLabelTests.ASafetyIncidentOpensNoOtherModule` |
| E02-T: a preview in a list does not mark work as read | `WorkListTests.ALookAtTheListMarksNothingAsRead` |
| E02-T: the first reading of the assigned person is recorded once | `WorkListTests.TheFirstReadingIsRecordedOnce` |
| E02-T: several groups do not raise the total | `WorkOverviewTests.WorkInTwoGroupsCountsOnce`, `WorkListTests.WorkOfTwoGroupsIsThereOnce` |
| E03-T: another first day changes the view and leaves the due time | `UserPreferenceTests.AnotherFirstDayLeavesTheDueTimeOfTheSite`, `week.test.ts` |
| A location is copied with everything below it and new codes, without labels, assets and history | `LocationCopyTests` |
| E03-T: without data a target is not reached | `RepairTargetTests.WithoutDataNoTargetIsReached` |

## Connection points

- Approval steps, guests, field rules, meters, downtime records and shifts are built elsewhere. New reads of work have to go
  through `WorkOrderReader.Visible` or `WorkTypeLimits.Within`.
- Suppliers do not exist yet, so there is no filter for them.
