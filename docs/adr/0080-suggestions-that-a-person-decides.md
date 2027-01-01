# ADR-0080: Suggestions that a person decides

**Date**: 2026-12-31
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

People report by voice, with a picture or in a few words. A planner turns that into work: a title, a kind, an asset, a department, a time. A server can write out a recording and draft these fields. Its answer can be wrong, its source can carry orders for a machine, and the words of an organization would leave the installation. No outside provider was chosen for the product.

## Decision

- An organization chooses two servers, each on its own: one that writes out recordings, one that drafts work. Both are off until then, and nothing leaves the installation. The operator has to approve each host. A key is stored encrypted for the organization and the address, and is never shown again.
- Only the worker calls a server. A call follows no redirect, ends after 30 seconds and is tried three times. The event and the log name records, never words. After a trial nothing is sent.
- What belongs to a sensitive category, an incident or a limited kind of work stays inside, unless the organization decided otherwise. Words without a category count as sensitive. The work that a finding or an alarm comes from counts as much as the suggestion itself. It is looked at when the suggestion is made, right before the call and again after it, because it can become sensitive meanwhile.
- A recording has its own record with the words of the server and the words of the person. Neither knows anything of a suggestion. When the server fails, the recording stays and the person writes the words. The confirmed words make exactly one request.
- A suggestion stores each field with its value, its first value, the field of the source that it came from, how sure it is, and who set it. The version of the source stands beside it. What a person set is never overwritten by a server.
- The symptom, the suggested kind of work and the grounds are separate. There is no field for a root cause. The answer shows the cause that a person confirmed on the finished work, and nothing else does.
- Grounds are the finished work and the published procedures of the chosen asset, as far as the person sees them. The server gets identifiers and texts of these only, and an identifier that was not offered is dropped. Sensitive work is never a ground, and the grounds are looked at again right before the call.
- The answer of a server is data. Only known fields with allowed values are read, and nothing in it can choose a person, approve or close work.
- The asset is matched inside the site, by code, name and labels. One clear match is taken. Two of the same name, or a weak match, wait for the person.
- An approval checks the rights of that moment, the version of the source, the choice of the asset and the calendar again, and makes the work through the same service as every other work. So the rules of the site for photos and proof hold too. The source and the suggestion are locked, so two approvals make one work. A finding or measurement with work leads to that work.
- A decision is a row of its own that the application can neither change nor delete.

These readings of the requirement are part of the decision:

- A suggestion whose source changed is rejected and made anew. It is not adapted silently.
- An approval gives the work to a person only when the planner names one.
- A picture is sent as its small preview, which has no place and no device in it.
- Whether text may be sent and who may read the result are two questions. Everybody who sees a suggestion reads its draft. So sensitive work gives no ground, also when the organization sends sensitive text and also for a sensitive suggestion.
- No real server was tried. The two contracts are described by this product, and the tests use a server of their own. A provider needs an adapter that speaks the contract, and a decision about its data.

## Alternatives Considered

### Alternative 1: The server makes the work, and a person corrects it
- **Pros**: The fastest way from a voice to work.
- **Cons**: A wrong or misled answer reaches technicians before anybody reads it.
- **Why not**: The requirement forbids work, assignment and orders without a person.

### Alternative 2: One provider built in, with the key of the operator
- **Pros**: Nothing to set up for an organization.
- **Cons**: The words of every organization would go to a company that none of them chose.
- **Why not**: Sending words outside waits for a decision of the organization about its data.

### Alternative 3: The transcript as a field of the suggestion
- **Pros**: One record less.
- **Cons**: A failed draft would endanger the words, and a requester without the right to plan could not use a recording.
- **Why not**: The words have to stand apart from any classification.

## Consequences

### Positive
- Everything works without a server: the words fill the title and the summary, and the person fills the rest.
- Each value can be traced to its source, and each decision to a person.

### Negative
- An organization has to run or contract a server that speaks the contract before it gets drafts.
- A changed source costs a new suggestion.
- Solutions of sensitive work never help a draft, not even for the people who handle that category.

### Risks
- A server can still suggest something wrong that looks right. The confidence and the source field are shown for that reason, and a person decides.
- The words of a source may contain personal data. They stay with the suggestion as content of work, like the description of work.
