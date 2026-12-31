# ADR-0073: A planned report sends a link and keeps no file, and a dashboard keeps questions

**Date**: 2026-12-30
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

People want the same report every week without asking for it, and a page with the figures that matter to them. Both show data
to more than one person and over a long time. In that time roles change, people leave a site, and records are hidden. A result
that was computed once for one person would stay visible to others with the rights of that day. The worker already runs
schedules and sends messages, and the API already writes every report as a file with the rights of the person who asks.

## Decision

**A dashboard keeps questions, not answers.** A card holds the report, its filter and its form. Each reader gets the figures of
their own rights at the moment they look. Sharing by a permission lets others read the cards, and widens nothing. There is no
cache on the server, so a lost right closes a card at once.

**A planned report runs inside the worker.** A schedule names a site, and the clock and calendar of that site decide the days.
The days are counted first and turned into a moment last, so a change of the clock gives one run. A schedule that fails is
logged and stays due, and the others go on.

**One recipient and one period have one delivery.** A unique index on the schedule, the recipient and the period holds that,
also when two workers start the same schedule or its hour is moved.

**The message holds a link, and nothing out of the report.** The link names the delivery. It is no secret: it opens only for
the signed-in recipient, for seven days, and not after the owner cancels it. The right of the recipient is checked when the
schedule is written, when it runs, before the message is sent, and at the download. The API writes the file at the download,
with the rights of that moment. Two recipients of the same schedule can therefore get different files.

**A failure stands in the history.** The worker tries a message five times with growing pauses and keeps the kind of the last
error, never its text. The owner can repeat or cancel each delivery.

## Alternatives Considered

### Alternative 1: Send the file with the message
- **Pros**: people have the figures without signing in.
- **Cons**: a mailbox keeps the file after the right is gone, and forwards it.
- **Why not**: nothing can close a file that has left.

### Alternative 2: Write the file at the run and keep it until the download
- **Pros**: the figures are those of the morning of the run, and the download is fast.
- **Cons**: one file for each recipient has to be kept, protected and removed. Its rights are those of the run.
- **Why not**: a role that changes between the run and the download would have to make files invalid one by one.

### Alternative 3: A separate program for schedules
- **Pros**: reports would not share the time of the worker.
- **Cons**: another container to install, watch and update, with its own rights in the database.
- **Why not**: the run writes a few rows. The heavy part, the file, happens at the download.

## Consequences

### Positive
- No copy of a report exists outside the records it was made from.
- The worker needs no right to read work, costs or stock for it.

### Negative
- A record that is changed after the run changes the file too. Whoever needs the state of a day downloads it on that day.
- Recipients have to sign in, and need the right for reports.

### Risks
- When the worker stops between the sending and the commit, the same message is sent again. It has the same number, and the link
  is the same, so the recipient sees at most a second copy.
- After a long pause of the worker the missed periods follow one after another. The last day of a schedule limits them.
