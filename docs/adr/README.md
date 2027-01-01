# Architecture Decision Records

Each record keeps its number. A changed decision gets a new record, and the old one is marked as superseded.

| ADR | Title | Status | Date |
| --- | --- | --- | --- |
| [0001](0001-identity-inside-the-application.md) | Several identity providers inside the application | accepted | 2026-12-24 |
| [0002](0002-modular-monolith.md) | One modular application in three processes | accepted | 2026-12-24 |
| [0003](0003-postgresql-row-level-security.md) | PostgreSQL with row-level security for every organization | accepted | 2026-12-24 |
| [0004](0004-sessions-in-the-database.md) | Sessions in the database, a random key in the cookie | accepted | 2026-12-24 |
| [0005](0005-outbox-in-postgresql.md) | Events through an outbox table in PostgreSQL | accepted | 2026-12-24 |
| [0006](0006-caddy-gateway.md) | Caddy as the only entrance | accepted | 2026-12-25 |
| [0007](0007-web-client.md) | React with Astryx for the web client | accepted | 2026-12-24 |
| [0008](0008-seaweedfs-object-store.md) | SeaweedFS for files | accepted | 2026-12-25 |
| [0009](0009-mail-from-the-worker.md) | Mail over SMTP from the worker | accepted | 2026-12-24 |
| [0010](0010-test-stack.md) | Tests against real servers | accepted | 2026-12-24 |
| [0011](0011-five-languages.md) | Five languages from the start | accepted | 2026-12-24 |
| [0012](0012-api-contract.md) | One API contract with stable codes | accepted | 2026-12-24 |
| [0013](0013-measurements-in-logs.md) | Measurements as log lines | accepted | 2026-12-25 |
| [0014](0014-brand-ownership.md) | One manifest owns the brand | accepted | 2026-12-25 |
| [0015](0015-object-storage-client.md) | Files in an S3 store, sent through the API | accepted | 2026-12-25 |
| [0016](0016-images-with-skiasharp.md) | Images are decoded and encoded again with SkiaSharp | accepted | 2026-12-25 |
| [0017](0017-qr-codes-for-labels.md) | QR codes with QRCoder and qr-scanner, and labels that give no right | accepted | 2026-12-25 |
| [0018](0018-one-record-for-requests-and-work.md) | One record for requests and work, with one count per organization and year | accepted | 2026-12-25 |
| [0019](0019-versions-and-periods-for-service-targets.md) | Service targets as published versions, with one period per run of the clock | accepted | 2026-12-25 |
| [0020](0020-escalation-levels-copied-into-the-period.md) | Escalation levels copied into the period, and one stored moment for the next one | accepted | 2026-12-25 |
| [0021](0021-notifications-without-text.md) | Notifications store no text and check the right each time | accepted | 2026-12-25 |
| [0022](0022-a-rule-belongs-to-its-source-work.md) | A recurrence belongs to its source work, and the worker makes one piece at a time | accepted | 2026-12-25 |
| [0023](0023-pdf-with-skiasharp.md) | PDF files drawn with SkiaSharp and bundled Noto Sans | accepted | 2026-12-25 |
| [0024](0024-export-files-written-without-a-package.md) | Export files written without a package | accepted | 2026-12-26 |
| [0025](0025-each-organization-clears-its-own-personal-data.md) | Each organization clears its own personal data, and only the person closes the account | accepted | 2026-12-26 |
| [0026](0026-csv-import-with-a-stored-preview.md) | CSV import with a stored preview, all rows or none, and only new records | accepted | 2026-12-26 |
| [0027](0027-file-scanning-and-quarantine.md) | Files stay closed until a scanner has passed them | accepted | 2026-12-26 |
| [0028](0028-english-contract-and-old-links.md) | English technical contract, and old links that keep working | accepted | 2026-12-26 |
| [0029](0029-registration-opens-an-organization-once.md) | A person with a confirmed address opens an organization once, and only where the operator allows it | accepted | 2026-12-26 |
| [0030](0030-encrypted-keys-and-checks-before-the-start.md) | Encrypted keys, and checks before the start | accepted | 2026-12-26 |
| [0031](0031-images-in-a-container-of-their-own.md) | Images are decoded in a container of their own | accepted | 2026-12-26 |
| [0032](0032-one-language-for-each-person.md) | One language for each person, chosen in one order everywhere | accepted | 2026-12-26 |
| [0033](0033-encrypted-signed-backups-and-an-isolated-restore.md) | Encrypted, signed backups and an isolated restore | accepted | 2026-12-26 |
| [0034](0034-phone-numbers-and-text-messages.md) | A phone number is confirmed by a code, and an invitation by phone still ends at an email address | accepted | 2026-12-26 |
| [0035](0035-a-maintenance-plan-names-each-period-by-its-day.md) | A maintenance plan names each period by its day, and a record makes its work once | accepted | 2026-12-26 |
| [0036](0036-versioned-procedures-with-rules-of-their-own.md) | Versioned procedures with rules of their own | accepted | 2026-12-26 |
| [0037](0037-request-catalog-on-categories-and-the-field-engine.md) | The request catalog sits on the categories and on the field engine | accepted | 2026-12-26 |
| [0038](0038-work-keeps-the-procedure-version-it-was-bound-to.md) | Work keeps the procedure version it was bound to | accepted | 2026-12-26 |
| [0039](0039-a-trial-is-a-period-and-samples-carry-a-mark.md) | A trial is a period of an organization, and sample records carry a mark | accepted | 2026-12-26 |
| [0040](0040-files-of-a-procedure-are-shared-and-kept-by-its-versions.md) | The files of a procedure are shared by its copies and kept by its versions | accepted | 2026-12-26 |
| [0041](0041-ready-forms-ship-with-the-application.md) | Ready forms ship with the application, and a copy goes its own way | accepted | 2026-12-26 |
| [0042](0042-inspections-keep-their-answers-as-revisions.md) | Inspections keep every answer as a revision, and the server alone decides what is complete | accepted | 2026-12-26 |
| [0043](0043-routing-rules-and-approval-steps-before-the-present-approval.md) | A published rule proposes the target, and named approvers decide before the present approval | accepted | 2026-12-26 |
| [0044](0044-rounds-are-made-from-a-program-and-keep-their-own-history.md) | Rounds are made from a program, and what they produced is their history | accepted | 2026-12-26 |
| [0045](0045-findings-are-owned-corrected-and-verified-by-a-second-person.md) | A finding has an owner, one corrective work and a second person who verifies it | accepted | 2026-12-26 |
| [0046](0046-check-field-rules-on-the-server.md) | Check field rules on the server | accepted | 2026-12-26 |
| [0047](0047-prints-show-pictures-as-pixels-from-the-image-service.md) | Prints show pictures as pixels from the image service | accepted | 2026-12-26 |
| [0048](0048-each-approval-leaves-a-record-that-the-worker-prints.md) | Each approval leaves a record, and the worker prints it | accepted | 2026-12-26 |
| [0049](0049-a-guest-follows-a-request-with-a-random-key.md) | A guest sends a request through an opened link and follows it with a random key | accepted | 2026-12-26 |
| [0050](0050-meters-make-work-once-for-each-crossing.md) | A meter makes work once for each crossing, and a period of use follows from the finished work | accepted | 2026-12-26 |
| [0051](0051-a-downtime-counts-once-and-only-inside-its-range.md) | A downtime counts once, and only inside its range | accepted | 2026-12-26 |
| [0052](0052-bookings-lie-in-shifts-and-the-assistant-follows-fixed-rules.md) | Bookings lie in shifts, and the assistant follows fixed rules | accepted | 2026-12-26 |
| [0053](0053-cleaning-rounds-stand-on-the-rounds-of-inspections.md) | Cleaning rounds stand on the rounds of inspections | accepted | 2026-12-26 |
| [0054](0054-work-type-limits-labels-and-counts.md) | Limits by work type, the labels of work and how groups are counted | accepted | 2026-12-26 |
| [0055](0055-controls-certificates-calibrations-and-the-last-control.md) | A control runs beside maintenance, and only a new control changes a failed one | accepted | 2026-12-26 |
| [0056](0056-a-visit-stands-beside-the-work-and-keeps-one-position-per-action.md) | A visit stands beside the work and keeps one position per action | accepted | 2026-12-27 |
| [0057](0057-a-measurement-is-a-gauge-with-limits-and-one-open-alarm.md) | A measurement is a gauge with limits and at most one open alarm | accepted | 2026-12-27 |
| [0058](0058-a-measurement-outside-its-limits-becomes-a-finding.md) | A measurement outside its limits becomes a finding | accepted | 2026-12-27 |
| [0059](0059-ledger-of-stock.md) | Ledger of stock | accepted | 2026-12-27 |
| [0060](0060-a-result-shows-three-values-and-a-held-batch-waits-for-a-decision.md) | A result shows three separate values, and a held batch waits for a decision of its own | accepted | 2026-12-27 |
| [0061](0061-zones-and-valid-qualifications-limit-candidates-and-leave-moves-no-work.md) | Zones and valid qualifications limit the candidates, and leave moves no work | accepted | 2026-12-27 |
| [0062](0062-messages-are-numbered-and-the-live-way-carries-only-signals.md) | Messages are numbered, and the live way carries only signals | accepted | 2026-12-27 |
| [0063](0063-people-of-a-vendor-are-members-with-a-limit.md) | People of a vendor are members with a limit | accepted | 2026-12-27 |
| [0064](0064-one-count-for-the-operation-board-and-requests-that-change-nothing.md) | One count for the operation board, and requests for support that change nothing | accepted | 2026-12-27 |
| [0065](0065-own-roles-names-of-states-and-rules-with-versions.md) | Own roles, names of states, and rules with versions | accepted | 2026-12-27 |
| [0066](0066-physical-security-with-a-permission-of-its-own.md) | Physical security with a permission of its own | accepted | 2026-12-27 |
| [0067](0067-versions-of-an-order-and-one-booking.md) | Versions of an order and one booking for each receipt | accepted | 2026-12-27 |
| [0068](0068-cost-is-counted-once-and-an-asset-moves-by-two-yes.md) | Cost is counted once and an asset moves when both sites accept | accepted | 2026-12-27 |
| [0069](0069-dangerous-work-begins-only-under-a-started-permit.md) | Dangerous work begins only under a started permit | accepted | 2026-12-27 |
| [0070](0070-translations-are-a-cache-beside-the-source.md) | Translations are a cache beside the source, and critical texts need a person | accepted | 2026-12-27 |
| [0071](0071-environment-limits-belong-to-the-organization.md) | The limits of the environment belong to the organization, and a missing value is never within | accepted | 2026-12-27 |
| [0072](0072-work-knows-its-material-before-it-starts.md) | Work knows its material before it starts, and a serial number is in use once | accepted | 2026-12-30 |
| [0073](0073-a-planned-report-sends-a-link-and-keeps-no-file.md) | A planned report sends a link and keeps no file, and a dashboard keeps questions | accepted | 2026-12-30 |
| [0074](0074-live-positions-only-by-the-person-and-only-in-the-shift.md) | A person shares the own position, only during a shift and only under a decision of the organization | accepted | 2026-12-30 |
| [0075](0075-a-budget-counts-each-expense-once.md) | A budget counts each expense once, and stock has one source | accepted | 2026-12-31 |
| [0076](0076-outside-systems-write-into-an-inbox.md) | Outside systems write into an inbox, and nothing uncertain is applied by itself | accepted | 2026-12-31 |
| [0077](0077-an-operation-view-counts-the-works-that-it-can-list.md) | An operation view is a saved view of the reports, and its counts are the works that it can list | accepted | 2026-12-31 |
| [0078](0078-a-view-says-which-steps-its-reader-may-take.md) | A view from which a manager steps in says what this reader may do, and the work itself decides | accepted | 2026-12-31 |
| [0079](0079-one-channel-counts-and-a-gap-is-not-zero.md) | One channel of a meter counts, and a gap in its values is never a use of zero | accepted | 2026-12-31 |
| [0080](0080-suggestions-that-a-person-decides.md) | Suggestions that a person decides | accepted | 2026-12-31 |
| [0081](0081-costs-leave-line-by-line-and-people-come-in-as-days.md) | Costs leave line by line, and an outside system for people only takes time away | accepted | 2026-12-31 |
| [0082](0082-what-the-product-leaves-out-stays-out-by-test.md) | What the product leaves out has no menu, no data and no call, and tests keep it so | accepted | 2026-12-31 |
| [0083](0083-only-a-confirmed-alarm-opens-a-downtime.md) | Only a code that a planner confirmed opens a downtime, and its end approves no work | accepted | 2026-12-31 |
| [0084](0084-explained-risks-and-a-person-decides.md) | A risk is explained by its factors, and only a person changes an interval | accepted | 2026-12-31 |
| [0085](0085-the-server-states-facts-and-a-model-only-guesses.md) | The server states facts and a model only guesses at causes | accepted | 2026-12-31 |
| [0086](0086-steps-from-the-manual-of-exactly-the-model.md) | Steps come only from the manual of exactly the model, and a person copies them | accepted | 2026-12-31 |
| [0087](0087-a-pilot-is-measured-on-a-later-part-of-the-history.md) | A sensor belongs to a machine for a time, and a pilot is measured on a later part of the history | accepted | 2026-12-31 |
