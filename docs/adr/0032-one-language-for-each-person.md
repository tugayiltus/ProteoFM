# ADR-0032: One language for each person, chosen in one order everywhere

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The interface has five languages (ADR-0011). Client and server decided about them in different ways: the browser counted
only before the sign-in, a file came in English when nobody asked for a language, and lists were sorted by the rules of
the database. Mails to a new person came in the language of the organization, whatever the page showed. The language could
be changed only in the profile and before the sign-in.

## Decision

- One order everywhere: the open choice, the saved choice of the person, the first supported language of the browser, the
  language of the organization, Turkish. `chooseLocale` in the client and `Languages.Choose` on the server hold it.
- The open choice lives in the session storage of the tab, so it lasts through a sign-in at an identity provider.
  `PUT /profile/language` makes it the saved choice. It needs no version, because the last choice counts. If saving fails,
  the choice stays open in the tab and the page says why. Signing out drops it. The storage of the device keeps the last
  choice for the pages before the sign-in only.
- The control stands at the head of the side navigation, which is the header of this app, in the profile, and on every page
  before the sign-in. A change loads no page again, so the address, the forms and the rights stay.
- What is written for a person uses the language of the receiver. It is read for each message, in the tenant session of the
  organization. The language of the person who caused the message is not looked at.
- PDF, export and import errors take an optional `language`. The client sends the one that the page shows. Every other
  value than the five is refused, and the server uses a language only to look up a text or a fixed sorting rule.
- Names are sorted with the ICU rules of the language of the reader. Codes, fields, addresses and stored values are the same
  in every language.
- `web/test/catalogues.ts` holds the checks of all texts, those of the server as well: keys, placeholders, plural forms,
  and texts of another language. Pictures with words live in `web/src/pictures`, as a drawing without words or with one
  variant for each language. There is no such picture yet. The part `web` of `tools/verify.sh` runs the checks.

Implemented in `cd54dbe` (server), `894afe1` (join page) and the commits after them on the same branch.

## Alternatives Considered

### Alternative 1: The language in the address, such as `/de/work-orders`
- **Pros**: A link shows the same language to everybody, and search engines see each language.
- **Cons**: A change of the language changes the address. Shared links bring people the language of somebody else, and
  labels, mails and old links (ADR-0028) would need a language too.
- **Why not**: The address has to stay, and the pages stand behind a sign-in.

### Alternative 2: The language only in the browser, sent with each request
- **Pros**: No saved value and no new endpoint.
- **Cons**: A mail or a notification is written while no browser is open. A second device would start again.
- **Why not**: Whoever receives something must get their own language.

### Alternative 3: A package that recognizes the language of a text
- **Pros**: It would judge short texts better.
- **Cons**: A new dependency, and false alarms for names and short labels.
- **Why not**: Typical words, the letters of Turkish and copied sentences find most mixed-up sentences.

## Consequences

### Positive
- The same person reads the same language on pages, in mails, in files and in errors.
- A missing or mixed-up text breaks the check, with its language, key and reason.

### Negative
- A member without a saved choice may now see the language of the browser instead of that of the organization.
- A mail knows no browser. Without a saved choice it comes in the language of the organization.
- The lists load again after a change of the language, because their order may change.

### Risks
- The check of the language cannot judge a label of a few words. A person has to read those.
- Nobody whose first language it is has read the German, French and Spanish texts yet.
