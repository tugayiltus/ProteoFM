# ADR-0010: Tests against real servers

**Date**: 2026-12-24
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Isolation, leases and sign-in depend on the behaviour of PostgreSQL, LDAP and browsers. Imitations of them pass tests that the real ones fail.

## Decision

xUnit 3 with Testcontainers starts PostgreSQL and LDAP servers. ArchUnitNET checks references. Vitest tests the client, and Playwright with axe tests pages in Chromium and WebKit. `Otp.NET` creates second-factor codes in tests only. `tools/test-deployment.sh` tests the installed containers. `tools/verify.sh` runs everything, and the workflow in `.github/workflows/verify.yml` calls the same script.

Implemented in `ec8e017` and later commits.

## Alternatives Considered

### Alternative 1: In-memory database
- **Pros**: Fast, no Docker
- **Cons**: No policies, no locks, other SQL
- **Why not**: It cannot show the errors that matter here

### Alternative 2: Cypress
- **Pros**: Good tools for the author
- **Cons**: No real WebKit
- **Why not**: Phones of Apple use WebKit

## Consequences

### Positive
- The same command decides on every machine.

### Negative
- Docker is needed, and a complete run takes about five minutes.

### Risks
- Tests that depend on time can fail by chance. Time comes from a clock that tests control.

## Verification

- The complete run passes locally. The workflow has not run on GitHub yet, because nothing is published.

## Amendment 2026-12-26

On GitHub each part of `tools/verify.sh` runs on its own machine. The integration tests alone took 46 minutes there, so four
machines share them as `integration-1` to `integration-4`. `tools/test-parts.mjs` reads the classes from the built assembly and
gives each class to the part with the fewest tests of the same collection. No list is kept by hand. The part `code` fails when a
class is not in exactly one part, when a part is empty, or when the workflow starts other parts. Each part also fails when it
runs fewer tests than the assembly holds for it. Every machine has its own database, and how the tests share it stays the same.
Without a part, `tools/verify.sh` still runs everything on one machine.

## Amendment 2026-12-26: operation screens

Limits by work type (ADR-0054) are tested against the real database, with one test that reads the same work through every
reader before and after the limit. The board and the week strip have component tests for the keyboard and for texts next to
colours, and one browser test for a move.

## Amendment 2026-12-27

Six machines share the integration tests, as `integration-1` to `integration-6`. With the cards of phase F2 a part of four took
up to 60 minutes, which is the limit of a job, and two runs were cancelled there without a failed test. The rules of the
amendment before stay the same.

A second change on the same day makes it eight machines, `integration-1` to `integration-8`: with the parts and stores
(ADR-0059) a part of six took up to 53 minutes.

A third change makes it twelve machines, `integration-1` to `integration-12`. On a slow machine one part of eight took 58 minutes
and another was cancelled at 60 without a failed test, and the cards that follow bring more tests.

## Amendment 2026-12-27: own roles and rules

Own roles, names of states and rules (ADR-0065) are tested against the real database. One test delivers the same event twice and
counts one run, also with the unique key alone. One test publishes two rules of which the first would start itself and
the second, and sees one step. Another counts work, events, runs and messages before and after a trial. The pages have component
tests for the forms, and browser tests at 320 px for each part.

## Amendment 2026-12-30

The browser tests run on two machines, `pages-1` and `pages-2`, and the component tests on a third, `web`. Together on one
machine they took 45 to 60 minutes, and one run was cancelled at the limit without a failed test. Playwright makes the two
parts itself (`--shard`). `tools/test-parts.mjs check` fails when the workflow leaves out one of them or its browsers.

## Amendment 2026-12-31

Eighteen machines share the integration tests, as `integration-1` to `integration-18`. With the cards of phase F3 five parts of
twelve were cancelled at 60 minutes and three more took over 50. The rules for the parts stay the same.

Four machines share the browser tests, `pages-1` to `pages-4`, and each runs two browsers at a time instead of four. On a slow
machine a test of WebKit took 32 seconds, which is over its limit of 30, and 38 tests took over 20. In the run before, the same
test took 17 seconds. The limit stays as it is.

## Amendment 2027-01-01: twenty-four parts

Twenty-four machines share the integration tests, as `integration-1` to `integration-24`. In a run with all cards of phase F4
one of eighteen parts reached the limit of 90 minutes, and three others took about 80. The limit and the tests stay.
