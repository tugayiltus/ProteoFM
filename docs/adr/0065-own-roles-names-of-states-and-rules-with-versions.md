# ADR-0065: Own roles, names of states, and rules with versions

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Six roles fit most organizations, but not all. Some want a person who only reads reports, or one who only manages labels. Some
call a state of work by another word. And some repeat the same step by hand for every request: give it to a team, tell somebody,
plan a check a week later.

Each of the three can break something that other parts rely on. A free choice of permissions lets people give themselves more
than they have. A free state changes promised times and closing rules. A rule can act twice, or start another rule and never end.

## Decision

**Own roles.** `identity.role_profiles` holds a name and a part of the permissions, and `identity.role_profile_grants` gives it to
a member for the organization or for one facility, like the present roles. The present roles stay as they are. Whoever gives,
takes away or changes a role needs every permission in it, in the same place. A change of a role counts for the whole
organization, because others can have it anywhere: it needs what the role gives before and after the change. `ManageMembers` and
`ManageOrgSettings` are never part of an own role. The database refuses them too. So an own role never makes an administrator, and
the rule for the last administrator stays the same.

**Names of states.** `org.status_names` holds a name per state and language. It is only shown. Rules, filters, promised times, the
contract, exports and mails use the state itself. Two states cannot have the same name in one language. The names come with the
account, because almost every page shows a state.

**Rules.** A rule has a draft, and versions that never change after publishing. It has one trigger (new work, or a state that a
person changed), conditions that must all fit, and one action: assign, notify, or follow-up work. Publishing makes the next
version and puts it in force. Only the newest version of a rule that is not stopped acts.

**Once.** `org.rule_runs` has a unique key over the version and the event. The run and its effect are written in one transaction,
so a repeated message of the outbox changes nothing.

**No chain.** Work and changes that come from a rule carry that mark, and no rule reads such an event. There is no setting to allow
it.

**The rights of the publisher.** A rule acts with the rights that its publisher has at that moment, through the same checks that a
person meets: assignment rules, sensitive categories, limits by work type, and a trial that is over. When the publisher leaves,
the rule stops working. A refused action is a row of the history with its reason.

**Trial.** The trial compares the draft with the newest 200 pieces of work that the person sees. It uses the same conditions and
checks and writes nothing.

## Alternatives Considered

### Alternative 1: Free permissions on each member

- **Pros**: No role to make first.
- **Cons**: Nobody can say later who has what, and a change means to edit every member.
- **Why not**: A name for a part of the permissions can be read and changed in one place.

### Alternative 2: Own states with their own transitions

- **Pros**: The process of an organization can be drawn exactly.
- **Cons**: Promised times, reports, closing rules and the phone pages would need to know each state.
- **Why not**: Almost always only the word is different. A name gives that without a second process.

### Alternative 3: Rules act as the system

- **Pros**: A rule goes on when its publisher leaves.
- **Cons**: It could do what no person in the organization may do, and nobody would answer for it.
- **Why not**: Publishing would be a way around the permissions. A new publisher takes over with one click.

### Alternative 4: A chain of rules with a limit of steps

- **Pros**: Longer processes without a person.
- **Cons**: Two rules can undo each other, and the reason is hard to find in the history.
- **Why not**: One rule, one step. A chain can come later as an own decision.

## Consequences

### Positive

- An organization fits the words, roles and usual steps to itself without a change of the program.
- The history answers why something happened, with the version that decided.

### Negative

- Mails, files and exports show the state of the app and not the own name.
- When a publisher loses a right, the rules of that person are refused until somebody else publishes them.

### Risks

- A rule with a wide condition can assign much work at once. The trial shows this before publishing, and stopping works at once.
- The migration cannot be taken back while somebody has an own role or a rule is in force. The way back stops with a reason.

## Amendment 2026-12-27

Quality holds, stock, vendors, purchases and costs came with their own permissions, and people of vendors with a portal.

- An own role can hold each of the new permissions, at the sites where it is given. Only `ManageMembers` and `ManageOrgSettings` stay
  with the administrators of the organization.
- Whoever is told or listed because of a permission is found by the permission, so a person with an own role counts like one with a role
  of the app. A permission to change something brings no prices: they need `ViewStockCosts`, also in the answer to the change.
- A person of a vendor gets no own role, and the database refuses it too. Their session reads neither the names of the states nor the
  rules. It reads the own roles, because a step of a vendor tells the people who plan.
