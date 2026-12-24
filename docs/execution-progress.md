# Execution progress

| Card | Status | Starting revision |
| --- | --- | --- |
| F0 | In progress | UNBORN |

## F0

- Workspace moved to `/Users/lektuel/claude/ProteoFM` on Tugay's instruction (2026-12-24).
- Tools found: .NET SDK `10.0.404`, Node.js `26.9.0`, npm `11.19.1`, Git `2.55.0`,
  Docker `29.5.2`, Compose `5.6.0`.
- Tasks 1 to 3 are done: scaffold, first schema with forced row-level security, and the migrator
  commands `migrate`, `create-tenant` and `end-sessions`. `tools/verify.sh` passes.
- Four isolation tests fail when the tenant policy is replaced by `USING (true)`.
- New migrations go through `tools/add-migration.sh`.
- Task 4 is done: local sign-in, server-side sessions, organization switch and the 19 x 5 role matrix.
  Eight tests fail when six protections are removed in a copy.
- A security review found that a shared organization could reach another person's account row. Accounts
  are now visible only to their owner; organizations read `identity.member_profiles`.
- Password reset, e-mail confirmation and MFA wait for the outbox and SMTP (Task 5).
- Task 5 core is done: profile write with version check, audit, idempotency keys, outbox with leases,
  retries and dead letters, and the worker process. `dead-letters` and `retry-dead-letters` are migrator
  commands. Twelve tests fail when ten protections are removed in a copy.
- A security review found three problems, now fixed with tests: an organization switch extended the ten hour
  limit, parallel switches of one session started several, and the sign-in limit saw only the gateway address.
  The deployment must set `Gateway:Network`.
- Open for later tasks: metrics for outbox age and failures, and removal of old idempotency records.
- Task 5b is done: the worker sends mail over SMTP in five languages; password reset, e-mail confirmation,
  password change, authenticator codes and recovery codes. Tokens of mailed links are created while sending and
  never stored. Authenticator keys and recovery codes are encrypted. Eleven tests fail when nine protections
  are removed in a copy. The tests use a real Mailpit server.
- Not tested: the expiry of a mailed link after one hour (Identity reads the system clock), and SMTP with TLS
  and credentials against a real provider.
- The API and the worker must share `DataProtection:KeysPath`. Its keys are not encrypted at rest, so the
  deployment must protect that directory. Mail needs `Mail:Host`, `Mail:From` and `Mail:PublicUrl`.
- `Otp.NET` is a test-only dependency: it plays the authenticator app, so the tests do not share code with
  the product. MailKit and `Otp.NET` need their ADR rows in Task 9.
- A security review of Task 5b found three problems, now fixed with tests: a blank recovery code caused a server
  error, a password reset cleared the lock of the second factor, and an organization switch could outlive a
  password change made at the same moment. A switch is now one transaction that locks the account.
- Task 6a, OpenID Connect: organization administrators create, test, enable, edit and disable providers without
  a restart, route verified domains to them, and approve or reject the identities that ask for access. Members
  can link and unlink their own identity. `tools/verify.sh` passes with 127 integration tests.
- Fifteen protections were removed in throwaway copies, and a test failed for each of them. One part has no test
  of its own: the provider name in the protected state, because the correlation cookie refuses such a callback too.
- An automated security review of the commit found three real problems. Each got a failing test first and is fixed:
  - Unlinking an identity could miss a session that started at the same moment, or one that started through another
    provider entry for the same issuer. The identity row is now locked at sign-in, and unlinking ends every
    federated session of the person in the organization.
  - A session from one organization's provider could see the person's other organizations and change the profile that
    they share. It now sees its own organization only, and changing a shared profile needs a local sign-in.
  - A member did not hear about a link that an administrator approved. The member now gets a mail.
- Not tested: a live Entra ID or other real OpenID Connect provider. The tests use an issuer of their own.
- The deployment must list every provider host in `Federation:ApprovedHosts`; an empty list allows none. The
  operator confirms a domain with the migrator command `verify-domain --slug <slug> --domain <domain>`.
- The callback, challenge and back-channel logout endpoints have no rate limit of their own. Task 8 must limit
  them at the gateway.
- `Microsoft.Bcl.Cryptography` is pinned to 10.0.16, because the OpenID Connect package brings 10.0.2, which has
  CVE-2026-128145.
- `tools/dashboard.sh` shows the progress from `artifacts/dashboard/status.json`, which is kept by hand.
- Task 6b, sign-in with LDAP: LDAPS and StartTLS, a private certificate authority from
  `Federation:TrustedCertificatesPath`, a read-only search account, failover only before a person's password is
  sent, a mapping preview in the provider test, and linking of the own directory account.
- 27 LDAP tests run against three OpenLDAP servers. The LDAP client of macOS cannot use a private certificate
  authority, so `tools/test.sh integration` runs them in a Linux container there. `tools/test.sh ldap` runs only
  these.
- `tools/verify.sh` passed: 4 architecture, 26 unit, 132 other integration and 27 LDAP tests.
- The review of the own change found two problems, fixed with a failing test first: other spellings of a login
  (such as wide letters) got their own attempt limit, and a malformed search account was reported as `tls_failed`.
- Twelve LDAP protections were removed one by one in a throwaway copy. Nine were caught at once. Three (StartTLS,
  asking for the secret again after a new target, linking across organizations) had no test, got one, and are
  caught now.
- Not tested: a live Active Directory, so `ObjectGuid` as the subject attribute has never run. Refusing LDAP
  referrals and the rule that no second server gets a password also have no test of their own.
- The attempt limit of a directory login counts per API instance. Five sign-ins of one person within five minutes
  use it up, correct ones included.
- Still open from section 05: nothing protects the last local emergency administrator from removal yet. No
  endpoint removes members or changes roles so far; the one that does must add the protection.
- An automated security review of `cc7b454` found three real problems. Each got a failing test first:
  - The LDAP library ends a password at the first zero character. `"\0"` became an empty password, which a directory
    like Active Directory answers with success, so a known login was enough to sign in. Such passwords are refused now.
  - A directory password signed in without the second factor of the ProteoFM account. It is asked for now. OpenID
    Connect sign-in does not ask, because the provider is responsible for its own second factor.
  - `Federation:ApprovedHosts` was checked only when settings were saved. It is checked before every connection now.
- After these fixes `tools/verify.sh` passed: 4 architecture, 26 unit, 133 other integration and 33 LDAP tests.
- The next automated security review found one more real problem. The second factor was checked in one transaction and
  the session started in another, so an identity that changed its owner between the two got a session without the
  second factor. Both now happen in one transaction with the identity row locked, and a changed owner ends the attempt.
  The new test failed before the fix. After it: 34 LDAP, 133 other integration, 26 unit and 4 architecture tests passed.

Task 7, web shell:

- `web/` holds the React client on Astryx 0.7.28: sign-in, organization choice, profile, account security, identity
  provider administration, and the development-only pages `/trial/table` and `/trial/form`. Five locales.
- `tools/api-types.sh` generates `web/src/api/schema.d.ts` from the API. `ApiContractTests` guards the contract.
- `tools/build.sh` refuses a production build that contains the trial pages.
- Found by the tests and fixed: correcting one field of a refused form moved the focus to the next wrong field; public
  pages had no real `h1` and painted no background in dark mode; the table announced its first row as row 0.
- The first complete gate failed in two places. The browser test helper passed an `any` to a typed parameter, which the
  quick check had missed because it did not lint `e2e/`. One Vitest test did not find its text while the container
  tests ran beside it, so `tools/verify.sh` now runs the page tests after the other checks. Processor load is the
  likely cause, not a proven one.
- After that `tools/verify.sh` passed: 4 architecture, 26 unit, 134 other integration, 34 LDAP and 80 Vitest tests, and
  52 Playwright tests in Chromium and WebKit with axe, 360 px and 200% text.
- Not tested: the web client against the real API over HTTPS. The browser tests use a fake server. That follows in
  Tasks 8 and 10. There was no independent review.
- npm reports that eslint 9 is no longer supported. The specification pins it, so it stays.

Task 8, deployment:

- `deploy/compose.yaml` runs the gateway, API, worker, migrator, PostgreSQL, SeaweedFS and, for development, Mailpit.
  `tools/server.sh` writes the settings, generates the secrets outside Git, checks for used ports and containers, and
  starts, stops and restarts everything.
- `tools/test-deployment.sh` proves it on empty volumes in a separate installation: cold start, two and more
  organizations, repeated `create-tenant`, a browser journey over HTTPS with a mailed password reset, a restart with
  the data kept, a database outage with recovery, rate limits, and logs without private data.
- Found by these tests and fixed: the health checks answered 500 over plain HTTP; request logs held sign-in codes; the
  sample sender address had a display name, which the mail sender refused, so no mail left; the redirect to HTTPS lost
  the port; the content security policy blocked the styles of Astryx.
- The policy allows inline styles for that reason, because Astryx cannot give its style elements a nonce. Scripts stay
  limited to files of the site.
- `tools/verify.sh` passed with the deployment test included: 4 architecture, 26 unit, 139 other integration, 34 LDAP
  and 80 Vitest tests, 52 Playwright tests, and 58 deployment checks.
- Not tested: a public certificate, a real mail server with TLS, the hidden password prompt, and Linux as the host.
  There was no independent review.
- Next: Task 9, CI, documents and the brand draft.
