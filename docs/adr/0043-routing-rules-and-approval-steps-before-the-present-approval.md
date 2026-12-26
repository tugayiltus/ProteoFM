# ADR-0043: A published rule proposes the target, and named approvers decide before the present approval

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

A planner reads each request, thinks about who does such work and approves it. Two payment terminals of one category can
belong to two different support units, and some requests need the word of a second person first. An organization wants to
write both down once, and it wants to see beforehand what a rule does.

Approval, assignment, numbers, service levels and the rule for sensitive categories (ADR-0037) already exist. A second way
to approve or to assign would soon differ from the first one.

## Decision

**Data.** Four tables belong to the organization.

| Table | Holds | Changes |
| --- | --- | --- |
| `request_routings` | The only draft of the rules, one row for each organization | With its version, by the right `ManageCategories` |
| `request_routing_rule_versions` | Number, rules and time of a publication | Never: no role of the application has the right |
| `request_routes` | For one request: which version and which rule decided | Never |
| `request_approval_steps` | For one request: position, approver, times, decision, reason | By the approver, by passing on, by the escalation |

The policy `only_open_steps_change` lets the API and the worker change a step only while it has no decision. So a decided step
cannot be rewritten, whatever the application asks for. Passing a step on changes the approver, and the history keeps who
passed it on, from whom, to whom, when and why.

The work order itself stays as it is. While the request waits, it carries no proposed person or queue, because the lists
show work to the person whose name it carries.

**Rules.** A rule has a name, an order, conditions and a result. The conditions are facility, category, service, asset, a
department of the requester and answers. An answer counts only when its values are closed: a choice, a yes or no, a check
box. The result is a person, a team or a department, an expected time, and a list of approvers with the time each one has.
All conditions of a rule must hold. The rule with the most conditions wins, then the lowest order.

**Contradictions.** Two rules contradict each other when they have the same number of conditions and the same order, can
hold for the same request, and have different results. Publishing is refused then, and the fault names both rules. Whether
two rules can hold together is read from the rules alone. An asset can move and a service can change its category after the
publication, so a rule for an asset and a rule for another facility count as possible together. A different order settles
it. Two departments count as possible together too, because a person can belong to both. Two options of one question count
as possible together as well: the next version of a form can turn a single choice into a multiple choice under the same
field, and nothing in the publication of a form refuses that. Yes and no exclude each other.

**The check of people.** An approver of a rule with a facility has to be able to decide there. An approver of a rule without
one has to be able to decide in at least one facility. When the rule names a service and no category, the category of that
service counts, so the check of a sensitive category works too.

**The decision.** One function without a database gets the rules and the facts and returns the rule. The preview and the
creation of a request load the facts with the same checks and call the same function. A request takes the newest version
that is published when its transaction reads it. A version that comes later changes nothing for it. When no rule fits, or
nothing is published, the request waits for the planners as before and has neither a route nor steps.

**Steps.** The steps of the rule come one after the other, before the present approval. The present approval stays the last
one, also after the last step: a planner accepts the target or chooses another one. So nothing becomes active by itself.
Until the last step is decided, the present approval and the present refusal are refused with `approval.step_open`. The
approver of an open step approves it, refuses it with a reason or passes it on. Refusing a step refuses the request in the
present way, with the same message to the requester. Every action takes the version of the work order, locks the row and
raises the version, like the present approval does. Of two decisions at the same moment one wins.

**Who may approve.** An approver needs the right to decide requests in that facility and, in a sensitive category,
membership in a team of it. The right counts at the moment of the decision and not at the moment of the publication. The
approver can pass the step on, with a reason, to another person with that right. Somebody else with that right can do so
when the approver has lost the right or has left, or when the time of the step has passed. Nobody gets a step who is the
approver of another step of the same request, just as a rule names each approver once.

**Who is asked.** The approver of a step hears of it when it opens, also when the approver made the request. When the approver
cannot decide the request at that moment, everybody who can is asked, because one of them has to pass the step on. When the
approver loses the right later, "waiting for me" shows the request to the same people. A question for a decision is work and
not a status message, so nobody can turn it off. The choice about mails stays.

**Who reads the steps.** The list of the approvals and the details of the work show the steps with the approver, the times,
the decision, the reason and each passing on, to those who may manage work in that facility. The details keep them after the
last approval. A sensitive category stays closed to everybody outside its teams.

**The last approval.** An approval without a person and without a queue takes the target of the rule. An approval with a
target takes that one. Both go through `AssignmentRules` with the state of that moment, so a team that was closed since
then is refused. The expected time of the rule goes onto the work in both cases.

**Times.** The first answer to the requester stays the approval or the refusal of the request. A step has its own times and
does not touch the service level.

**Escalation.** The present sweep finds an open step whose time has passed and tells, once for each step and approver, the
people who may decide this request. Whoever may not see the request gets nothing.

**Upgrade.** A request from before the upgrade has no route and no steps, so it is approved in the present way.

### Routes

| Method and path | Right | Purpose |
| --- | --- | --- |
| `GET`, `PUT /request-routing` | `ManageCategories` | Read and change the draft |
| `POST /request-routing/publish` | `ManageCategories` | Publish the draft |
| `GET /request-routing/versions`, `/versions/{number}` | `ManageCategories` | Read what was published |
| `POST /request-routing/preview` | `ManageCategories` | Which rule a sample picks, in the draft or in a version |
| `GET /approvals` | `ManageWorkOrders` | New: `waitingForMe`, `departmentId`, the route, the form and the steps of each row |
| `GET /work-orders/{id}/approvers` | `ManageWorkOrders` | To whom a step can be passed on |
| `POST /work-orders/{id}/approval-steps/{stepId}/approve`, `/reject`, `/pass-on` | `ManageWorkOrders` | Decide or pass on |

### Readings

- A category in a rule means that category and not the ones below it.
- The department, in a rule and in the filter of the list, is a department of the requester.
- "Waiting for me" holds the requests whose open step is mine, those whose approver cannot decide any more, and those that
  wait only for the last approval. A step whose time has passed stays with its approver there; the escalation tells the others.
- A named approver is a person. Roles and teams are not approvers yet.

### Proof

| Sentence | Test |
| --- | --- |
| Two terminals of one category go to different units | `RequestRoutingTests.TwoTerminalsOfOneCategoryGoToDifferentTeams` |
| Two decisions at the same moment give one result | `ApprovalStepTests.TwoDecisionsAtTheSameMomentGiveOneResult` |
| A technician cannot start while a step is open | `ApprovalStepTests.NobodyWorksBeforeTheLastApproval` |
| The steps of an approver who left can be passed on | `ApprovalStepTests.AStepOfSomebodyWhoLeftCanBePassedOn` |
| A device of another facility tells nothing | `RequestRoutingTests.AnAssetOfAnotherFacilityTellsNothing` |
| A step whose approver lost the right reaches those who can pass it on | `ApprovalStepTests.AStepWhoseApproverLostTheRightBeforeItOpensAsksThoseWhoCanPassItOn` and `AStepWhoseApproverLosesTheRightLaterWaitsForThoseWhoCanPassItOn` |
| Nobody gets two steps of one request | `ApprovalStepTests.NobodyGetsTwoStepsOfOneRequest` |
| The steps stay readable after the decision | `ApprovalStepTests.TheDetailsKeepTheStepsForThePlanners` |
| An approver of a rule without a facility can decide somewhere | `RequestRoutingTests.AnApproverOfARuleWithoutAFacilityCanDecideSomewhere` |
| Contradicting rules cannot be published | `RequestRoutingTests.ContradictingRulesAreNotPublished` and `RoutingDecisionTests` |
| Preview and request agree | `RequestRoutingTests.ThePreviewAndTheRequestPickTheSameRule` |
| A rule published while a request is sent | `RequestRoutingTests.ARulePublishedMeanwhileDoesNotChangeTheRequest` |
| The same request sent twice | `ApprovalStepTests.TheSameRequestSentTwiceHasItsStepsOnce` |
| Foreign sensitive requests leave no trace | `ApprovalStepTests.AForeignSensitiveRequestLeavesNoTrace` |
| Escalation reaches only entitled people | `ApprovalEscalationTests` |
| Requests from before the upgrade can be approved | `UpgradeTests.AWaitingRequestSurvivesTheRoutingUpgrade` |

## Alternatives Considered

### Alternative 1: The last named approver activates the work
- **Pros**: One decision less for the planners.
- **Cons**: The target of the rule would become work without anybody who plans the day.
- **Why not**: An approver says yes or no to the wish. Who does the work and when is the present task of the planner.

### Alternative 2: Write the target onto the work order when it is created
- **Pros**: No table for the route.
- **Cons**: The proposed person would see a request that nobody approved, in the lists and in the search.
- **Why not**: Every query on work orders would need an exception.

### Alternative 3: Copy the result of the rule into each request
- **Pros**: The route can be read without the version.
- **Cons**: The same values are stored twice and can differ.
- **Why not**: A version that nobody can change gives the same proof once.

## Consequences

### Positive
- There is still one way to create, one to approve and one to assign.
- For every request it can be read which rule decided, also after the rules have changed.

### Negative
- A request with one named approver needs two decisions.
- Some rules that never meet in practice need a different order before they can be published. That holds for each pair of
  rules that differ only in the option of one question.

### Risks
- An approver can approve a step of a request that he sent himself, like a planner can today.
- A step can wait without a way on when the only other person with the right already has a step of the same request. Somebody
  has to get the right then, or the requester takes the request back.
- The way back of the migration removes routes and steps. A request with an open step can then be approved at once by any
  planner. Decide the open steps before you go back.
