# ADR-0034: A phone number is confirmed by a code, and an invitation by phone still ends at an email address

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

People at a site often know the phone number of a colleague and not the email address. Card G3 asks for confirmed phone
numbers, invitations by phone and join links with a number. It names an outside identity server, which ADR-0001 decided
against. Text messages bring new dangers: six digits are easy to guess, each message costs money, a public form can
send messages to strangers, and a number is personal data. Accounts, sign-in and recovery rest on email addresses.

## Decision

- **One form.** `PhoneNumbers` turns each spelling into E.164 before a number is stored or compared, and the database
  checks the form. A number without its country is refused, because a guess could reach a stranger. A unique index lets
  one number have one open invitation in an organization, also when two requests arrive together.
- **A phone number is no sign-in name.** It stands in the profile, is not unique among the accounts, and opens nothing.
  A new or changed number is unconfirmed until its own code is entered.
- **Codes.** `identity.phone_codes` has a row for each request. The worker creates the six digits while it writes the
  message, and stores an HMAC with a key of its own for the row. The key is encrypted with the key ring, which is not
  in the database, so a copy of the database does not give the code away. A code works once, for 10 minutes and for
  5 tries, and only the newest one counts. A wrong try is stored before the refusal.
- **Limits.** 60 seconds between two messages. In 24 hours 5 messages for a number, 5 for a person or guest, 100 for a
  join link and `Sms__MostMessagesPerDay` (200) for an organization. They are counted under the lock of the
  organization. Messages also count for the early limit of ADR-0029.
- **A limit of others stays hidden.** A guest sees only the limits of the own requests. When the number, the link or
  the organization is full, the answer is that of a sent code, and the attempt is stored without the number. It counts
  for the guest and for nobody else, so the next answers are the same too. A person in the profile learns about the
  limit of the organization, but not about that of a number, which would tell what others sent there.
- **A guest is counted by the address.** Each mail gives a new proof, so the proof cannot carry the limits. The row holds
  a part of the SHA-256 hash of the organization and the address instead, and the code works only with the proof that
  asked for it.
- **An invitation by phone has two steps.** The code of the text message only lets the person name an email address.
  The known invitation by email then goes there, and accepting it is unchanged. So an account always has a proven
  address, and there is one way into an organization. An address that is invited already gets no second mail. The
  answer is the same, and it counts as one of the 5 tries of the day, so nobody can search for invited addresses. The number is not copied into the new account: a mistyped address
  would otherwise carry the number of one person into the account of another.
- **Join links get a number, not a second way.** A guest who has proven an address may also confirm a number. The
  administrator sees it with the request. The request is still all that a link gives (ADR-0029).
- **An adapter for the messages.** `ISmsSender` has two implementations: none, which is the default, and one that
  writes each message into the mail box for development. A real installation refuses to start with the second one
  (ADR-0030). A provider adds a third. Messages go through the outbox, in the transaction of the change.
- **Nothing private stays behind.** Events and audit entries hold identifiers only. The clearing of personal data
  (ADR-0025) finds the copies by the address and by the numbers that the organization holds. Only a confirmed number
  of an account counts there, because anybody can type the number of somebody else. An invitation that names the
  address of another person stays, because people can share a number.
- **The contact picker gives one number.** The browser shows its own list and hands over the chosen entry. The web app
  asks for the number only, and sends it only when the invitation is sent. Without the browser's support, typing works.

## Alternatives Considered

### Alternative 1: Accounts with a phone number instead of an address
- **Pros**: One step less for a person without a mailbox at hand.
- **Cons**: Sign-in, recovery and every message would need a second way. Numbers are given to new owners after a while.
- **Why not**: A recycled number would open the account of somebody else.

### Alternative 2: A plain hash of the code, as for links
- **Pros**: No key.
- **Cons**: A million values are tried in a moment, so the hash is as good as the code.
- **Why not**: Links have 256 random bits, a code has 20.

### Alternative 3: A library for phone numbers
- **Pros**: It knows the length and the blocks of each country.
- **Cons**: One more dependency with data that needs updates.
- **Why not**: One form for comparing needs only the country code and the zero after it. The code proves the rest.

### Alternative 4: Messages from the request, without the outbox
- **Pros**: The person sees at once when a provider refuses.
- **Cons**: A message without its change after an error, and a second path that a restored copy would have to stop.
- **Why not**: Side effects of an organization go through the outbox.

## Consequences

### Positive
- An installation does not change until its operator turns an adapter on.
- The email invitation, the join link and the approval work as before.

### Negative
- A person who is invited by phone needs a mailbox.
- There is no provider yet, so a real installation cannot send text messages.
- Opening an organization at `/register` (ADR-0029) takes no number. That registration belongs to no organization, so there is neither
  an outbox nor a limit for it. The founder adds the number in the profile.

### Risks
- The limit for a number holds within one organization, because an organization must not learn what others do. Many
  organizations together can send more to one number.
- Clearing personal data takes the number out of the stored requests and invitations. The limits of the person, the
  link and the organization go on, but the number starts again and can get 5 more messages within the same day. To
  prevent it, the number would have to stay, or a hash of it, and numbers are few enough to try them all.
- The hash of an address is no secret for somebody with a copy of the database who already guesses the address. The row
  is deleted with the first request a day later.
- Expired rows of `identity.phone_codes` stay until the next request in the organization, at most with a number, never
  with a usable code.
- After a restore, waiting messages and stored codes must not be used. The events `phone.code_requested` and
  `invitation.sms_requested`, and the columns `phone_code_hash`, `code_hash` and `code_key`, belong to that rule.
