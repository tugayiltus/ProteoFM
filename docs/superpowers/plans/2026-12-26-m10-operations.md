# Operation screens and rights by work type (card M10)

Goal: an administrator can limit a member to some work types, and people see their work as boxes, a week strip, a table and
a board, with a start page for managers and technicians. The decisions stand in
[ADR-0054](../../adr/0054-work-type-limits-labels-and-counts.md).

## Steps

| Step | What | Check |
| --- | --- | --- |
| 1 | Limits by work type and person, in one shared rule | `WorkTypeGrantTests` |
| 2 | The 15 types and 7 sources | `WorkLabelTests` |
| 3 | A handover as part of an escalation level | `HandoverTests` |
| 4 | Stages, sources and groups in the lists, saved filters | `WorkOverviewTests`, `SavedFilterTests` |
| 5 | Date format and first day of the week, target of the repair time | `ViewPreferenceTests`, `WorkOverviewTests` |
| 6 | Migration, then the generated files | the run on GitHub |
| 7 | The pages, in five languages | Vitest and Playwright |

## Acceptance

| Sentence | Test |
| --- | --- |
| M10-T: a narrower right narrows list, search, counters, files, PDF and export together | `WorkTypeGrantTests.A_limit_narrows_everything_together` |
| M10-T: a move on the board uses the present transitions | `board.test.tsx`, `workOrders.spec.ts` |
| M10-E: work in two groups does not raise the total | `WorkOverviewTests.Work_in_two_groups_counts_once` |
| M10-E: priority and delay are not told by colour alone | `board.test.tsx` |
| M10-E: a card opens exactly the records that it counted | `WorkOverviewTests.Each_figure_opens_its_records` |
| A11-T: notification after the first hour, handover after the second | `HandoverTests.The_first_hour_notifies_and_the_second_hands_over` |
| A11-T: work finished in between is not handed over | `HandoverTests.Finished_work_stays` |
| A11-T: two workers hand over once | `HandoverTests.Two_workers_hand_over_once` |
| E01-T: a test for each of the 22 labels | `WorkLabelTests.Each_type_is_mapped`, `Each_source_is_mapped` |
| E01-T: corrective work from the same template counts once | `WorkLabelTests.Corrective_work_of_a_template_counts_once` |
| E01-T: a safety incident does not switch on physical security | `WorkLabelTests.A_safety_incident_opens_no_module` |
| E02-T: a preview in a list does not mark work as read | `WorkOverviewTests.A_list_does_not_mark_work_as_read` |
| E02-T: the first reading of the assigned person is recorded once | `WorkOverviewTests.The_first_reading_is_recorded_once` |
| E02-T: several groups do not raise the total | `WorkOverviewTests.Work_in_two_groups_counts_once` |
| E03-T: another first day changes the view and leaves the due time | `ViewPreferenceTests.The_first_day_leaves_the_due_time`, `week.test.ts` |
| E03-T: without data a target is not reached | `WorkOverviewTests.Without_data_no_target_is_reached` |

## Connection points

- Approval steps, guests, field rules, meters, downtime records and shifts are built elsewhere. New reads of work have to go
  through `WorkOrderReader.Visible` or `WorkTypeLimits.Within`.
- Suppliers do not exist yet, so there is no filter for them.
