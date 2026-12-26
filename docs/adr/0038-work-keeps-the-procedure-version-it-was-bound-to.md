# ADR-0038: Work keeps the procedure version it was bound to

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

ADR-0036 gives the organization a library of procedures with numbered versions that nobody can change. A work order has to
name the version that it follows, because a new version must not change the questions of open work. Planners start from a
work order template, so the template has to know its procedure. A failed step can lead to further work from another
template, and such a chain must never come back to its beginning.

## Decision

**What is bound.** A work order template can name one procedure and one department. It names the procedure and not a
version, because the next work from the template has to use the newest rules. A work order names one version. A template
without a procedure works as before, and work without a procedure too.

**When the version is fixed.** It is fixed when the work is created, or when a planner binds a procedure by hand. This is
the newest published version at that moment, unless the planner names an older one. Publishing another version later
changes nothing about this work. The binding can be changed or taken away until somebody has started the work for the first
time, never after that, because answers may already belong to the version. An archived procedure cannot be bound to new
work, but work that already has one of its versions keeps and shows it.

Work that a repetition makes is new work. It gets the newest version of the procedure that its source follows, also when
the procedure is archived by then, because a repetition must not lose its questions without a word.

**Filling from a template.** New work is filled in the form, and the request can name the template. For existing work that
nobody has started, the server first shows the values of the work and those that it would have afterwards. The template fills
description, estimate, department and procedure. An empty value of the template never deletes something. A value that the
template would replace counts as entered by hand. Without a confirmation the server then refuses the whole change and names
these fields. The confirmation holds only for the version of the work and of the template that the planner has seen.
It also holds only for the version of the procedure that was shown: when a newer one was published since, the server
refuses the change. A template without a procedure does not become the template of work that has a procedure. The work
keeps its former template, because the links to the follow-up templates belong to it.

**How a template opens another one.** The links belong to the template: a field of its procedure and the template that opens
when this field fails. Field ids are the same in all versions, so a link survives a new version. The definition of a
procedure stays free of templates and can be copied without them. Before links are saved, the server takes a lock for the
organization, reads all links and refuses a circle over any number of templates. The lock makes a second save wait, so two
saves at the same moment cannot close a circle together. Links of inactive templates count too, because such a template can
become active again. Opening the further work is not part of this decision. It belongs to the card that handles deviations,
and it reads the links of the template at the time of the failure, because these are the links that are checked.

**Who reads what.** A person reads the bound version through the work order, under the same rule that decides whether the
person sees this work. The library stays closed to technicians. Requesters read nothing of it.

## Alternatives Considered

### Alternative 1: the template names a version
- **Pros**: Everybody sees exactly what the next work will ask.
- **Cons**: After each publication somebody has to change every template that uses the procedure.
- **Why not**: A forgotten template would go on with old safety rules without anybody noticing.

### Alternative 2: copy the definition into the work order
- **Pros**: The work needs no other table.
- **Cons**: The same large document stands in every work order, and it is no longer certain that two orders asked the same.
- **Why not**: Published versions cannot be changed or deleted, so a reference is just as safe.

### Alternative 3: keep the links inside the definition of the procedure
- **Pros**: The author sees the step and what follows it in one place.
- **Cons**: Publishing a procedure could close a circle in templates that somebody else keeps, and a copy would take the
  links along.
- **Why not**: The circle is one between templates, so it is checked where templates are saved.

### Alternative 4: refuse a circle with a trigger in the database
- **Pros**: It also holds for a change without the application.
- **Cons**: The rule would exist twice, and the answer could not name the field as easily.
- **Why not**: Only the application has the right to write the table, and the lock closes the gap between two saves.

## Consequences

### Positive
- Open work shows the same questions until its end, and later evidence can point to one fixed version.
- Simple templates, old requests and repetitions without a procedure work unchanged.

### Negative
- A binding cannot be corrected after the work has begun. The planner has to cancel the work and enter it again.
- Saves of links in one organization wait for each other for a moment.

### Risks
- A new version can leave out a field that a link names. The link stays and does nothing. The template shows the id of the
  field, so that a page can point to it.

## Amendment 2026-12-26

Maintenance plans (ADR-0035) follow the same rule. A revision of a plan can name one procedure, and like a template it names
no version.

- A procedure that is chosen has to be published and not archived when the draft is saved, and again when it is published. A
  draft whose procedure was archived in the meantime is refused until the planner takes another one or none.
- A plan that is published with a procedure may be saved and published again with the same procedure after it was archived.
  Otherwise the planner could not change a date without losing the questions. Once another revision is published without it,
  it cannot be chosen again.
- The check holds the procedure until the plan is saved, so nobody archives it in between.
- The terms of a plan always name the field, also when there is no procedure. A client that does not know the field is
  refused and does not take the procedure away without a word.
- The work of each period gets the newest published version at the moment it is made and keeps it.
- When the procedure is archived after the publication, the plan goes on with the newest version, like a repetition. The
  planner ends this with a new revision that names another procedure or none.
- A plan shows the code and the title of its procedure in the library. The questions are read in the library or through the
  work.
