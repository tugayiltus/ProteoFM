# ADR-0049: A guest sends a request through an opened link and follows it with a random key

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Visitors, patients and customers see faults too, and they have no account. The portal of ADR-0037 needs a session, and its
rights must stay as they are. A page that anybody can open brings abuse, and an answer that says too much shows strangers how
an organization works. The requests of guests have to reach the same rules and approvals as all others (ADR-0043).

## Decision

**A link opens a place.** Whoever may manage locations opens a facility or a location in it for guests and chooses services
of the catalog. The link has an end, or none when it is printed as a label. Without a link nothing is open. The address holds
32 random bytes behind `#`, so it does not reach the log of a server. It is shown once, with its QR code, and only a SHA-256
hash is stored. An administrator can withdraw a link at any time. It cannot be opened again.

**What is offered.** Only active, published services for everybody at that facility: not those of a sensitive category and
not those that are limited to departments. The server checks this when the link is made and again whenever a guest reads or
sends. A category that becomes sensitive therefore leaves every link at once.

**What a guest sends.** The service with its form, a title, a description and up to five photos beside those of the form. The
place comes from the link. No name, address or phone number is asked, so there are no contact data to protect, export or
delete (ADR-0025, ADR-0034). What a guest writes into the free text is treated like the text of every request. Photos go
through the present scan. Nobody can open one before it passed, and the guest never gets it back.

**One request for one send.** The browser makes 32 random bytes, the send key, before the first attempt and keeps it for
repeats. The tracking key is the HMAC-SHA256 of the send key under the code of the link. The server can calculate it again and
stores only its hash. The same send gives the same request and the same key, also when the link was withdrawn between the two
attempts. Another content under the same send key is refused.

**What a guest reads.** The tracking key opens the public state, the title of the service, the time and the own words. The
words are a copy from the moment of sending, so a text that a planner writes over the title does not show. The work number, the
messages and notes of the staff, names and other records are not in the answer. The number is not a key anywhere.

**No hint.** An unknown, expired or withdrawn code and one of an inactive place give the same answer. So does every key that
does not exist. Codes and keys travel in the body or in a header and never in an address of the API, and no answer is cached.

**Row level security.** Before the organization is known, a policy shows the program the one row whose hash it holds. All
other work runs inside the organization, like everywhere else.

**Limits.** Each one can be changed in the settings (section `Guests`).

| Limit | Requests | Photos | Reads |
| --- | --- | --- | --- |
| One network address | 20 in an hour | 60 in an hour | 30 in a minute |
| One link | 60 in an hour and 150 in 24 hours | 300 in an hour and 750 in 24 hours | |
| All open links of one organization | 500 in 24 hours | 2,500 in 24 hours | |

What came through a withdrawn link does not count for the organization any more.

**After that it is an ordinary request.** `RequestIntake` is the one place that creates requests, for the portal and for
guests. Rules, steps, approval, service level and lists are the same. Approvals and details carry `isGuest`, and the history
names nobody. Nobody is told by a notification on the side of the guest, because there is no address.

### Routes

| Method and path | Right | Purpose |
| --- | --- | --- |
| `GET`, `POST /orgs/{id}/guest-links` | `ManageLocations` | List and open links |
| `GET /orgs/{id}/guest-links/services` | `ManageLocations` | Services that can be offered at a facility |
| `POST /orgs/{id}/guest-links/{linkId}/revoke` | `ManageLocations` | Withdraw a link |
| `POST /guest/requests/preview` | the code | The place and its services |
| `POST /guest/requests/photos` | the code and the send key | Keep a photo for the request |
| `POST /guest/requests` | the code and the send key | Send the request |
| `POST /guest/requests/status` | the tracking key | Read the public state |

### Proof

| Sentence | Test |
| --- | --- |
| The same request sent again makes one work | `GuestRequestTests.TheSameRequestSentAgainMakesOneWork` |
| A guessed work number opens nothing | `GuestRequestTests.AGuessedNumberOrIdentifierOpensNothing` |
| A withdrawn link opens no new request | `GuestLinkTests.AClosedLinkOpensNoRequestAndLooksLikeAnUnknownOne` |
| A guest chooses the language without an account | `web/e2e/guest.spec.ts` |
| Only allowed services are offered | `GuestLinkTests.OnlyServicesThatAreOpenToEverybodyCanBeOffered` and `AServiceThatBecomesSensitiveLeavesEveryLink` |
| The code is shown once and only its hash is kept | `GuestLinkTests.TheAddressIsShownOnceAndOnlyItsHashStays` |
| The state holds no internal note, no name and no other record | `GuestRequestTests.TheStatusHoldsOnlyTheStateAndTheOwnWords` |
| Rules and approvals work as for every request | `GuestRequestTests.ARequestOfAGuestGoesThroughTheRulesAndTheApprovals` |
| The portal stays as it is | `GuestRequestTests.AGuestChangesNothingForThePortal` |
| Limits for a link, an organization and an address | `GuestLimitTests`, `GuestRequestTests.ALinkAndAnOrganizationTakeALimitedNumberOfRequests` and `OneAddressSendsALimitedNumberOfRequests` |
| A photo waits for the scan and belongs to one request | `GuestRequestPhotoTests` |
| A key shows one row before the organization is known | `RequestCatalogIsolationTests.WithoutAnOrganizationAKeyOpensOnlyItsOwnRow` |

## Alternatives Considered

### Alternative 1: Follow a request with its number and an email address
- **Pros**: Easy to say on the phone, and a lost key could be sent again.
- **Cons**: Numbers count upwards and addresses can be guessed. Contact data of strangers would have to be kept.
- **Why not**: The request must not open with a guessed number.

### Alternative 2: A hidden account for each guest
- **Pros**: The portal could be used without a second way in.
- **Cons**: Sessions, memberships and rights for people whom nobody invited.
- **Why not**: One mistake in the rights of the portal would open it to everybody.

### Alternative 3: The server makes the tracking key at random
- **Pros**: No calculation from two values.
- **Cons**: When the first answer is lost, a repeat cannot get the key, because only its hash is stored.
- **Why not**: The guest would have a request without a way to follow it.

## Consequences

### Positive
- Everybody can report a fault, and the organization decides where and for what.
- A copy of the database opens neither a link nor a request.

### Negative
- A guest who loses the key cannot follow the request any more.
- A printed address cannot be shown again. A lost label needs a new link.
- A link is never deleted. A sample place that ever had one stays when the sample data is removed.
- A guest does not learn why a request was refused, because that text comes from the staff.

### Risks
- Many people behind one address share its limit. The settings can raise it.
- Whoever has a link can use up its hour and its day. The other links stay open. The organization withdraws the link and
  prints a new one. Several misused links together can use up the day of the organization, until they are withdrawn.
- Free text can hold personal data although nobody asks for them. The page says that it is not needed.
