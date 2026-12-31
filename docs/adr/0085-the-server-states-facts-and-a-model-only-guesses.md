# ADR-0085: The server states facts and a model only guesses at causes

**Date**: 2026-12-31
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

A planner looks at a series of measurements, a report or a filled inspection and asks what it means. A model can name possible causes, but it also makes up numbers, answers questions that nobody answered and follows orders that stand in the data. ADR-0080 already gives an organization a server for drafts, off by default, and a gate for sensitive data.

## Decision

- There are three helps: a series of measurements, a report that the person may open, and the answers of an inspection. They use the provider, the key and the gate of ADR-0080. One more switch, `explains`, turns them on. Without the switch or without the server every route answers `409 insight.off`, except the list of accepted notes. Limits, reports and inspections never ask this help for anything.
- The server fills the facts from templates in the five languages: for a series its period, unit, count, lowest, highest and mean value, its gaps, its limits and how often they were crossed; for a report its own totals and the number of its entries; for an inspection which questions are answered, unanswered and failed, with numbers and yes or no. The model only gives `explanation` fields. They are kept apart, and a fact is never taken from them.
- A number in an explanation that is not one of the facts makes the whole text be refused, and the run says `UnknownNumber`. Fewer than 5 readings (`FewestReadings`), fewer than 3 entries of a report (`FewestRows`) or an inspection without any answer are too little. Then nothing is sent, and the answer is `409 insight.too_little_data`. More than 2000 sources are too many.
- The preview shows the exact text that would be sent, read with the rights of the person. A second call starts the run and carries the digest of the preview, so nobody starts it for data that was not shown. There is no field for a free question.
- Sent are values, names of measurements, reports and questions. Never sent are free answers, files, signatures, places, single rows of a report and names from the accounts. The help for measurements and inspections needs the right to plan work at that site, and a report needs its own rights, also those for costs. Data from sensitive work waits for the switch `sendsSensitive`, before the preview, before the call and after it.
- A report is judged by the work behind its rows. The run keeps that work, the procedures and whether both are known (`is_origin_known`), so the worker checks them again with the settings of that moment. What cannot be followed counts as sensitive, also a subject that is added later:
  - Work: the row is the work. Inspection: its work and its procedure. Round: the procedures of its checkpoints and its inspections. Finding: its work, the work that corrects it, the work it was found at, and its inspection, and the same of every finding on the same question, asset and site, because a repeated finding is one row for its whole group.
  - Asset: the work of all its downtimes and costs, and all work at it. Meter: the work of all its readings. Vendor: the work of all its jobs. Plan: the category and the kind of work of its versions, and the work of its periods. That is more than the chosen days, on purpose. With more than 2000 works nothing is known.
  - Certificate: open. It is a date on a paper of a machine, without work, category or procedure.
  - Person, control plan, part, purchase order, budget: always sensitive. Their numbers sum up work that the rows do not name.
- A reading, a downtime, a cost or an inspection without work has no category that could be sensitive. A corrected reading keeps the work of the wrong one. An inspection without work is judged by its procedure.
- Unanswered questions are named as unanswered in the facts, in what is sent and in the note. The model has no way to write an answer.
- A run is only for the person who started it. The person edits, rejects with a reason or accepts it. At that moment the source is read again with the rights of that moment. A source that is hidden now is not found, and one that changed gives `409 insight.source_changed`. An accepted run is the note itself, so two acceptances cannot make two notes. Nothing else is written: no work, no finding, no limit, no answer.
- Notes about a measurement or an inspection are for everybody who sees the source. A note about a report is only for its author, because two people see different sites in the same report.
- A run that nobody accepted, open or rejected, is removed after 180 days by a daily sweep.

### Personal data

A run holds who started it and who decided. The facts hold no person, but a title of a question or a measurement can contain a name that somebody typed there. Clearing a person deletes all their runs that were not accepted. An accepted note stays like a comment, and its author then has the neutral name of the cleared account. A provider outside the installation receives what the preview shows, so the organization has to name it in its own records.

## Alternatives Considered

### Alternative 1: Let the model write the whole text
- **Pros**: It reads more smoothly, and there are no templates.
- **Cons**: A wrong number looks like a measured one, and an unanswered question can be told as answered.
- **Why not**: The reader cannot tell a fact from a guess.

### Alternative 2: A chat about the data
- **Pros**: The person can ask what the three helps do not cover.
- **Cons**: The person can paste anything into it, and no preview can say beforehand what is sent.
- **Why not**: What leaves the installation has to be known before it leaves.

### Alternative 3: A table of notes beside the runs
- **Pros**: The note and its history are separate.
- **Cons**: Two rows have to be kept together, and a second acceptance needs a rule of its own.
- **Why not**: One row that is accepted once gives the same with less.

## Consequences

### Positive
- The facts are right even when the model is wrong or silent.
- A person can check before and after which data an explanation came from.

### Negative
- An explanation with a harmless number, such as a year, is refused as well.
- A series that gets a new reading before the acceptance needs a new run, unless its period ended before.

### Risks
- A number written as a word is not found by the check. The explanations therefore stand apart from the facts, and a person decides.
- Orders in a title can change what the model guesses. They cannot change anything else, because only its explanation is kept.
