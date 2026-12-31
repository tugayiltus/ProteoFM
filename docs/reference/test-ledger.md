# Test ledger

Which test proves which feature. A card gets its rows when it is built; until then only its acceptance ids stand here,
so that nothing gets lost. `Passed` means that `tools/verify.sh` was green with these tests.

The acceptance sentences of F0 and F1 were compared with the bodies of their tests on 2026-12-26. The green
run is `51912255861` of the workflow `verify`, on commit `1286297`, which has the same files as `971cd96` on `main`.

Acceptance ids: `-T` is the main scenario of a card, `-E` its end-to-end run, `A`, `E` and `U` are single requirements
that the card covers.

## F0, foundation

| Requirement | Tests | State |
| --- | --- | --- |
| Modules do not depend on each other in a wrong direction | `DependencyTests` | Passed |
| One organization never sees another, in queries and in the database itself | `TenantIsolationTests`, `AccountIsolationTests` | Passed |
| First administrator without an outside service | `BootstrapTests`, `tools/test-deployment.sh` | Passed |
| Password sign-in, lockout, second factor | `LocalSignInTests`, `AccountSecurityTests` | Passed |
| Sessions: limits, refresh of rights, end | `SessionTests`, `EndSessionsTests` | Passed |
| Several OpenID Connect providers at the same time | `OidcSignInTests` | Passed with a test provider. No live provider was used. |
| Several LDAP directories at the same time | `LdapSignInTests` | Passed with OpenLDAP. No Active Directory was used. |
| Administration of providers | `ProviderAdministrationTests`, `authentication.test.tsx` | Passed |
| Password and confirmation mails in five languages | `AccountMailTests`, `AccountMailTextsTests`, `mailPages.test.tsx` | Passed with a test mail server |
| Profile, version check, audit, repeated requests | `ProfileTests`, `profile.test.tsx` | Passed |
| Outbox: delivery, repeats, two workers, dead letters | `OutboxTests` | Passed |
| Health, measurements, logs without private data | `HealthTests`, `LogTests`, `tools/test-deployment.sh` | Passed |
| Contract of the API and the client agree | `ApiContractTests`, `client.test.ts` | Passed |
| Data dictionary, permission matrix and error list are current | `ReferenceTests` | Passed |
| Rights of the five roles | `AccessRulesTests` | Passed |
| Five languages complete | `i18n.test.ts`, `screens.spec.ts` | Passed. No native speaker has read the texts. |
| Client shell, keyboard, focus | `shell.test.tsx`, `flows.spec.ts` | Passed |
| Accessible in light and dark, 360 px, 200% text | `screens.spec.ts` | Passed in Chromium and WebKit. No screen reader was used. |
| Brand name from one manifest | `brand.test.ts` | Passed |
| Clean installation, restart, outage and recovery, limits | `tools/test-deployment.sh`, `journey.spec.ts`, `restart.spec.ts`, `leave.spec.ts` | Passed on macOS with Colima |
| F0-T: clean installation twice on empty databases | `tools/test-clean-install.sh`, on GitHub the part `clean-install` | Passed on macOS, 2026-12-25, commit `679c8bf`. On GitHub not run yet |

## K1, identity and master data

| Requirement | Tests | State |
| --- | --- | --- |
| Rights with a scope: a facility administrator stays in the own sites | `AssetScopeTests`, `MemberTests`, `OrganizationAccessTests` | Passed |
| Members, roles, departments, teams with a leader | `MemberTests`, `DepartmentTests`, `TeamTests`, `members.spec.ts`, `teams.spec.ts` | Passed |
| Invitations, joining by link and QR code with approval | `InvitationTests`, `JoinTests`, `invitations.spec.ts`, `join.spec.ts` | Passed with a test mail server |
| Tree of sites, buildings, floors and rooms | `LocationTests`, `locations.spec.ts` | Passed |
| Categories with attributes, assets, copy, parts, history | `CategoryTests`, `AssetTests`, `categories.spec.ts`, `assets.spec.ts` | Passed |
| U07: warranty dates and documents of an asset, photos, logo | `AssetTests`, `FileTests`, `files.spec.ts` | Passed |
| U06: label as SVG, scanning, typing the code | `LabelTests`, `labels.test.tsx`, `labels.spec.ts` | Passed with a drawn picture as the camera. No printed label and no phone was used. |
| K1-T: an earlier organization never shows after a switch | `k1.spec.ts`, `SessionTests`, `TenantIsolationTests` | Passed |
| K1-T: a revoked label is refused | `LabelTests`, `labels.test.tsx` | Passed |
| K1-T: a cycle is refused | `LocationTests`, `DepartmentTests`, `AssetTests` | Passed |
| K1-T: reversed dates are refused | `AssetTests`, `assets.test.tsx` | Passed |
| K1-T: the last administrator stays | `MemberTests`, `members.test.tsx` | Passed |
| K1-T: another category deletes no data | `AssetTests`, `assets.test.tsx` | Passed |
| F1-25: forbidden, missing and offline, with a way back | `problems.test.tsx` on every page that reads data | Passed |
| A warning before changes get lost | `unsaved.test.tsx`, `locations.test.tsx`, `assets.test.tsx` | Passed |

## K2, requests and work orders

| Requirement | Tests | State |
| --- | --- | --- |
| F1-07, SRC-L039: a request with place, asset, category and photos, and a label that fills it in | `RequestTests`, `requests.test.tsx`, `requests.spec.ts`, `work.spec.ts` | Passed |
| F1-08, SRC-L038: own requests with state, message and photos, and withdrawal before the decision | `RequestTests`, `requests.test.tsx` | Passed. Comments stay with the people who see the work; there is no comment that a requester may read. |
| F1-09: approvals with filters, similar records, internal note, rejection with a reason | `ApprovalTests`, `approvals.test.tsx`, `requests.spec.ts` | Passed |
| F1-10, SRC-L016, SRC-L017: entry, list and filters of work orders | `WorkOrderTests`, `workOrders.test.tsx`, `workOrders.spec.ts` | Passed. The other filters are in card M10, vendors follow with their own card. |
| F1-11, SRC-L029: assignment to a person, team or department, taking work from a queue, history | `AssignmentTests`, `WorkOrderTests`, `workOrders.test.tsx` | Passed |
| SRC-L015: work assigned to me, with my teams and departments, from my requests, entered by me | `WorkOrderTests`, `workOrders.test.tsx` | Passed |
| SRC-L019: the work types of the start, and own ones | `WorkCatalogTests` | Passed. The other types are in card M10. |
| SRC-L020: five priorities | `WorkOrderTests`, `WorkCatalogTests` | Passed |
| Templates that fill in new work | `TemplateTests`, `templates.test.tsx` | Passed |
| Assignment and cancellation of up to 50 records, with a result for each | `BulkTests`, `workOrders.test.tsx` | Passed |
| One number per organization and year, without a double | `WorkOrderNumbersTests` | Passed |
| K2-T: two approvals of one request keep one record | `ApprovalTests`, `work.spec.ts` | Passed |
| K2-T: internal notes and the work file never reach the portal | `RequestTests`, `ApprovalTests`, `work.spec.ts` | Passed |
| K2-T: an assignment to another site is refused | `ApprovalTests`, `BulkTests` | Passed |

## K3, field work, closing and SLA

| Requirement | Tests | State |
| --- | --- | --- |
| K3-T: of two technicians one takes the work | `AssignmentTests.OfTwoClaimsAtTheSameTimeOneWins` | Passed |
| K3-T: whoever did the work does not approve it | `ClosureTests.TheAssigneeDoesNotReviewTheirOwnWorkEvenAsAPlanner`, `ClosureTests.AFormerWorkerDoesNotReviewWhatSomebodyElseDelivered` | Passed |
| K3-T: returned work keeps the earlier evidence | `web/live/field.spec.ts`, `ClosureTests.ReturnedWorkKeepsWhatWasDeliveredAndStartsNoTimer`, `SubmissionTests.OnlyPhotosOfTheAssigneeInTheCurrentRoundCount` | Passed |
| K3-T: reopened work keeps the earlier service level | `SlaTests.ReopeningBeginsANewPeriodAndLeavesTheOldOneAsItIs`, `tools/test-deployment.sh` | Passed |
| U03: priority and escalation | `EscalationTests`, `SlaTests.ANewPriorityUsesThePolicyOfTheStartAndIsRecorded`, `NotificationTests.EachLevelOfAnEscalationTellsItsPeopleOnce` | Passed |
| U04: history with times | `CoreRegressionTests.WorkOnAnAssetThatIsDownKeepsItsRecordThroughReturnClosingAndReopening`, `ExecutionTests.TheTimerRunsFromStartToHoldAndAgainFromResume` | Passed |
| Only a reason that pauses stops the clock, and only working time counts | `SlaTests.OnlyAPausingReasonStopsTheClockAndOnlyWorkingTimeIsAdded` | Passed |
| Comments and mentions reach only people who see the work | `CommentTests.WhoeverSeesTheWorkReadsAndWritesComments`, `CommentTests.OnlyPeopleWhoSeeTheWorkCanBeMentioned`, `CommentTests.ACommentNeverReachesThePortal` | Passed |
| A reminder comes once, and a lost right hides a notification | `NotificationTests.AReminderComesOnceAtItsTime`, `NotificationTests.ALostRightHidesTextAndLink` | Passed |
| Work that repeats, with two workers | `RecurrenceTests.TwoWorkersMakeOnePieceOfWork`, `RecurrenceTests.APersonWaitsForTheWorkerThatHoldsTheRule` | Passed. The rules of this part were not broken one by one to see a test fail. |
| The PDF of work, and who gets it by mail | `PdfTests` | Passed. The PDF shows emoji, Arabic and Chinese characters as boxes. |

## K4, dashboard and reports

| Requirement | Tests | State |
| --- | --- | --- |
| K4-T: around midnight in the time of the site, the card, the list, the report and the file hold the same records | `DashboardTests.ACardAndItsListShowTheSameWorkAroundMidnightOfTheSite`, `DashboardTests.ACardOfTodayAndItsListShowTheSameWork`, `ReportTests.TheCardTheListTheReportAndTheFileHoldTheSameRecords` | Passed |
| K4-T: a cell with a formula does not run | `ReportTests.ACsvIsSafeToOpen`, `ReportTests.AnXlsxHasTypedCellsAndNamesItsFilters`, `ExportFileTests` | Passed. No spreadsheet program was used. |
| A day of a clock change, and a day of its own for each site | `DashboardTests.ADayOfAClockChangeHasTwentyThreeHours`, `DashboardTests.EachSiteHasItsOwnDayInOneQuery` | Passed |
| A right that is taken away closes list, report and file at once | `ReportTests.ARightThatIsTakenAwayClosesEveryWayAtOnce`, `ActivityTests.ARightThatIsTakenAwayHidesTheActivityAtOnce` | Passed |
| The activity shows only records that the person may open | `ActivityTests` | Passed |

## B1, CSV import

| Requirement | Tests | State |
| --- | --- | --- |
| B1-T: the preview writes no domain data | `ImportTests.APreviewChangesNothingButThePreparation` | Passed |
| B1-T: one faulty row blocks the whole file | `ImportTests.OneFaultyRowBlocksEverything` | Passed |
| B1-T: the same file twice gives one result | `ImportApplyTests.ARepeatGetsTheFirstResult`, `ImportApplyTests.ConfirmationsAtTheSameTimeGiveOneResult` | Passed |
| B1-T: a changed right or parent needs another preview | `ImportApplyTests.WhoLosesTheRightAfterThePreviewCanNeitherApplyNorRead`, `ImportApplyTests.AChangedParentNeedsAnotherPreview`, `ImportApplyTests.AChangedCategoryNeedsAnotherPreview` | Passed |
| B1-T: a formula in the error report stays plain text | `ImportReportTests.AValueThatLooksLikeAFormulaStaysText` | Passed. No spreadsheet program was used. |
| An import neither sees nor touches another organization | `ImportTests.AnotherOrganizationIsNeitherSeenNorTouched` | Passed |

## D0, tests of the core behavior

Most points were held already. `Reused` names tests of the cards K1 to K4, `New` came with this card.

| Point of D0-T | Tests | State |
| --- | --- | --- |
| Two organizations with the same names, and one account in both | `CoreRegressionTests.TwoOrganizationsWithTheSameNamesAndOnePersonInBothNeverMix`, `TenantIsolationTests`, `k1.spec.ts` | Passed, new and reused |
| Two sites and two teams | `CoreScenario` as the data, `WorkOrderTests.APersonSeesAllWorkWhereTheyPlanAndOnlyTheirOwnElsewhere`, `DashboardTests.EachSiteHasItsOwnDayInOneQuery` | Passed, new and reused |
| One person with two different roles | `WorkOrderTests.APersonSeesAllWorkWhereTheyPlanAndOnlyTheirOwnElsewhere`, `ClosureTests.TheAssigneeDoesNotReviewTheirOwnWorkEvenAsAPlanner`, `CoreRegressionTests` | Passed, new and reused |
| An asset that is down: its work goes on, and its state stays | `CoreRegressionTests.WorkOnAnAssetThatIsDownKeepsItsRecordThroughReturnClosingAndReopening`, `DashboardTests.ThePageCountsCriticalAssetsThatDoNotRun` | Passed, new and reused |
| An asset that is not used any more | `RecurrenceTests.ARuleEndsWhenItsPlaceOrAssetIsOutOfUse`, `RequestTests.ARequestNeedsATargetThatFits` | Passed, reused |
| K1: revoked label, cycle, reversed dates, last administrator, another category | `LabelTests`, `LocationTests`, `AssetTests`, `MemberTests` | Passed, reused |
| K2: one record after two approvals, nothing internal in the portal, no other site | `ApprovalTests`, `RequestTests`, `BulkTests` | Passed, reused |
| K3: one of two technicians takes the work, nobody reviews their own work | `AssignmentTests.OfTwoClaimsAtTheSameTimeOneWins`, `ClosureTests` | Passed, reused |
| K4: card, list, report and file agree around midnight of the site, and no formula runs | `DashboardTests.ACardAndItsListShowTheSameWorkAroundMidnightOfTheSite`, `ReportTests.TheCardTheListTheReportAndTheFileHoldTheSameRecords`, `ReportTests.ACsvIsSafeToOpen` | Passed, reused |
| An old client sends what it always sent and understands the answers | `CoreRegressionTests.AnOldClientSendsWhatItAlwaysSentAndUnderstandsTheAnswers` | Passed, new |
| The contract loses no path, operation, field or value, and asks for nothing more | `ContractCompatibilityTests` with `tests/openapi-baseline.json`, `ApiContractTests` | Passed, new and reused |
| Mobile browser | `field.spec.ts`, also by touch only, `workPage.spec.ts` | Passed, new and reused. Chromium and WebKit act as a phone; no phone was used. |
| Two workers make one period once | `RecurrenceTests.TwoWorkersMakeOnePieceOfWork`, `RecurrenceTests.APersonWaitsForTheWorkerThatHoldsTheRule` | Passed, reused |
| Time counter | `ExecutionTests.TheTimerRunsFromStartToHoldAndAgainFromResume`, `ExecutionTests.OnePersonHasOneTimerAlsoWithTwoDevices`, `CoreRegressionTests` | Passed, new and reused |
| Closing and reopening, and no earlier record gets lost | `ClosureTests`, `SlaTests.ReopeningBeginsANewPeriodAndLeavesTheOldOneAsItIs`, `CoreRegressionTests.WorkOnAnAssetThatIsDownKeepsItsRecordThroughReturnClosingAndReopening`, `web/live/field.spec.ts` | Passed, new and reused |

## C1, rights and data integrity

| Requirement | Tests | State |
| --- | --- | --- |
| C1-T: a query without an organization gives nothing or is refused, for every table of the catalog | `IsolationCatalogTests`, `IsolationModelTests`, `TenantIsolationTests` | Passed |
| C1-T: every entity of an organization has a query filter, and every table a policy | `IsolationModelTests`, `IsolationCatalogTests` | Passed |
| C1-T: the worker finds due work of all organizations, and inside one organization sees only that one | `IsolationModelTests`, `IsolationCatalogTests` | Passed |
| C1-T: files, labels, joining and sign-in with two organizations and different roles | `CrossingRequestTests` | Passed |
| C1-T: the database refuses a relation to another organization or a wrong site | `CrossingRelationTests`, `IsolationCatalogTests` | Passed |
| C1-T: work orders, requests, service levels and escalations of another organization cannot be read, changed or named | `CrossingRequestTests` | Passed |
| C1-T: the migration for integrity can be taken back and run again | `UpgradeTests` | Passed. No test and no report covers old rows that do not fit together. |
| C2-T: content is given out only when the scanner has passed it, in every state and on every address | `FileAccessTests`, `FileScanTests`, `files.test.tsx`, `tools/test-deployment.sh` | Passed |
| C2-T: a scan that breaks off, a scanner that is away and an unknown answer leave the file closed and are repeated | `FileScanTests`, `tools/test-deployment.sh` | Passed |
| C2-T: content that the scanner cannot see into stays closed and is not called harmful | `FileScanTests`, `tools/test-deployment.sh` | Passed |
| C2-T: no file opens while the scanner passes samples that it has to stop | `FileScanTests`, `ScannerSettingsTests` | Passed |
| C2-T: files from before the upgrade are kept, stay closed and are checked step by step | `UpgradeTests`, `FileScanTests` | Passed |
| C2-T: a refused file is kept for the quarantine and then deleted, and its uploader is told | `FileScanTests`, `FileCleanupTests`, `NotificationMailTextsTests`, `notifications.test.tsx` | Passed |
| C2-T: a deletion survives a crash, and content in use is never deleted, also with two workers | `FileCleanupTests` | Passed |
| C2-T: an expired session and a withdrawn membership open no file | `FileAccessTests` | Passed |
| C2-T: uploaded images are decoded only in the image service | `ImageDecodingTests`, `DependencyTests` | Passed |
| C2-T: decoding images has a limit of time and of waiting | `ImageDecoderTests` | Passed |
| C2-T: a decoder that hangs, crashes or leaves something behind does not reach the next image | `ImageDecoderTests`, `tools/test-deployment.sh` | Passed |
| C2-T: the image service has no secret, no way out and no use of the API, and a decoder cannot read or end it | `ImageDecoderTests`, `PeerGuardTests`, `tools/test-deployment.sh` | Passed |
| C2-T: a wrong, slow or missing answer of the image service stores nothing and has a clear code | `ImageServiceTests`, `tools/test-deployment.sh` | Passed |
| C2-T: an image whose size can be read in two ways, or with something behind its end, is refused | `ImageHeaderTests`, `ImageServiceTests` | Passed |
| C2-T: one organization has one image in work, others keep their turn, and a full request decodes nothing | `ImageServiceTests` | Passed |
| C2-T: no image opens before its preview was scanned, also one from before the upgrade | `FileScanTests`, `UpgradeTests` | Passed |
| C2-T: groups and roles of a provider give no rights, and sign-in asks for no more than the name and the address | `OidcSignInTests` | Passed |
| C2-T: the shared keys are encrypted on the disk, earlier keys go on working, and another certificate stops the start | `KeyRingTests`, `tools/test-deployment.sh` | Passed |
| C2-T: an invitation does not depend on the shared keys, a reset link does | `AccountMailTests` | Passed |
| C2-T: the limits of a session are settings with a sensible range, and a provider can only shorten them | `SessionTests`, `OidcSignInTests` | Passed |
| C2-T: a forged address or server name changes neither the limits nor a mailed link | `LocalSignInTests`, `AccountMailTests`, `tools/test-deployment.sh` | Passed |
| C2-T: pages and answers of the API carry the security headers, and no page breaks the content policy | `tools/test-deployment.sh`, `web/live` | Passed |
| C2-T: no password, code, token, address, search text or file name reaches a log, also not in an error | `LogTests`, `AccountMailTests`, `tools/test-deployment.sh` | Passed |
| C2-T: each service reaches only what it calls, and the database and the file storage have no way out | `tools/test-deployment.sh` | Passed |
| C2-T: mail without a trusted encrypted connection is not sent and says why | `MailEncryptionTests` | Passed |
| C2-T: settings of the example stop the start and are named without their value | `InstallationCheckTests`, `MailEncryptionTests`, `tools/test-deployment.sh` | Passed |
| C3-T: a backup taken while people work is one set: nothing confirmed before it is lost, and no row names a missing file | `tools/test-recovery.sh` | Passed |
| C3-T: the copy in an empty installation has the same sign-in, label code, operation, file, report, waiting work and rights | `tools/test-recovery.sh` | Passed |
| C3-T: mail and identity traffic of the copy stay off until they are turned on, and waiting mail is neither lost nor sent twice | `tools/test-recovery.sh`, `OutboxTests`, `RestoredCopyTests`, `OutboundTests`, `PhoneTests.APausedInstallationSendsNoTextMessage` | Passed |
| C3-T: sessions and mailed one-time links of the original do not open the copy, and still work in the original | `tools/test-recovery.sh`, `RestoredCopyTests` | Passed |
| C3-T: a damaged, incomplete, changed, foreign or newer backup and a wrong key ring are refused, and the present installation stays as it is | `tools/test-recovery.sh` | Passed |
| C3-T: no known content is readable in the backup or in a log of a container | `tools/test-recovery.sh` | Passed |
| C3-T: downtime, lost writes, the search in Turkish and the times of 20,000 work orders are measured, and a missing index is noticed | `tools/test-recovery.sh`, `tools/recovery-traffic.py` | Passed |
| C3-T: a search finds words with and without a dot on the i | `WorkOrderTests`, `tools/test-recovery.sh` | Passed |
| G1-T: one manifest names every address, and routes, screens and all links of client and server agree with it | `routes.test.tsx` | Passed |
| G1-T: old addresses, labels, invitations and bookmarks lead to their page with values, query and the part behind the `#` | `routes.test.tsx`, `tools/test-deployment.sh` | Passed |
| G1-T: a Turkish technical name, a wrong style or a link to an old address fails the check | `tools/naming-scan.test.mjs`, `tools/lint.sh` | Passed |
| G1-T: a text that is fixed in a component fails the check | `lintRules.test.ts`, `tools/lint.sh` | Passed |
| G1-T: older clients of the API keep working | `ContractCompatibilityTests`, `ApiContractTests` | Passed |
| G2-T: the same person changes the language; address, form, fields and codes stay | `language.test.tsx`, `profile.test.tsx`, `LanguageTests.ANewChoiceIsKeptWithoutAVersionAndChangesNothingElse` | Passed |
| G2-T: the order of the choice, each step, in the client and on the server | `i18n.test.ts`, `language.test.tsx`, `LanguagesTests`, `LanguageTests.TheServerFollowsTheOrderOfTheChoice` | Passed |
| G2-T: two people at the same time get mail, notification, PDF, file and error in their own language | `LanguageTests` | Passed |
| G2-T: names are sorted by the rules of the language | `LanguageTests.NamesAreSortedTheWayTheLanguageDoesIt` | Passed |
| G2-T: a missing key, picture or plural form, another placeholder and a text of another language fail the check | `i18n.test.ts` | Passed. Calendar files come with card M1 and push messages with card N1, and get their language test there. |

## B2, registration and opening an organization

| Requirement | Tests | State |
| --- | --- | --- |
| B2-T: loading again, a repeat and two requests at once open one organization | `OnboardingTests.ARepeatAndTwoRequestsAtOnceOpenOneOrganization`, `onboarding.test.tsx`, `onboarding.spec.ts` | Passed |
| B2-T: the domain of an address gives no membership and no hint | `OnboardingTests.TheDomainOfAnAddressGivesNoMembershipAndNoHint` | Passed |
| B2-T: a failure leaves no organization, role, membership or site | `OnboardingTests.AFailureLeavesNothingBehindAndTheKeyStaysFree` | Passed |
| B2-T: the last administrator goes only after handing over | `HandoverTests.TheLastAdministratorGoesOnlyAfterHandingOver`, `PersonalDataTests.TheLastAdministratorStays` | Passed |
| Nothing is possible before the address is confirmed, and no answer tells whether it is known | `OnboardingTests`, `onboarding.test.tsx` | Passed |
| An account that exists needs its password and second factor | `OnboardingTests.ThePersonBehindAnExistingAccountProvesThePassword`, `ASecondFactorIsAskedForToo` | Passed |
| An invited person joins instead of opening | `OnboardingTests.AnInvitedPersonJoinsInsteadOfOpening`, `onboarding.test.tsx` | Passed |
| Limits for a person and for the mail of a new organization, also at the same time | `OnboardingTests.RequestsAtOnceDoNotPassTheLimitOfAPerson`, `ANewOrganizationSendsFewInvitationsInItsFirstDays`, `ProofsForAJoinLinkCountTooAndThePublicAnswerStaysTheSame` | Passed |
| On a shared browser the signed-in person counts, and signing in or out ends a registration | `OnboardingTests.OnASharedBrowserTheSignedInPersonCounts`, `ARegistrationEndsTheSessionOfAnotherPersonInTheBrowser`, `AnOldKeyOpensNothingAfterSigningInOrOut` | Passed |
| The tour follows the records, closes and comes back | `OnboardingTests.TheTourFollowsTheRecordsAndCanBeClosedAndOpened`, `onboarding.test.tsx` | Passed |
| Isolation and upgrade of the new tables | `OnboardingIsolationTests`, `IsolationCatalogTests`, `UpgradeTests.TheOnboardingMigrationKeepsPresentOrganizationsAndRunsAgain` | Passed |

## WB8, account and personal data requests

| Requirement | Tests | State |
| --- | --- | --- |
| WB8-T, A34-T: a person who leaves one organization keeps the membership in another | `PersonalDataTests.LeavingOneOrganizationKeepsTheMembershipInTheOther` | Passed |
| WB8-T: an administrator without the right cannot read a request of another organization | `PersonalDataTests.AnAdministratorCannotReachTheRequestOfAnotherOrganization` | Passed |
| WB8-T: creating a request deletes no data | `PersonalDataTests.CreatingARequestDeletesNothing` | Passed |
| A34-T: repeating the same request starts no second deletion | `PersonalDataTests.RepeatingARequestOrADecisionStartsNoSecondDeletion` | Passed |
| A34-T: the result and the pending fields are visible | `PersonalDataTests.ResultAndPendingFieldsAreVisible`, `personalData.test.tsx` | Passed |

## G3, phone verification and invitations

| Requirement | Tests | State |
| --- | --- | --- |
| G3-T: an old or used code is refused | `PhoneTests.AnOldOrUsedCodeIsRefused`, `PhoneTests.ACodeEndsAfterFiveWrongTries`, `PhoneTests.OneCodeCountsOnceAtTheSameTime`, `PhoneTests.TheCodeOfAGuestCountsOnceAtTheSameTime`, `PhoneTests.WrongTriesAtTheSameTimeAllCount`, `phone.test.tsx`, `join.test.tsx` | Passed |
| G3-T: two spellings of one number do not give two invitations | `PhoneTests.DifferentSpellingsGiveOneInvitationAlsoAtTheSameTime`, `PhoneNumbersTests.DifferentSpellingsAreOneNumber` | Passed |
| G3-T: a refused contact list does not break the invitation by email | `invitations.test.tsx`, `invitations.spec.ts`, `PhoneTests.WithoutAnAdapterOnlyThePhoneIsMissing` | Passed |
| G3-T: a withdrawn link gives no membership | `PhoneTests.AWithdrawnInvitationOrLinkGivesNoMembership` | Passed |
| G3-T: neither the code nor the whole number stands in a log | `LogTests.TypicalRequestsLeaveNothingPrivateInTheLog`, `PhoneTests.APersonInvitedByPhoneNamesAnAddressAndAcceptsThere`, `PhoneTests.AGuestConfirmsANumberAndStillWaitsForApproval` | Passed |
| G4-T: the same request sent again makes one work order | `GuestRequestTests.TheSameRequestSentAgainMakesOneWork`, `guestRequest.test.tsx` | Passed |
| G4-T: a guessed work order number opens nothing | `GuestRequestTests.AGuessedNumberOrIdentifierOpensNothing`, `GuestRequestTests.TheStatusHoldsOnlyTheStateAndTheOwnWords` | Passed |
| G4-T: a withdrawn link opens no new request | `GuestLinkTests.AClosedLinkOpensNoRequestAndLooksLikeAnUnknownOne`, `guestRequest.test.tsx`, `guestLinks.test.tsx` | Passed |
| G4-T: a guest chooses the language without an account | `guestRequest.test.tsx`, `guest.spec.ts` | Passed |
| The limits of text messages hold and tell nothing about others | `PhoneTests.ANumberAndAPersonGetFiveMessagesADay`, `PhoneTests.ALinkGivesAHundredMessagesADay`, `PhoneTests.AnOrganizationCausesTwoHundredMessagesADay`, `PhoneTests.ANewProofGivesNoNewMessages`, `PhoneTests.AGuestDoesNotLearnAboutALimitOfOthers`, `PhoneTests.AMemberDoesNotLearnThatANumberIsFull` | Passed |
| The tries to name an address are limited and tell nothing | `PhoneTests.AnAddressThatGetsNoMailCountsAsATry`, `PhoneTests.TheAnswerDoesNotTellWhetherAnAddressIsInvited` | Passed |

## M1, maintenance plans

`Written` means that the tests are written and wait for their first green run.

| Requirement | Tests | State |
| --- | --- | --- |
| 31 January, a short month, a leap year and the change to summer time | `MaintenanceScheduleTests`, `MaintenanceSweepTests.ThirtyFirstOfJanuaryAndTheShortMonthAfterItGiveOnePieceOfWorkEach` | Passed |
| Each period gives one work order, also with two workers and after a restart | `MaintenanceSweepTests.EachPeriodMakesOnePieceOfWorkWithTheTermsOfThePlan`, `MaintenanceSweepTests.TwoWorkersMakeOnePieceOfWorkForEachPeriod`, `MaintenanceSweepTests.ASecondWorkerLeavesAPlanThatTheFirstOneHolds` | Passed |
| After the season there is no new work, and the preview says the same | `MaintenanceSweepTests.AfterTheSeasonThereIsNoNewWorkAndThePreviewSaysTheSame` | Passed |
| Missed periods are visible and do not come as a flood | `MaintenanceSweepTests.AfterAStandstillTheMissedPeriodsAreShownAndOnlyTheLastOneIsMade` | Passed |
| A suspended plan makes no work, keeps the open work and goes on later | `MaintenanceSweepTests.ASuspendedPlanMakesNoWorkKeepsTheOpenWorkAndGoesOnLater` | Passed |
| A moved period keeps its first target, and the later ones stay | `MaintenanceSweepTests.AMovedPeriodKeepsItsFirstTargetAndDoesNotMoveTheLaterOnes`, `MaintenanceSweepTests.MovingMadeWorkMovesItsTargetAndTellsTheTechnician` | Passed |
| The second of two conflicting plans is not published | `MaintenancePlanTests.TheSecondOfTwoConflictingPlansIsNotPublishedUntilItGetsAnotherDate`, `MaintenanceOverlapTests.TwoPeoplePublishOneOfTwoConflictingPlansAtTheSameMoment` | Passed |
| Work that is made already keeps its time, with its present person and estimate | `MaintenanceOverlapTests.OpenWorkOfASuspendedPlanStillNeedsItsTime`, `MaintenanceOverlapTests.APlanComesBackOnlyWhenItsOpenWorkFitsToo`, `MaintenanceOverlapTests.OpenWorkCountsWithItsPresentPersonAndEstimate` | Passed |
| Plans that start in more than a year are compared too | `MaintenanceOverlapTests.PlansThatStartInMoreThanAYearAreComparedToo` | Passed |
| People and workers act on one plan at the same moment | `MaintenanceOverlapTests.AMoveWaitsForTheWorkerAndTakesTheNewWorkAlong`, `MaintenanceOverlapTests.APublicationWaitsForTheWorkerAndCountsFromTheNextPeriod`, `MaintenanceOverlapTests.APeriodIsShownOnceWhileTheWorkerRecordsIt` | Passed |
| Broken plans and broken rules do not keep the others out | `MaintenanceSweepTests.AHundredBrokenPlansDoNotKeepTheOthersOut`, `RecurrenceTests.AHundredBrokenRulesDoNotKeepTheOthersOut` | Passed |
| A moved period follows the next revision, and a range that is too large is refused | `MaintenancePlanTests.AMovedPeriodFollowsTheNextRevisionAndStaysBeforeItsEnd`, `MaintenancePlanTests.ARangeWithTooManyPeriodsIsRefusedAndNotCutShort` | Passed |
| Work names the publisher, and work of a former site stays with its planners | `MaintenanceOverlapTests.TheWorkNamesWhoeverPublishedThePlan`, `MaintenanceOverlapTests.WorkOfTheFormerSiteOfAnAssetIsMovedOnlyByItsPlanners` | Passed |
| List, calendar and asset show the same periods | `MaintenancePlanTests.EveryViewShowsTheSamePeriods`, `MaintenanceSweepTests.TheAssetShowsItsLastAndItsNextMaintenance` | Passed |
| Plans are found by their title and their asset | `MaintenancePlanTests.PlansAreFoundByTheirShownTitleAndByTheirAsset` | Passed |
| Permissions, sites and organizations | `MaintenancePlanTests.OnlyPeopleWhoPlanWorkSeeAndChangePlans`, `MaintenancePlanTests.APlannerOfOneSiteSeesOnlyItsPlans`, `MaintenancePlanTests.AnotherOrganizationNeitherSeesNorUsesThePlan`, `IsolationCatalogTests` | Passed |
| The preview shows site, place, start, end and the time of the work, and saves nothing | `plans.test.tsx` | Passed |
| Pages: a conflict is shown, and another date with a reason solves it | `plans.test.tsx`, `maintenance.spec.ts` | Passed |
| Pages: week, month and list show the same periods, with the states as words | `calendar.test.tsx`, `days.test.ts`, `maintenance.spec.ts` | Passed |
| Pages: from the numbers by category to the late periods, and moving a period from the list | `calendar.test.tsx` | Passed |
| Pages: a period moves with the keyboard and shows its first target and its history | `plans.test.tsx`, `maintenance.spec.ts` | Passed |
| Pages: suspend with a reason and resume, also on the card of the asset, with its last and next maintenance | `plans.test.tsx`, `calendar.test.tsx` | Passed |
| Pages: a refused entry is not lost | `plans.test.tsx`, `calendar.test.tsx` | Passed |
| Pages: a change that somebody else made behind an open dialog is not overwritten | `plans.test.tsx`, `calendar.test.tsx` | Passed |
| A day that is no period of the plan is not found, also the earliest and the latest day | `MaintenancePlanTests.ADayThatIsNoPeriodIsNotFound` | Passed |
| Pages: accessible, and usable on a screen of 320 px | `maintenance.spec.ts`, `screens.spec.ts` | Passed |

## WB1, request catalog

`Written` means that the tests are written and wait for their first green run.

| Requirement | Tests | State |
| --- | --- | --- |
| Each service asks for its own fields, and another service replaces them | `RequestCatalogTests.EachServiceAsksForItsOwnFields`, `catalogRequest.test.tsx`, `answers.test.ts`, `catalog.spec.ts` | Passed |
| A second request does not carry the entries of the first one | `catalogRequest.test.tsx` | Passed |
| An old version or one without permission is refused | `RequestCatalogTests.AnOldFormTakesNoRequestButItsRequestsStayAsTheyWere`, `RequestCatalogTests.NobodyAsksWithAFormThatIsNotOpen` | Passed |
| An outdated form is explained, and the entries that still fit are kept | `catalogRequest.test.tsx`, `answers.test.ts` | Passed |
| An open request is read with its old version | `RequestCatalogTests.AnOldFormTakesNoRequestButItsRequestsStayAsTheyWere`, `catalogRequest.test.tsx` | Passed |
| An organization can open only its technical services | `RequestCatalogTests.AnOrganizationCanOfferOnlyItsTechnicalServices` | Passed |
| Without a catalog the simple form stays as it was | `RequestCatalogTests.WithoutACatalogTheSimpleFormWorksAsBefore`, `requests.test.tsx`, `catalogRequest.test.tsx` | Passed |
| After another organization, form, search results and entries are gone | `RequestCatalogTests.ThePersonLeavesTheCatalogOfTheOrganizationBehind`, `catalogRequest.test.tsx` | Passed |
| A request is sent once, however often it is tried | `RequestCatalogTests.ARepeatedRequestIsSentOnce`, `catalogRequest.test.tsx` | Passed |
| Of two saves only the first counts, and the second person loses nothing | `RequestDefinitionTests.OnlyTheFirstOfTwoSavesCounts`, `requestCatalog.test.tsx` | Passed |
| A draft with faults is kept but not published, and the faults stand at their place | `RequestDefinitionTests.ADraftWithFaultsIsKeptButNotPublished`, `requestCatalog.test.tsx` | Passed |
| The preview answers for a role at a site | `RequestDefinitionTests.ThePreviewAnswersForARoleInAFacility`, `requestCatalog.test.tsx` | Passed |
| Access to the support category opens no document of a sensitive one | `RequestAnswerFileTests.TheSupportCategoryDoesNotOpenADocumentOfASensitiveOne`, `CategoryTreeTests.ASensitiveCategoryNamesItsTeamsAndStaysSensitive` | Passed |
| The answers stand on the own request, on the work order and beside the decision | `RequestCatalogTests.TheAnswersReachWhoeverHandlesTheRequest`, `catalogRequest.test.tsx`, `workOrders.test.tsx`, `approvals.test.tsx` | Passed |
| Making a category confidential warns that it stays so and shuts out administrators and planners | `requestCatalog.test.tsx` | Passed |
| A service that has moved to another category is taken over, and one that is gone leads back to the choice | `catalogRequest.test.tsx` | Passed |
| A renewal that failed can be tried again, and a form of the facility before does not open late | `catalogRequest.test.tsx` | Passed |
| After a request without an answer, changed content goes out only when the person says so | `catalogRequest.test.tsx` | Passed |
| The simple form offers only categories without a service, and the way back to the services keeps the entries | `catalogRequest.test.tsx` | Passed |
| The address of a location fills its place in the simple form and in the catalog, and a closed place is explained | `requests.test.tsx`, `catalogRequest.test.tsx` | Passed |
| An address with another asset or location asks before entries get lost | `catalogRequest.test.tsx` | Passed |
| A refused group of choices or picker gets the focus | `catalogRequest.test.tsx`, `requests.test.tsx`, `approvals.test.tsx` | Passed |
| Two sections with the same title stay two in the summary | `catalogRequest.test.tsx` | Passed |
| Text that is typed while the draft loads again is kept | `requestCatalog.test.tsx` | Passed |
| A form asks for no more photos than a request takes | `RequestDefinitionTests.AFormAsksForNoMorePhotosThanARequestTakes` | Passed |
| A form that refers to a person, an asset or a file is not published | `RequestDefinitionTests.AFormThatRefersToAPersonAnAssetOrAFileIsNotPublished`, `requestCatalog.test.tsx` | Passed |
| Accepted limit: a published service can keep the id of a sample facility in its list of facilities after the sample data is removed. The id gives no access and names nothing; a service that had only this facility is offered nowhere until somebody changes its list | none | Accepted |
| A photo that was never sent with a request goes after a day | `AnswerFileSweepTests.OnlyAPhotoThatWaitedForADayIsDeleted` | Passed |
| When a category becomes confidential or a team changes, others lose the work, and the last team stays while work waits | `SensitiveHandoverTests` | Passed |
| Work that is written while a category becomes confidential is refused | `SensitiveHandoverTests.WorkThatIsWrittenWhileTheCategoryClosesIsRefused`, `SensitiveHandoverTests.ACategoryThatClosesWaitsForTheWorkThatIsWritten` | Passed |
| A template gives confidential work to no department | `SensitiveCategoryTests.ATemplateGivesTheWorkToNoDepartment` | Passed |
| Who does not handle a confidential category sees no answers beside the decision | `approvals.test.tsx` | Passed |
| The migration runs forth and back and leaves nothing behind | `UpgradeTests.TheRequestCatalogMigrationLeavesNothingBehindAndRunsAgain` | Passed |
| Pages: with the keyboard, accessible, and usable on a screen of 320 px | `catalog.spec.ts`, `screens.spec.ts` | Passed |

## M2, procedures bound to templates and work

| Requirement | Tests | State |
| --- | --- | --- |
| M2-T: work keeps the questions of version 1 after version 2 was published | `ProcedureBindingTests.OpenWorkKeepsItsQuestionsWhenANewVersionIsPublished` | Passed |
| M2-T: a simple template and work without a procedure stay as they were | `ProcedureBindingTests.ASimpleTemplateAndWorkWithoutAProcedureStayAsTheyWere` | Passed |
| M2-E: two or more templates cannot open each other in a circle, also with two saves at the same moment | `TemplateFollowUpTests.TwoTemplatesCannotOpenEachOther`, `TemplateFollowUpTests.ACircleOverSeveralTemplatesIsRefusedAlsoWhenOneOfThemIsInactive`, `TemplateFollowUpTests.TwoSavesAtTheSameMomentCannotCloseACircleTogether` | Passed |
| M3: an inspection keeps its version, and work has one open inspection | `InspectionTests.ANewerVersionChangesNothing`, `InspectionTests.WorkHasOneOpenInspection` | Passed |
| M3-T: a request that is repeated makes one answer and one piece of evidence | `InspectionAnswerTests.TheSameRequestTwiceMakesOneAnswer`, `InspectionEvidenceTests.ARepeatMakesNoSecondPiece` | Passed |
| M3-T: the hand-in waits for the scan of its evidence | `InspectionHandInTests.ItWaitsForTheScan` | Passed |
| M3-T: work is inspected once in a round | `InspectionHandInTests.ARoundHasOneHandIn` | Passed |
| M3-T: refused evidence ends the signature that covered it | `InspectionEvidenceTests.ASignatureEndsWhenTheScanRefusesWhatItCovered` | Passed |
| M3-T: a failed item without its photo is refused | `InspectionHandInTests.AFailedItemNeedsItsPhoto` | Passed |
| M3-E: an item that is not applicable leaves the divisor, and a divisor of zero gives no score | `InspectionResultTests.NotApplicableLeavesTheDivisor`, `InspectionResultTests.WithoutADivisorThereIsNoScore` | Passed |
| M3-E: a form with a missing signature stays open | `InspectionHandInTests.AMissingSignatureKeepsItOpen` | Passed |
| A06-T: an answer after the signature needs a new declaration, and the old evidence stays | `InspectionEvidenceTests.ALaterAnswerEndsTheSignature` | Passed |
| E07-T: an edited photo leaves its original, both have the same readers, and nothing changes after the hand-in | `InspectionEvidenceTests.AnEditedPhotoLeavesItsOriginal`, `InspectionHandInTests.NothingChangesAfterwards`, `InspectionHandInTests.TheDatabaseKeepsItToo` | Passed |
| M3-T: three checkpoints, two valid and one not applicable: the divisor is two | `InspectionRoundTests.ACheckpointThatDoesNotApplyLeavesTheDivisor` | Passed |
| M3-T: a divisor of zero gives no score | `InspectionRoundTests.ARoundWithoutACountedCheckpointHasNoScore` | Passed |
| M3-T: one that is left out needs a reason and counts with no points | `InspectionRoundTests.ACheckpointThatIsLeftOutKeepsItsReasonAndCounts` | Passed |
| M3-T: the next checkpoint is offered in order | `InspectionRoundTests.OnlyTheNextCheckpointOpens` | Passed |
| M3-T: a critical failure makes the round nonconforming whatever its score is | `InspectionRoundTests.ACriticalFailureMakesTheRoundNonconforming` | Passed |
| M3-T: the version is the newest one at the making of the round | `InspectionRoundTests.ARoundKeepsTheVersionOfItsMaking` | Passed |
| M3-T: a person starts a round by hand | `InspectionRoundTests.APersonStartsARoundByHand` | Passed |
| M3-T: the worker makes a period once, also when it runs twice | `InspectionRoundSweepTests.APeriodIsMadeOnce` | Passed |
| M3-T: missed periods are shown as missed and not made up | `InspectionRoundSweepTests.AfterAStandstillEarlierPeriodsAreMissed` | Passed |
| M3-T: a round that nobody began is missed, and cannot be begun | `InspectionRoundSweepTests.ARoundThatNobodyBeganIsMissed` | Passed |
| M3-T: a program follows the rules of the maintenance plans | `InspectionProgramTests.ThePeriodsAreThoseOfAMaintenanceSchedule` | Passed |
| M3-T: what a program refuses | `InspectionProgramTests.AProgramRefusesWhatItCannotUse` | Passed |
| M3-T: the history counts by facility, team and program | `InspectionHistoryTests.AWeekCountsByFacilityTeamAndProgram` | Passed |
| M3-T: weeks follow the time zone of the facility | `InspectionHistoryTests.AWeekBeginsOnMondayInTheZoneOfTheFacility` | Passed |
| M3-T: at most 53 weeks, and only with the right to see them | `InspectionHistoryTests.AHistoryIsLimitedToWeeksAndRights` | Passed |
| M3-T: the database keeps the rules without the application | `InspectionRoundIsolationTests` | Passed |
| M3-T: nothing marks or changes the original of a photo, and it stays while a copy of it counts | `InspectionEvidenceTests.AMarkedPhotoNeverChangesItsOriginal` | Passed |
| M3-T: a handed-in inspection prints the same each time | `InspectionPrintTests.AHandedInInspectionPrintsTheSameEachTime` | Passed |
| M3-T: the print of an open inspection says so and shows no old signature | `InspectionPrintTests.AnOpenOneSaysSoAndShowsNoOldSignature` | Passed |
| M3-T: only a reader of the inspection prints it | `InspectionPrintTests.OnlyAReaderOfTheInspectionPrintsIt` | Passed |
| U29: a critical failure is a nonconformity, whatever the score is | `InspectionResultTests.ACriticalFailureCountsWhateverTheScore` | Passed |
| A template overwrites no value that was entered by hand without a confirmation | `ProcedureBindingTests.ATemplateFillsWorkAndOverwritesNothingWithoutAYes`, `ProcedureBindingTests.AYesCountsOnlyForTheTemplateAndTheWorkThatWereSeen` | Passed |
| A confirmation does not cover a procedure version that was published after the comparison | `ProcedureBindingTests.AYesDoesNotCountForAProcedureVersionThatWasNotSeen` | Passed |
| Comparing and applying refuse a template with an inactive department alike | `ProcedureBindingTests.ComparingAndApplyingRefuseAnInactiveDepartmentAlike` | Passed |
| A template without a procedure leaves work with its procedure and its follow-up links | `ProcedureBindingTests.EmptyFieldsAreFilledWithoutAQuestionAndAnEmptyTemplateTakesNothingAway` | Passed |
| The form of a template keeps the department, the procedure and the follow-ups | `templates.test.tsx` | Passed |
| Pages: a planner chooses the procedure, the department and the follow-ups of a template, and a circle is explained without losing an entry | `templates.test.tsx`, `workProcedure.spec.ts` | Passed |
| Pages: whoever sees the work reads the bound version, and only a planner binds, changes or removes it until the start | `workProcedure.test.tsx`, `workProcedure.spec.ts` | Passed |
| Pages: a template is compared before it is applied, and after a conflict the page shows what is new and asks again | `workProcedure.test.tsx`, `workProcedure.spec.ts` | Passed |
| Pages: follow-up work is entered by hand from its template | `workProcedure.test.tsx` | Passed |
| Pages: after a lost answer a template is not applied a second time, and the page says what became of the first try | `workProcedure.test.tsx` | Passed |
| Pages: new work gets the version of the procedure that the person saw, also with a template. Limit: when a template without a procedure gets its first one while the form is open, the work takes its newest version without a word | `workProcedure.test.tsx` | Passed |
| Pages: accessible, by keyboard, and usable on a screen of 320 px | `workProcedure.spec.ts`, `screens.spec.ts` | Passed |
| Open work keeps an archived procedure and new work cannot get it | `ProcedureBindingTests.AnArchivedProcedureStaysWithOpenWorkAndIsRefusedForNewWork` | Passed |
| A technician reads the bound version through the own work and never the library | `ProcedureBindingTests.ATechnicianReadsTheVersionThroughOwnWorkAndNeverTheLibrary`, `ProcedureBindingTests.OnlyAPlannerBindsAndOnlyAnAdministratorWritesTemplates` | Passed |
| Repeated work takes the newest version | `RecurrenceTests.RepeatedWorkTakesTheNewestVersionOfTheProcedureEvenWhenThatIsArchived` | Passed |
| Isolation of the binding | `CrossingRequestTests.TheProcedureOfWorkOfAnotherOrganizationDoesNotExist`, `CrossingRequestTests.NoNewRecordNamesOneOfAnotherOrganization` | Passed |
| The work of each period of a plan gets the newest published version and keeps it | `MaintenanceProcedureTests.TheWorkOfAPeriodTakesTheNewestVersionAndKeepsIt`, `MaintenanceProcedureTests.AnotherProcedureCountsOnlyAfterThePublicationAndThePublishedRevisionStays` | Passed |
| A plan takes only a published procedure of its organization that is not archived, also when somebody archives it at the same time | `MaintenanceProcedureTests.OnlyAPublishedProcedureOfTheOrganizationThatIsNotArchivedCanBeChosen`, `MaintenanceProcedureTests.AProcedureThatWasArchivedAfterTheDraftStopsThePublicationUntilItIsTakenAway`, `MaintenanceProcedureTests.AChoiceWaitsForAnArchiveThatIsNotFinished` | Passed |
| A published plan keeps its archived procedure through a change, and its work goes on with the last version. After it was replaced it does not come back | `MaintenanceProcedureTests.APublishedPlanGoesOnWithTheNewestVersionOfAnArchivedProcedure`, `MaintenanceProcedureTests.APublishedPlanKeepsItsProcedureThroughAChangeAfterItWasArchived`, `MaintenanceProcedureTests.AnArchivedProcedureCannotComeBackAfterItWasReplaced` | Passed |
| A client that does not know the field cannot take the procedure of a plan away | `MaintenanceProcedureTests.TermsThatDoNotNameTheFieldAreRefused` | Passed |
| A plan shows the code and the title of its procedure and nothing else of it | `MaintenanceProcedureTests.APlanNamesItsProcedureByCodeAndTitleAndShowsNothingElseOfIt` | Passed |
| The database refuses a procedure of another organization in a plan, and present plans stay without one | `ProcedureIsolationTests.APlanNamesAProcedureOfItsOwnOrganizationAndOnlyTheServerWritesIt`, `UpgradeTests.APresentPlanStaysWithoutAProcedureAndTheWayBackKeepsIt` | Passed |
| Pages: a plan gets a published procedure, its page leads to it, and an archived one is told and can be removed | `plans.test.tsx` | Passed |
| Pages: an archived procedure of a draft is replaced with the keyboard only, also on a screen of 320 px | `maintenance.spec.ts` | Passed |
| E06-T: the preview makes no record and asks for the same fields as the published version | `ProcedureTests.APreviewAnswersLikeTheVersionAndStoresNothing` | Passed |
| M4-T: two attempts make one corrective work | `CorrectiveWorkTests.TwoPressesMakeOneWork`, `CorrectiveWorkTests.TheRuleAndTheButtonMakeOneWork`, `findings.test.tsx` | Passed |
| M4-T: whoever corrected cannot verify | `FindingVerificationTests.WhoeverCorrectedCannotVerify`, `findings.test.tsx` | Passed |
| M4-T: a failed verification reopens the finding with a reason, and the record of before stays | `FindingVerificationTests.AFailedVerificationReopensItAndKeepsTheRecord`, `FindingIsolationTests.TheRecordsOfBeforeStay`, `findings.test.tsx`, `findings.spec.ts` | Passed |
| A03-T: an electrician opens work for a mechanic, and a double click makes one | `DependentWorkTests.AnotherTeamGetsItsOwnWork`, `DependentWorkTests.ADoubleClickMakesOne`, `DependentWorkTests.ATechnicianSeesTheTeamsThatCanGetTheWork`, `dependents.test.tsx`, `findings.spec.ts` | Passed |
| A03-T: a circle is refused, also with two links together | `DependentWorkTests.ACircleIsRefused`, `DependentWorkTests.TwoLinksTogetherCloseNoCircle`, `dependents.test.tsx` | Passed |
| A03-T: work has one main work, so its cost counts once. Limit: work has no cost yet, so there is no sum to test | `DependentWorkTests.WorkHasOneMainWork` | Passed |
| E08-T: a form without its signature does not close as conforming | `InspectionQueueTests.AnUnsignedFormIsNotConforming` | Passed |
| E08-T: the same reminder goes once, and a waiting one of a closed finding is dropped | `FindingReminderTests.TheSameReminderGoesOnce`, `FindingReminderTests.AWaitingReminderOfAClosedFindingIsDropped` | Passed |
| U31: the responsible person is reminded, and a superior hears of it | `FindingReminderTests.TheResponsiblePersonAndASuperiorHearOfIt` | Passed |
| M4-T: a finding of sensitive work shows only to its teams, the responsible person and whoever has the corrective work | `SensitiveFindingTests`, `FindingReminderTests.NobodyOutsideTheTeamsHearsOfAFindingOfSensitiveWork`, `ComplianceDocumentTests.AFindingOfSensitiveWorkKeepsTheDocumentClosedForPlannersToo` | Passed |
| M4-T: work that was made earlier is hidden when the category becomes sensitive, linked work is not | `SensitiveFindingTests.WorkMadeEarlierIsHiddenWhenTheCategoryBecomesSensitive` | Passed |
| M4-E: one document when the worker repeats | `ComplianceDocumentTests.ARepeatedEventMakesOneDocument` | Passed |
| M4-E: reopened work keeps its first document, and the new one names it | `ComplianceDocumentTests.ReopenedWorkKeepsItsFirstDocument`, `compliance.test.tsx` | Passed |
| M4-E: a fault of the store does not lose the closing, and the document can be asked for again | `ComplianceDocumentTests.AFaultOfTheStoreDoesNotLoseTheClosing`, `compliance.test.tsx` | Passed |
| M4-E: the document calls itself an internal record and no official certificate | `CompliancePdfTests.EveryLanguageSaysThatItIsNoCertificate`, `ComplianceDocumentTests.ClosedMaintenanceWorkGetsOneDocument` | Passed |
| M4: a document with a finding shows the open finding and the earlier decisions | `CompliancePdfTests.AnOpenFindingIsShownWithItsHistory`, `ComplianceDocumentTests.TheHandInOfAnInspectionShowsTheOpenFinding` | Passed |
| M4: opening a document asks for the rights again | `ComplianceDocumentTests.TheRightsAreAskedForEachTime` | Passed |
| M4: a document that names a form or a finding which a person may not see stays closed for them, also in the list | `ComplianceDocumentTests.AFormThatAPersonMayNotSeeKeepsTheDocumentClosed`, `ComplianceDocumentTests.AFindingThatAPersonMayNotSeeKeepsTheDocumentClosed`, `ComplianceDocumentTests.AFindingThatIsNotFoundKeepsTheDocumentOfAnInspectionClosed`, `compliance.test.tsx` | Passed |
| E08: the queues can be narrowed to a program and a facility | `FindingProgramTests.AProgramNarrowsTheQueues`, `FindingQueueTests.AFacilityAndAProcedureNarrowAQueue`, `findings.test.tsx` | Passed |
| G5-T: a round with two of three places confirmed is not complete | `CleaningRoundTests.ARoundWithTwoOfThreePlacesConfirmedIsNotComplete`, `rounds.test.tsx` | Passed |
| G5-T: the label of another place is refused | `CleaningRoundTests.TheLabelOfAnotherPlaceIsRefused`, `CleaningRoundTests.ALabelThatWasReplacedIsRefused`, `CleaningRoundTests.TheRoutesOfInspectionsDoNotLeadAroundTheLabel`, `rounds.test.tsx`, `cleaning.spec.ts` | Passed |
| G5-T: a nonconformity that is reported again makes one follow-up, also at the same moment | `CleaningFollowUpTests.ANonconformityThatIsReportedAgainMakesOneFollowUp`, `CleaningFollowUpTests.TwoReportsAtTheSameMomentMakeOneFollowUp`, `CleaningIsolationTests.APlaceHasOneOpenFollowUp`, `rounds.test.tsx` | Passed |
| G5: a program has a zone, ordered places, a shift, a frequency, persons, products and equipment | `CleaningProgramTests.AProgramHasAZonePlacesInTheirOrderAShiftAFrequencyPeopleAndLists`, `CleaningRoundTests.ThePlacesComeInTheirOrder`, `programs.test.tsx`, `cleaning.spec.ts` | Passed |
| G5: a place needs evidence before and after, and a supervisor who did not clean checks the round | `CleaningRoundTests.APlaceIsHandedInWithAPhotoBeforeAndOneAfter`, `CleaningRoundTests.ASupervisorWhoDidNotCleanAcceptsTheRound`, `CleaningRoundTests.NobodyChecksTheirOwnWork`, `rounds.test.tsx`, `cleaning.spec.ts` | Passed |
| G5: a place that is left out has a reason, is made up for and is told, and so is a delay | `CleaningRoundTests.APlaceIsLeftOutWithAReasonAndMadeUpForOnce`, `CleaningNoticeTests.ThePlannersHearOfAPlaceThatWasLeftOut`, `CleaningNoticeTests.ALateRoundIsToldOnceToThePlannersAndThePeopleOfTheOpenPlaces`, `rounds.test.tsx`, `notifications.test.tsx` | Passed |
| G5: a round that nobody began is made up for once, and a missed make-up round makes no further one | `CleaningNoticeTests.ARoundThatNobodyBeganGetsOneMakeUpRoundAlsoWithTwoWorkers`, `CleaningNoticeTests.AMissedMakeUpRoundMakesNoFurtherOne`, `CleaningNoticeTests.ALateRoundThatSomebodyBeganGetsNoMakeUpRound`, `CleaningNoticeTests.ARoundThatAStandstillMadeTooLateGetsNoMakeUpRound`, `CleaningNoticeTests.ARoundThatIsMadeUpForCannotBeginAnyMore`, `rounds.test.tsx` | Passed |
| G5: a sensitive follow-up stays the only one and is hidden, and a later finding is closed by hand | `CleaningFollowUpTests.ASensitiveFollowUpStaysTheOnlyOneAndIsHidden`, `CleaningFollowUpTests.WorkAfterAClosedFollowUpStaysHidden`, `CleaningFollowUpTests.WorkThatAPlannerMakesAfterAHiddenFollowUpStaysHidden`, `CleaningFollowUpTests.WorkThatAPlannerMakesStaysHiddenAfterTheEarlierFindingsClosed`, `CleaningFollowUpTests.WorkForAnOldFindingTakesTheCategoryOfItsOwnMatter`, `CleaningFollowUpTests.WorkForAFindingFromBeforeTheFirstWorkStaysHidden`, `CleaningFollowUpTests.TheFirstWorkByHandCountsForTheOtherOpenFindings`, `CleaningFollowUpTests.WorkForAFindingThatIsOpenedAgainStaysHidden`, `CleaningFollowUpTests.ANewMatterTakesNoCategoryFromAFinishedOne`, `CleaningFollowUpTests.ALaterFindingIsClosedByHandWhileTheWorkGoesOn`, `findings.test.tsx` | Passed |
| G5: a place of a cleaning round leads back to that round | `CleaningRoundTests.APlaceSaysThatItsRoundIsOneOfCleaning`, `rounds.test.tsx`, `cleaning.spec.ts` | Passed |
| G5: the report counts planned, done and repeated cleaning by zone and shift | `CleaningReportTests.EachZoneAndShiftCountsPlannedDoneAndCleanedAgain`, `cleaning/report.test.tsx`, `cleaning.spec.ts` | Passed |
| G5: a follow-up stays at the site of its program and its work | `CrossingRelationTests.ARelationStaysInsideItsOrganizationAndItsSite`, `IsolationCatalogTests.ARelationKeepsTheOrganizationAndTheSite` | Passed |
| M5-T: closing maintenance does not stop a control | `ControlPlanTests.ClosingMaintenanceNeitherEndsNorMovesAControl` | Passed |
| M5-T: no record of a control promises official conformity | `ControlPlanTests.EachAnswerSaysThatItIsNoGuarantee` | Passed |
| M5-T: at its end the old certificate stays in the history | `CertificateTests.AnOldVersionStaysAfterItsEnd`, `CertificateTests.AVersionCannotBeChangedOrDeleted` | Passed |
| M5-T: no record of a certificate promises official conformity | `CertificateTests.EachAnswerSaysThatItIsNoGuarantee` | Passed |
| M5-T: no record of a calibration promises official conformity | `CalibrationTests.EachAnswerSaysThatItIsNoGuarantee` | Passed |
| M5: a wrong measurement opens one finding | `CalibrationTests.AValueOutsideOpensOneFindingAlsoWhenItIsRepeated`, `CalibrationTests.TheSameMeasurementAtTheSameMomentOpensOneFinding` | Passed |
| M5: what ends soon looks at the newest version | `CertificateTests.WhatEndsSoonLooksAtTheNewestVersion` | Passed |
| M5: only a control that passed moves the due day | `ControlPlanTests.OnlyAControlThatPassedMovesTheDueDay` | Passed |
| M5: a control has one inspector, who works at the site | `ControlPlanTests.AControlHasExactlyOneInspector`, `ControlPlanTests.TheInspectorWorksAtTheSiteOfTheAsset` | Passed |
| M5: the inspector and the planners are reminded once | `ControlPlanTests.TheInspectorAndThePlannersAreRemindedOnce` | Passed |
| M5: the planners are reminded once of a certificate that ends soon, and a renewal starts it again | `CertificateReminderTests` | Passed |
| M5: a day is a day at the site of the asset | `ControlPlanTests.TheDayIsTheOneOfTheSite`, `CertificateReminderTests.TheDayIsTheOneOfTheSite` | Passed |
| M5: an asset out of use sends no reminder and keeps its due day | `ControlPlanTests.AnAssetOutOfUseIsNotRemindedOfButKeepsItsDueDay`, `CertificateReminderTests.AnAssetOutOfUseIsNotRemindedOfUntilItIsBack` | Passed |
| M5: a repeated upload of a certificate is answered as repeated | `CertificateTests.ARepeatedUploadIsAnsweredAsRepeated` | Passed |
| M5-T: the pages of controls and certificates say that a record is no guarantee | `controls.test.tsx` | Passed |
| M5-T: the page of a certificate keeps the ended version with its document | `controls.test.tsx` | Passed |
| M5: a control is found and recorded on a phone, and a measurement leads to its finding | `controls.spec.ts` | Passed |
| M5: the card of an asset shows its controls, certificates and measurements | `connections.test.tsx`, `controls.spec.ts` | Passed |
| A16: a finish that the field rules refuse asks for no control | `LastControlTests.AFinishThatTheFieldRulesRefuseAsksForNoControl` | Passed |
| A16-T: the same finish does not open two controls | `LastControlTests.TheSameFinishOpensOneControlWhenItArrivesTwice`, `LastControlTests.TwoWorkersOpenOneControl` | Passed |
| A16-T: the failed control, the preventive action and the new control stand in one history | `LastControlTests.TheFailureThePreventionAndTheNewControlStandInOneHistory`, `LastControlTests.ACorrectionOfAFailedControlNeedsAPreventiveAction` | Passed |
| A16-T: a failed control never becomes a passed one | `LastControlTests.AFailedControlStaysFailedAfterItsCorrection` | Passed |
| A16: a version of a procedure asks for its last control | `ProcedurePublishingTests.TheProcedureOfTheLastControlHasToBePublished`, `ProcedureJsonTests.TheLastControlIsWrittenOnlyWhereItIsAskedFor`, `LastControlTests.TheControlAsksTheNewestVersionAtTheFinish` | Passed |
| A16: whoever had a part in the work does not make its last control | `LastControlTests.WhoeverHadAPartInTheWorkCannotMakeTheControl`, `LastControlTests.WhoeverHadTheWorkBeforeCannotMakeTheControl`, `LastControlTests.WhoeverCorrectedOrVerifiedAFindingOfTheWorkCannotMakeTheControl` | Passed |
| A16: returned work takes its control along, and the next finish asks again | `LastControlTests.ReturnedWorkTakesItsControlAlongAndTheNextFinishAsksAgain`, `LastControlTests.AFinishThatIsOverOpensNoControl` | Passed |
| A16: the last control of sensitive work stays with its teams | `LastControlTests.TheControlOfSensitiveWorkStaysWithItsTeams`, `LastControlTests.NobodyOutsideTheTeamsSeesTheControlItsFindingOrItsResult` | Passed |
| M5-T: no record of a last control promises official conformity | `LastControlTests.EachAnswerSaysThatItIsNoGuarantee` | Passed |
| A16-T: the failed control, what prevents it and the repeated control stand together on the page of the work | `connections.test.tsx`, `controls.spec.ts` | Passed |
| A16: the form of the last control is chosen in the draft, and a conflict about it is shown | `procedureEditor.test.tsx`, `procedureDraft.test.ts` | Passed |
| G6-T: a missed point is raised once, also when the sweep runs twice | `PatrolSweepTests.AMissedPointIsRaisedOnceAlsoWhenTheSweepRunsTwice`, `PatrolSweepTests.APatrolThatNobodyBeganRaisesEachPointWithOneMessage`, `PatrolSweepTests.APointThatWasLeftOutIsRaisedWhenThePatrolEndsAndNotAgainLater`, `PatrolSweepTests.AVisitAfterTheTimeKeepsTheMiss`, `SecurityIsolationTests.NothingIsRaisedTwice`, `patrols.test.tsx` | Written, not run yet |
| G6-T: an open incident is not lost at the handover of a shift | `SecurityHandoverTests.EachOpenIncidentGoesOverAndIsAccepted`, `SecurityHandoverTests.AnIncidentThatCameMeanwhileIsNotLost`, `SecurityHandoverTests.RecordingAndAcceptingAtTheSameTimeLosesNothing`, `handovers.test.tsx`, `security.spec.ts` | Written, not run yet |
| G6-T: somebody without the right finds no incident through search, files, exports, notices, history or counts | `IncidentAccessTests.WithoutTheRightNothingShowsTheIncident`, `IncidentAccessTests.AGuardOfAnotherSiteFindsNothing`, `IncidentAccessTests.TheLogKeepsNoWordOfTheIncident`, `IncidentAccessTests.TheRightEndsWithTheRole`, `IncidentNoticeTests.ANoticeNamesNoContent`, `incidents.test.tsx`, `reports.test.tsx`, `closedPages.test.tsx` | Written, not run yet |
| G6-T: a point is confirmed by its label while the location is off | `PatrolTests.APointIsConfirmedByItsLabelWhileTheLocationIsOff`, `PatrolTests.TheLabelOfAnotherPlaceConfirmsNothing`, `PatrolTests.TheAddressesOfTheRoundsDoNotGetAroundTheLabel`, `patrols.test.tsx`, `security.spec.ts` | Written, not run yet |
| G6: an incident without an answer is told level by level, and the first answer ends it | `IncidentNoticeTests.WithoutAnAnswerTheNoticeClimbsLevelByLevel`, `IncidentNoticeTests.TheFirstAnswerEndsTheChain`, `IncidentNoticeTests.ALevelWithoutAnybodyTellsTheAdministrators`, `IncidentNoticeTests.WhoLostTheRightIsNotToldAndNotLedThere`, `NotificationPreferencesTests.OnlyDecisionsAndIncidentsCannotBeTurnedOff` | Written, not run yet |
| G6: an incident has a severity, evidence and a response, and a supervisor who had no part in it reviews it | `IncidentTests.AnIncidentIsAnsweredResolvedAndClosedByTheSupervisor`, `IncidentTests.TheReviewSendsAnIncidentBackWithItsReason`, `IncidentTests.NobodyReviewsWhatTheyRecordedOrAnswered`, `IncidentTests.EvidenceIsKeptWithTheIncident`, `incidents.test.tsx`, `security.spec.ts` | Written, not run yet |
| G6: only somebody who sees incidents gives the role that opens them | `MemberTests.OnlySomebodyWhoSeesIncidentsMakesAGuard`, `AccessRulesTests`, `members.test.tsx` | Written, not run yet |
| G6: a visitor has only the necessary fields, and is deleted after the retention time | `VisitorTests.OnlyTheNecessaryFieldsAreKept`, `VisitorTests.AVisitorIsDeletedAfterTheRetentionTime`, `VisitorTests.EarlierDeletionTakesTheRightToHandlePersonalData`, `PersonalDataTests.ClearingTakesTheHostOfVisitorsAndTheNotesOfTheShifts`, `visitors.test.tsx` | Written, not run yet |
| G6: the reports show patrol compliance and the time to the first answer, with the same limits | `PatrolSweepTests.TheReportCountsWhatWasInTimeAndWhatWasMissed`, `IncidentTests.TheReportShowsHowFastIncidentsWereAnswered`, `reports.test.tsx`, `security.spec.ts` | Written, not run yet |
| G6: the tables of security stay inside their organization, and the API cannot rewrite what happened | `SecurityIsolationTests`, `IsolationCatalogTests` | Written, not run yet |
| G7-T: work that needs a permit begins on no way without a valid one | `WorkPermitGateTests.WorkStartsOnlyUnderAStartedPermit`, `WorkPermitGateTests.RestingWorkGoesOnOnlyUnderAPermit`, `WorkPermitFieldTests.TheDispatcherDoesNotContinueWithoutAPermit`, `WorkPermitFieldTests.NobodyArrivesWithoutAPermit`, `WorkPermitGateTests.AnInspectionOfTheWorkNeedsThePermitToo`, `WorkPermitGateTests.NoStepOfAnInspectionIsTakenWithoutThePermit`, `WorkPermitGateTests.ReturnedWorkWaitsForANewPermit`, `WorkPermitGateTests.OnlyTheCrewWorksUnderThePermit`, `permits.test.tsx` | Written, not run yet |
| G7-T: an expired permit, or a change of the place, the period, the crew, the kind of work or the measures, needs a new validation, and running work stops | `WorkPermitExpiryTests.TheEndOfThePeriodStopsTheWork`, `WorkPermitExpiryTests.APermitInItsPeriodGoesOn`, `WorkPermitGateTests.AnExpiredPermitCountsNoMore`, `WorkPermitGateTests.AnotherPlaceNeedsANewApproval`, `WorkPermitGateTests.AnotherPlaceEndsAnApprovalThatWasNotUsed`, `WorkPermitGateTests.NewMeasuresNeedANewApproval`, `WorkPermitGateTests.ASuspendedPermitStopsTheWorkAndItsTimer`, `WorkPermitTests.ARenewalIsValidatedLikeTheFirstPermit` | Written, not run yet |
| G7-T: nobody approves their own permit, also not with a second role or as a member of the crew | `WorkPermitTests.NobodyApprovesTheirOwnPermit`, `WorkPermitTests.NobodyOfTheCrewOrOfTheWorkDecides`, `WorkPermitTests.WhoeverHandedThePlaceBackDoesNotClose`, `WorkPermitTests.NobodyWithAPartInTheWorkCloses`, `permits.test.tsx` | Written, not run yet |
| G7-T: without a connection no step is offered and nothing is kept to be sent later | `permits.test.tsx`, `work-permits.spec.ts` | Written, not run yet |
| G7: a change of the kind or the category does not drop a needed permit, and whoever lifts it never does the work | `WorkPermitNeedTests.ANewKindKeepsTheNeed`, `WorkPermitNeedTests.ANewCategoryKeepsTheNeed`, `WorkPermitNeedTests.TheApprovalOfARequestKeepsTheNeed`, `WorkPermitNeedTests.ANewKindBringsItsNeedAtOnce`, `WorkPermitNeedTests.ANeedIsLiftedWithAReasonThatStays`, `WorkPermitNeedTests.WhoeverLiftedANeedNeverDoesTheWork`, `WorkPermitNeedTests.ALaterPermitDoesNotLetTheLifterWork`, `permits.test.tsx` | Written, not run yet |
| G7: approval and start are two actions with two rights, and the approval and the hand-back are signed | `WorkPermitTests.APermitGoesFromTheDraftToTheClosing`, `WorkPermitTests.TheApprovalDoesNotStartThePermit`, `WorkPermitTests.TheStartConfirmsEveryPrecondition`, `WorkPermitTests.ASignatureIsAnOwnNewPictureOfTheWork`, `WorkPermitTests.ASignatureStandsForOneStep`, `permits.test.tsx`, `work-permits.spec.ts` | Written, not run yet |
| G7: a type has versions, and a published one never changes | `WorkPermitTypeTests.AnOrganizationWritesItsOwnType`, `WorkPermitTypeTests.APublishedVersionNeverChanges`, `WorkPermitTypeTests.OnlyAPublishedTypeIsRequiredAndARequiredTypeStaysActive`, `WorkPermitTypeTests.OnlyAdministratorsOfTheOrganizationChangeTypes`, `permitTypes.test.tsx` | Written, not run yet |
| G7: hidden work shows none of its permits, and a notice names no content | `WorkPermitVisibilityTests.ThePermitsOfAnotherFacilityAreNotFound`, `WorkPermitVisibilityTests.TheListIsFilteredByStateAndSearch`, `WorkPermitExpiryTests.EveryNoticeReachesItsPerson` | Written, not run yet |
| G7: the database keeps the organizations apart and the core of the rules | `WorkPermitIsolationTests.APermitBeginsAsADraft`, `WorkPermitIsolationTests.WorkHasOneStartedPermitOfAType`, `WorkPermitIsolationTests.TheNeedOfAWorkOrderIsNotDeleted`, `IsolationCatalogTests` | Written, not run yet |

## D1, work by location

The tests passed on GitHub. A row is `Passed` after a green run of `tools/verify.sh`.

Left out for now: maintenance plans (M1), approved instructions and the binding of procedures to a location (after M1 and
M2), and the last measurements (M6). `screens.md` says so for the page of a location.

| Requirement | Tests | State |
| --- | --- | --- |
| D1-T: the code of one area does not show the work of its neighbor in the same building | `LocationLabelTests.TheCodeOfAnAreaDoesNotShowTheWorkOfItsNeighbor`, `locations.test.tsx` | Passed |
| D1-T: a leak is reported without an asset, and the history of the same location shows it | `LocationLabelTests.ALeakIsReportedWithoutAnAssetAndStandsInTheHistoryOfTheLocation`, `requests.test.tsx`, `labels.spec.ts` | Passed |
| D1-T: after a label was revoked, its old address is refused | `LocationLabelTests.ARevokedLabelIsRefusedLikeAnUnknownOne`, `labels.test.tsx` | Passed |
| D1-T: a person who is not signed in does not even get the name of the site | `LocationLabelTests.ACodeGivesNoRightAndTellsNothing`, `labels.spec.ts` | Passed |
| An inactive location still opens with its code and takes nothing new | `LocationLabelTests.AnInactiveLocationStillOpensButTakesNothingNew`, `labels.test.tsx`, `locations.test.tsx`, `requests.test.tsx`, `workOrders.test.tsx` | Passed |
| The codes of assets still lead to them | `LocationLabelTests.TheCodesOfAssetsStillLeadToThem`, `labels.test.tsx`, `labels.spec.ts` | Passed |
| One label is valid at a time, and it is created, printed, replaced and revoked on its page | `LocationLabelTests.LabelsAtTheSameTimeLeaveOneValid`, `LocationLabelTests.ThePrintedLabelHoldsTheAddressAndTheCodeOfTheLocation`, `labels.test.tsx`, `labels.spec.ts` | Passed |
| The rights in the site of the label decide whether its page or a new request opens | `LocationLabelTests.ACodeNamesItsSiteToAPersonWithDifferentRightsInTwoSites`, `labels.test.tsx` | Passed |
| Coming back to the window keeps the text of a request for a closed place | `requests.test.tsx` | Passed |
| The page of a location shows only what the person may see | `LocationLabelTests.ATechnicianSeesAtALocationOnlyTheOwnWorkAndNoDescription`, `LocationLabelTests.ALocationListsItsAssetsAndThoseBelow`, `locations.test.tsx`, `screens.spec.ts` | Passed |

## N3, free trial and samples

The state changes to Passed with the first green run.

The server says for every record whether it is a sample, and the pages show it as a word.

| Requirement | Tests | State |
| --- | --- | --- |
| N3-T: when the trial ends, real data is not deleted | `TrialTests.AtTheEndRealDataStaysAndPeopleSignInAndRead` | Passed |
| N3-T: cleaning the samples does not touch real work | `SampleTests.TheRemovalLeavesRealWorkAlone`, `SampleTests.ASampleThatRealWorkRefersToStays`, `TrialIsolationTests.TheDatabaseDeletesSamplesOnly` | Passed |
| Off by default, and only an administrator starts it | `TrialOffTests.WithoutTheSettingNothingIsOffered`, `TrialTests.OnlyAnAdministratorStartsATrial` | Passed |
| A repeat and two starts at the same moment give one trial | `TrialTests.ARepeatAndTwoStartsAtOnceGiveOneTrial` | Passed |
| After the end people only read when the operator chose that, and the operator lets an organization go on | `TrialReadOnlyTests.WithReadOnlyNothingChangesUntilTheOperatorLetsItGoOn` | Passed |
| After a read-only end every step that takes something away stays open, and nobody gets a role | `TrialReadOnlyTests.EveryStepThatStaysOpenIsNamedHereAndIsNotRefused`, `TrialReadOnlyTests.AfterTheEndARoleCanGoButNotCome` | Passed |
| After a read-only end the worker makes no work, and later it goes on by its usual rule | `TrialMaintenanceTests.AfterAReadOnlyEndTheWorkerRestsUntilTheOperatorLetsItGoOn` | Passed |
| A sample location with a label stays, and the removal names it | `SampleTests.ASampleLocationWithALabelStays` | Passed |
| A sample gets no maintenance plan and no service level | `TrialMaintenanceTests.ASampleGetsNoMaintenancePlan`, `SampleServiceLevelTests` | Passed |
| An administrator sees how many samples carry recorded time | `SampleTests.TheAnswerCountsTheSamplesWithRecordedTime` | Passed |
| The removal and the worker do not wait for each other in a circle | `SampleServiceLevelTests.TheRemovalTakesTheWorkBeforeItsPeriod` | Passed |
| Lists and records say whether they are a sample, and never of which set | `SampleMarkTests`, `TrialMaintenanceTests.APlanSaysWhetherItsAssetIsASample` | Passed |
| An administrator learns before the start how long the data is kept | `TrialTests.ATrialHasItsDatesFromTheStart`, `TrialMaintenanceTests.WithoutALimitTheAnswerNamesNoDays` | Passed |
| Samples send nothing to anybody | `SampleSilenceTests`, `SampleTests.ASampleIsNotSentAndDoesNotRepeat` | Passed |
| Lists, pages and choices say in words that a record is a sample, and only of that record | `samples.test.tsx` | Passed |
| The page and the notice name the exact end with its time zone, and what the end means | `trialPage.test.tsx`, `trial.spec.ts` | Passed |
| An open page notices the end of a trial by itself | `trialPage.test.tsx` | Passed |
| The page of a running trial with samples works in all languages and sizes | `screens.spec.ts` | Passed |
| Without the setting there is no page, no menu entry and no notice | `trialPage.test.tsx` | Passed |
| The removal reads the state again and asks first, says that changes on samples go too, and says what stayed, also after a lost answer | `trialPage.test.tsx`, `trial.spec.ts` | Passed |
| After a read-only end a refused change gives its reason and keeps what was typed, and an access can be closed | `trialPage.test.tsx`, `trial.spec.ts` | Passed |
| Isolation and upgrade | `TrialIsolationTests`, `IsolationCatalogTests`, `UpgradeTests.TheTrialMigrationLeavesNothingBehindAndRunsAgain` | Passed |

## M2, gallery of ready forms

`Written` means that the tests are written and wait for their first green run.

| Requirement | Tests | State |
| --- | --- | --- |
| A05-T: a ready form that changes in a later version of the application leaves the copy and its published version as they are | `ProcedureGalleryTests.ALaterVersionOfAReadyFormChangesNoCopy` | Passed |
| A15-T: two forms with the same title can be told apart | `ProcedureGalleryTests.TwoFormsWithTheSameTitleCanBeToldApart`, `ProcedureGalleryTests.FormsWithTheSameTitleDifferInCodeSubSectorAndDescription` | Passed |
| A15-T: a copy carries only the form, no file, signature or person | `ProcedureGalleryTests.ACopyCarriesOnlyTheForm` | Passed |
| Every ready form passes the check of the publishing in every language, with a code of its own and inside the limits | `ProcedureGalleryTests.EveryFormPassesTheCheckOfThePublishing`, `ProcedureGalleryTests.ThereAreFormsWithCodesOfTheirOwn`, `ProcedureGalleryTests.EveryLanguageHasTheSameFields`, `ProcedureGalleryTests.AFileNeedsExactlyTheTextsThatItUses` | Passed |
| An unsafe answer in a ready form has a consequence, and every form can be finished honestly when the machine does not run | `ReadyFormAnswerTests.AnUnsafeAnswerHasAConsequence`, `ReadyFormAnswerTests.AFaultAtStandstillEndsTheWayToTheChecksInMotion`, `ReadyFormAnswerTests.NobodyWorksOnAMachineThatIsNotSecured`, `ReadyFormAnswerTests.AFormCanBeFinishedHonestlyWhenTheMachineDoesNotRun` | Passed |
| Search, marks and suggestions | `ProcedureGalleryTests.TheListIsNarrowedByEveryMark`, `ProcedureGalleryTests.ATitleBringsSuggestions`, `ProcedureGalleryTests.TheSearchIgnoresCaseAndAccents`, `ProcedureGalleryTests.ATitleSuggestsTheBestMatchFirst` | Passed |
| A preview stores nothing | `ProcedureGalleryTests.APreviewFollowsTheRulesAndStoresNothing` | Passed |
| A copy is a draft that can be published and names its origin, and a repeated request makes one | `ProcedureGalleryTests.ACopyIsADraftOfTheOrganizationInTheChosenLanguage`, `ProcedureGalleryTests.ARepeatedRequestMakesOneCopy`, `ProcedureGalleryTests.OnlyADirectCopyNamesTheReadyForm` | Passed |
| Whoever reads the library reads the gallery, whoever writes it copies | `ProcedureGalleryTests.WhoeverReadsTheLibraryReadsTheGallery`, `ProcedureGalleryTests.OnlyWhoeverWritesTheLibraryCopies`, `ProcedureGalleryTests.TheRightIsCheckedBeforeTheFormAndTheAnswersOfAPreview`, `CrossingRequestTests.NobodyReachesTheGalleryThroughAnotherOrganization` | Passed |
| Search, marks, language and page stand in the address, and the way back shows the same list | `gallery.test.tsx`, `gallery.spec.ts` | Passed |
| The list tells two forms with the same title apart by code, sub sector and description | `gallery.test.tsx` | Passed |
| A form is shown with all its questions and its preview in the chosen language, and nothing is stored | `gallery.test.tsx`, `gallery.spec.ts` | Passed |
| A copy sends the version that was shown, keeps its key for a repeat and leads to the draft | `gallery.test.tsx`, `gallery.spec.ts` | Passed |
| A newer form is shown before a second try, and only whoever writes the library sees the button | `gallery.test.tsx` | Passed |
| The library leads to the ready forms, suggests them for a title and names the origin of a copy | `gallery.test.tsx` | Passed |
| The texts of a form carry its language for a screen reader, and those of the interface do not | `gallery.test.tsx` | Passed |
| A precaution that was not taken needs a reason, and nobody checks a pump in a pit without measured air | `ReadyFormAnswerTests.APrecautionThatWasNotTakenNeedsAReason`, `ReadyFormAnswerTests.NobodyChecksThePumpInAPitWithoutMeasuredAir`, `ReadyFormAnswerTests.ThePersonIsToldToCompareTheDate` | Passed |

## WB2, approval and routing of requests

| Requirement | Tests | State |
| --- | --- | --- |
| WB2-T: two terminals of one category can go to different teams | `RequestRoutingTests.TwoTerminalsOfOneCategoryGoToDifferentTeams` | Passed |
| WB2-T: two decisions about one request at the same moment give one result | `ApprovalStepTests.TwoDecisionsAtTheSameMomentGiveOneResult` | Passed |
| WB2-T: nobody begins the work while an approval is open | `ApprovalStepTests.NobodyWorksBeforeTheLastApproval`, `approvalSteps.test.tsx` | Passed |
| WB2-T: the open steps of an approver who left can be passed on | `ApprovalStepTests.AStepOfSomebodyWhoLeftCanBePassedOn`, `approvalSteps.test.tsx` | Passed |
| WB2-T: the number of a device in another facility tells nothing about it | `RequestRoutingTests.AnAssetOfAnotherFacilityTellsNothing` | Passed |
| Rules that contradict each other are not published, and a published version stays as it is | `RequestRoutingTests.ContradictingRulesAreNotPublished`, `RequestRoutingTests.ADraftChangesAndAPublishedVersionDoesNot`, `RequestRoutingTests.ARulePublishedMeanwhileDoesNotChangeTheRequest` | Passed |
| The preview picks the rule that the request gets | `RequestRoutingTests.ThePreviewAndTheRequestPickTheSameRule`, `requestRouting.test.tsx` | Passed |
| The rules are written with the keyboard and on a phone | `requestRouting.test.tsx`, `routing.spec.ts` | Passed |

## M3, pages of inspections

| Behavior | Tests | State |
| --- | --- | --- |
| A mark of a question is set in the editor, and a fault of it stands at its field | `procedureEditor.test.tsx` | Passed |
| The list keeps its filters in the address, and planners and technicians are offered a new inspection | `inspections.test.tsx` | Passed |
| A technician begins an inspection for themself, without the library and without naming a person | `inspections.test.tsx` | Passed |
| An inspection without a work order starts once, also when the answer of the server is lost | `inspections.test.tsx` | Passed |
| One answer is saved at a time with the version that is shown, and typing waits for a pause | `answerQueue.test.ts` | Passed |
| A lost connection says that the answer is not saved, and the same key goes with the next attempt | `answerQueue.test.ts`, `fillInspection.test.tsx`, `inspections.spec.ts` | Passed |
| A conflict shows both answers, and the person chooses | `answerQueue.test.ts`, `fillInspection.test.tsx` | Passed |
| A file that is sent again after a lost answer makes no second piece of evidence | `evidenceOfInspection.test.tsx` | Passed |
| The position is read only after a press, and there is a way on without it | `evidenceOfInspection.test.tsx` | Passed |
| A signature sends role, declaration and the version of the answers, and an ended one stays visible | `evidenceOfInspection.test.tsx` | Passed |
| What is missing leads to its question, and the reasons of the server are shown in plain words | `handIn.test.tsx`, `inspections.spec.ts` | Passed |
| A finished inspection shows its result, and a planner cancels an open one with a reason | `handIn.test.tsx` | Passed |
| The marks of a photo are kept as data beside the copy, are read in words, and a second try sends only them | `evidenceOfInspection.test.tsx`, `evidence.test.ts` | Passed |
| The print is in the chosen language, and a service that is away is named | `printInspection.test.tsx` | Passed |
| Only the next checkpoint of a round can begin, and the way leads back into the round | `rounds.test.tsx`, `inspections.spec.ts` | Passed |
| A checkpoint without an inspection needs a kind and a reason | `rounds.test.tsx`, `inspections.spec.ts` | Passed |
| A round without a counted checkpoint says that it has no score, and a missed one that it cannot begin | `rounds.test.tsx` | Passed |
| A program needs a checkpoint, keeps their order, and shows a fault at its checkpoint | `programs.test.tsx` | Passed |
| A round by hand starts once, also when the answer of the server is lost | `programs.test.tsx` | Passed |
| The weekly history says each week in numbers, by site, team or program | `history.test.tsx` | Passed |
| The work shows its inspection, and planners read when work was handed in without one | `workInspection.test.tsx` | Passed |

## WB3, field rules by type of work

`Written` means that the tests are written and wait for their first green run.

| Requirement | Tests | State |
| --- | --- | --- |
| WB3-T: at a border of 300 m, 100 m is accepted, 450 m refused, and 295 m with ±20 m uncertain | `PlaceDistanceTests.TheCircleOfAccuracyDecidesAtTheBorder`, `FieldRulePlaceTests.TheServerDecidesAboutTheBorder`, `conditions.test.tsx`, `fieldRules.spec.ts` | Passed |
| WB3-T: a refused camera is never a success | `FieldRuleEvidenceTests.OnlyAPictureFromTheCameraIsALivePictureAndItsSourceIsNotProven`, `conditions.test.tsx`, `fieldRules.spec.ts` | Passed |
| WB3-T: work is not closed until the unit of pressure, temperature or acidity is confirmed | `FieldRuleMeasurementTests.EveryQuantityWaitsForItsConfirmedUnit`, `FieldRuleStageTests.WorkCannotBeClosedUntilTheUnitIsConfirmed`, `conditions.test.tsx` | Passed |
| WB3-T: a measurement outside of its limits becomes one finding for each condition, and whoever measured never verifies it | `MeasurementFindingTests.EveryConditionHasOneFindingAlsoAtTheSameTime`, `MeasurementFindingTests.WhoeverMeasuredNeverVerifies`, `MeasurementFindingTests.AValueInsideTheLimitsIsNotedAndClosesNothing`, `findings.test.tsx` | Passed |
| WB3-T: nobody takes the rules off the own work by changing its type | `FieldRuleExceptionTests.NobodyTakesTheRulesOffTheOwnWorkByChangingItsType`, `FieldRuleExceptionTests.AnotherTypeBringsItsRulesAndTheHistoryNamesThem` | Passed |
| WB3-T: a check of the place counts only for the asset it was measured at | `FieldRulePlaceTests.ACheckCountsOnlyForTheAssetItWasMeasuredAt` | Passed |
| WB3-T: a signature is no evidence of the work | `FieldRuleEvidenceTests.ASignatureIsNoEvidence`, `FieldRuleEvidenceTests.ASignatureIsNotThePhotoOfTheCategory`, `FieldRuleEvidenceTests.OneFileIsNotTheLivePictureAndTheSignature` | Passed |
| WB3-T: a service level of 60 minutes at its limit and one minute later | `SlaTests.WorkOfSixtyMinutesIsLateFromTheFirstExceededMinute`, `SlaTests.ClosingAtTheTargetIsInTimeAndAMinuteLaterIsNot`, `EscalationTests.ALevelComesAtItsShareOfSixtyMinutes` | Reused |
| Conditions for new work, start, step and hand-in | `FieldRuleStageTests`, `requests.test.tsx`, `workOrders.test.tsx`, `conditions.test.tsx` | Passed |
| Teams, departments or one person | `FieldRuleStageTests.OnlyTheAllowedGroupStarts`, `FieldRuleStageTests.OnlyTheAuthorizedPersonStarts`, `conditions.test.tsx` | Passed |
| Evidence, sound, signature, reading and watching | `FieldRuleEvidenceTests`, `FieldRuleStageTests.ADeclarationOfAnotherPersonDoesNotCount`, `conditions.test.tsx`, `fieldRules.spec.ts` | Passed |
| The solution has its length | `FieldRuleStageTests.TheSolutionNoteHasItsLength`, `conditions.test.tsx` | Passed |
| A picture from the gallery does not count as a live one, and the source of a picture is named as not proven | `FieldRuleEvidenceTests.OnlyAPictureFromTheCameraIsALivePictureAndItsSourceIsNotProven`, `conditions.test.tsx` | Passed |
| Without a rule nothing changes | `FieldRuleStageTests.WithoutARuleNothingChanges`, `conditions.test.tsx`, `field.test.tsx` | Passed |
| The place is measured only at the action, and work without a rule asks for none | `FieldRulePlaceTests.NobodyAsksForAPositionWithoutARule`, `conditions.test.tsx`, `requests.test.tsx`, `workOrders.test.tsx`, `fieldRules.spec.ts` | Passed |
| An uncertain place is measured again or reviewed | `FieldRulePlaceTests.APlannerDecidesAboutAnUncertainPlace`, `FieldRulePlaceTests.ARefusedReviewLeavesOnlyAnotherMeasurement`, `conditions.test.tsx` | Passed |
| A condition is left out only with an exception, a right and a reason, and never by the person who does the work | `FieldRuleExceptionTests`, `FieldRulePlaceTests.NobodyReviewsTheOwnPlaceAndNobodyReviewsAnOutsideOne`, `conditions.test.tsx` | Passed |
| An exceeded limit opens one follow-up | `FieldRuleMeasurementTests.AnExceededLimitOpensOneFollowUpAndNotASecond`, `FieldRuleMeasurementTests.MeasurementsAtTheSameTimeOpenOneFollowUp` | Written. The compliance card takes the work from here. |
| Rules that contradict a category are not published | `FieldRuleSetTests.AConflictWithACategoryStopsPublishingAndNamesBoth`, `FieldRuleSetTests.ACategoryThatChangesAfterPublishingIsNamed`, `fieldRules.test.tsx` | Passed |
| Draft, versions and the center of a site or an asset | `FieldRuleSetTests`, `FieldRulePlaceTests.ManagersKeepTheCenter`, `fieldRules.test.tsx` | Passed |
| Measured places go away after their days | `FieldRulePlaceTests.TheMeasurementGoesAwayAfterItsDaysAndTheOutcomeStays` | Passed |
| Isolation | `FieldRuleIsolationTests`, `IsolationCatalogTests` | Passed |
| Camera, microphone and place only for the own address | `tools/test-deployment.sh` | Passed |

## M7, downtime and reliability

`Written` means that the tests are written and wait for their first green run.

| Requirement | Tests | State |
| --- | --- | --- |
| M7-T: a downtime past midnight is cut to the range, also on a day of a clock change | `ReliabilityTests.ADowntimePastMidnightIsCutToTheDaysOfTheSite`, `ReliabilityFiguresTests.TimeOutsideOfTheRangeIsCut` | Passed |
| M7-T: time that downtimes share is not counted twice | `ReliabilityTests.OverlappingDowntimesCountOnce`, `ReliabilityFiguresTests.TimeThatDowntimesShareCountsOnce` | Passed |
| M7-T: the repair time of the dashboard stays the same | `ReliabilityTests.ADowntimeDoesNotChangeTheRepairTime`, `DashboardTests.TheRepairTimeRunsFromTheBeginningToTheDelivery` | Passed |
| A17-T: maintenance on a running machine adds no downtime | `ReliabilityTests.MaintenanceOnARunningMachineAddsNoDowntime`, `OperatingStateTests.WorkAndDowntimesDoNotChangeTheState` | Passed |
| A17-T: an asset without the day of commissioning has an unknown age | `ReliabilityTests.TheAgeIsUnknownWithoutTheDayOfCommissioning` | Passed |
| The same request twice counts once, and an asset has one open downtime also for requests at the same moment | `DowntimeTests.ARepeatedRequestCountsOnce`, `DowntimeTests.AnAssetHasOneOpenDowntimeAlsoForRequestsAtTheSameMoment` | Passed |
| A planner corrects with a reason, a technician does not, and the history keeps both | `DowntimeTests.APlannerCorrectsWithAReasonAndTheHistoryKeepsBoth`, `DowntimeTests.ATechnicianDoesNotCorrectAndARequesterDoesNotEvenRecord` | Passed |
| The operating state keeps its start, its source and its reason | `OperatingStateTests.AStateKeepsItsStartItsSourceAndItsReason` | Passed |
| Without a record there is no figure | `ReliabilityTests.WithoutARecordThereIsNoFigure`, `reliability.test.tsx` | Passed |
| The times of running and standing are a chart and a table | `stretches.test.ts`, `reliability.test.tsx`, `reliability.spec.ts` | Passed |
| Downtimes are recorded, ended and corrected, and failure modes are kept, in the web app | `reliability.test.tsx`, `reliability.spec.ts`, `screens.spec.ts` | Passed |
| The range begins with the day of commissioning and ends when the asset was taken out of use | `ReliabilityTests.NothingCountsBeforeTheDayOfCommissioning`, `ReliabilityTests.NothingCountsAfterAnAssetWasTakenOutOfUse` | Passed |
| A correction that ends a downtime names who ended it | `DowntimeTests.ACorrectionThatEndsADowntimeNamesWhoEndedIt` | Passed |
| Sensitive work is neither counted nor named for people who do not handle it | `ReliabilityTests.ThePlannedMaintenanceLeavesOutSensitiveWorkOfOthers`, `DowntimeTests.ADowntimeDoesNotNameSensitiveWorkToOthers` | Passed |
| The downtimes stay in reach without the figures, and a refused operating state keeps what was written | `reliability.test.tsx` | Passed |
| Organizations stay apart, and a trial that is over is read-only | `DowntimeIsolationTests`, `DowntimeTests.AnotherOrganizationNeitherSeesNorChangesADowntime`, `DowntimeTrialTests.ATrialThatIsOverReadsAndRecordsNothing` | Passed |

The link from a downtime to a corrective action is a connection point without code and without a test: a corrective action
has no record yet (ADR-0051).

## S7, own roles, names of states and rules

`Written` means that the tests are written and wait for their first green run.

| Requirement | Tests | State |
| --- | --- | --- |
| S7-T: nobody gives a permission that they do not have, also not through a role that is widened later | `RoleProfileTests.NobodyGivesAPermissionThatTheyDoNotHave`, `RoleProfileTests.NobodyWidensARoleThatOthersHave`, `AccessRulesTests` | Written |
| S7-T: an own name of a state changes neither the promise nor the closing rules | `StatusNameTests.AnOwnNameChangesNeitherThePromiseNorTheClosing`, `StatusNameTests.TheExportAndTheFilterKeepTheState` | Written |
| S7-T: the same event and version of a rule run once | `AutomationTests.TheSameEventAndVersionRunOnce` | Written |
| The last administrator stays, and the roles of the app stay as they were | `RoleProfileTests.TheLastAdministratorStays`, `RoleProfileTests.TheRolesOfTheAppStayAsTheyWere` | Written |
| What a rule does starts no other rule | `AutomationTests.WhatARuleDoesStartsNoOtherRule` | Written |
| An action passes the same checks as one of a person, and a refused one stands in the history | `AutomationTests.ARefusedActionStandsInTheHistory`, `AutomationTests.ARuleKeepsToTheTeamsOfASensitiveCategory`, `AutomationTests.ARuleEndsWithTheRightsOfItsPublisher` | Written |
| Assign, tell people and follow-up work | `AutomationTests.ARuleGivesNewWorkToATechnician`, `AutomationTests.AChangeOfTheStateTellsThePlannersOnce`, `AutomationTests.AFollowUpStandsInTheSamePlaceAndNamesItsSource` | Written |
| A trial writes nothing, a published version never changes, and a stopped rule does nothing | `AutomationTests.ATrialAnswersAndWritesNothing`, `AutomationTests.APublishedVersionNeverChanges`, `AutomationTests.AStoppedRuleDoesNothingAndAnOldVersionEnds` | Written |
| Rules, trial, versions, history, own roles and names of states in the web app | `workflows.test.tsx`, `ownRoles.test.tsx`, `workflows.spec.ts`, `screens.spec.ts` | Written |
| Isolation, and a trial that is over is read-only | `IsolationCatalogTests`, `TrialReadOnlyTests` | Written |
| G9-T: a refused permission of the device does not stop an assignment by hand | `LiveBoardTests.ARefusedDevicePermissionDoesNotStopAnAssignmentByHand` | Written, not run yet |
| G9-T: no sample is taken in a break, after the membership or after the shift | `SharingSessionTests.NoSampleIsTakenInABreak`, `SharingSessionTests.NoSampleIsTakenAfterTheMembershipEnded`, `SharingSessionTests.NoSampleIsTakenAfterThePersonLeftTheSite`, `SharingSessionTests.NoSampleIsTakenAfterTheShift`, `SharingRulesTests` | Written, not run yet |
| G9-T: a late point from outside the session is refused | `SharingSessionTests.ALatePointFromOutsideTheSessionIsRefused` | Written, not run yet |
| G9-T: nobody without the right at the site gets the live stream, also not after the right is lost | `LiveBoardTests.OnlyTheOwnPermissionAtTheSiteOpensTheBoardAndTheStream`, `LiveBoardTests.ALostRightEndsTheStream` | Written, not run yet |
| G9-T: a track goes after its retention | `SharingSweepTests.ATrackGoesAfterItsRetention` | Written, not run yet |
| G9: the person sees who looked, personal data is cleared, and a vendor reads nothing | `LiveBoardTests.ThePersonSeesWhoHasLooked`, `PersonalDataTests.ClearingDeletesTheSharedPositionsOfThePerson`, `LocationSharingIsolationTests` | Written, not run yet |
| G9: the organization decides about purpose, audience, sampling and retention in the web app, and withdraws the decision | `sharingPolicy.test.tsx`, `screens.spec.ts` | Written, not run yet |
| G9: a person starts, pauses and stops sharing the own position, with the rules before the button and a sign above every page | `locationSharing.test.tsx`, `screens.spec.ts` | Written, not run yet |
| G9: this browser sends at the pace of the organization, only while the page is visible, keeps nothing and ends at once | `sender.test.tsx` | Written, not run yet |
| G9: a person sees the own sessions, the own track and who looked at it | `history.test.tsx` | Written, not run yet |
| G9: the live board of one site takes the positions off the screen with the connection, the right or the page | `liveBoard.test.tsx`, `liveLocation.spec.ts`, `screens.spec.ts` | Written, not run yet |

## G10, translation of content

`Written` means that the tests are written and wait for their first green run. Messages (S5) and work permits (G7)
are not translated yet.

| Requirement | Tests | State |
| --- | --- | --- |
| G10-T: work written in Turkish appears in English to an English reader, and the original stays | `TranslationTests.WorkWrittenInTurkishIsReadInEnglish` | Written |
| G10-T: a changed source or glossary makes the old translation invalid | `TranslationTests.AChangedSourceMakesTheOldTranslationInvalid`, `TranslationTests.ANewGlossaryVersionTranslatesAgain` | Written |
| G10-T: part codes, names, units and numbers stay as they are | `ProtectedTextTests`, `TranslationTests.CodesNamesUnitsAndNumbersStayAndDoNotLeave`, `TranslationTests.ATranslationThatLostANumberIsRefused`, `TranslationTests.ASignThatTheServerPutsBeforeANumberIsRefused` | Written |
| No person of a vendor reaches a translation, a glossary or the settings, also not past the API | `VendorIsolationTests.TheDatabaseKeepsTranslationsFromEveryVendor`, `VendorEndpointTests.EveryOtherEndpointRefusesAPersonOfAVendor` | Written |
| G10-T: who loses the right to the source loses the translation | `TranslationTests.ALostRightClosesTheStoredTranslationToo` | Written |
| G10-T: a safety instruction in translation counts only after a person approved exactly that version | `TranslationSafetyTests.ASafetyInstructionCountsOnlyAfterAPersonApprovedIt`, `TranslationSafetyTests.AnApprovalIsForExactlyOneSourceVersion` | Written |
| Sensitive categories, incidents and hidden work are not sent without a permission | `TranslationSafetyTests.ASensitiveCategoryIsSentOnlyWithThePermission`, `TranslationSafetyTests.AnIncidentIsSentOnlyWithThePermission`, `TranslationSafetyTests.WorkThatALimitHidesIsSentOnlyWithThePermission` | Written |
| A failure keeps the original, ends after three calls and can be tried again | `TranslationTests.AFailureKeepsTheOriginalAndCanBeTriedAgain` | Written |
| The address passes the guard for outbound calls, and the key never comes back | `TranslationSettingsTests.TheAddressPassesTheGuardForOutboundCalls`, `TranslationSettingsTests.TheKeyIsEncryptedAndNeverComesBack`, `LibreTranslateProviderTests` | Written |
| Clearing a person and removing samples also remove the translations | `PersonalDataTests.ClearingRemovesTheTranslationsOfWhatThePersonWrote`, `PersonalDataTests.ClearingRemovesTheTranslationsOfAnEarlierRound`, `TranslationSafetyTests.RemovedSamplesLeaveNoTranslation` | Written |
| After a trial that leaves people reading only, stored translations are read and no text is sent | `TranslationTrialTests` | Written |
| A person approves or corrects a translation beside its original, and a changed number is refused at its field | `reviewTranslations.test.tsx` | Written |
| Requests, work, reports and comments show the translation with its label and the original, and hide it after an error, a lost connection or a change | `translatedText.test.tsx` | Written |
| A refused retry says why, and a review keeps the typed text through a lost connection | `translatedText.test.tsx`, `reviewTranslations.test.tsx` | Written |
| The list of templates shows their names in the language of the reader | `templates.test.tsx` | Written |
| The questions of a published procedure are shown in translation only after an approval, and the page says so | `translatedProcedure.test.tsx` | Written |
| Who fills in an inspection reads questions, help texts, choices and follow-up questions in the approved translation, and answers are sent by key | `translatedInspection.test.tsx` | Written, not run yet |
| Who reads an inspection before its start or after its hand-in, or its result, sees the approved translation, and what a person recorded stays original | `translatedInspection.test.tsx` | Written, not run yet |
| The form of an inspection never waits for a translation, and one that arrives keeps what is typed | `translatedInspection.test.tsx` | Written, not run yet |
| The phone preview shows a published version in its approved translation, and a draft as it is written | `procedurePreview.test.tsx` | Written, not run yet |
| Open: procedures in an inspection that is only read, translations of messages (S5) and of work permits (G7) | None yet | Planned |
| What is deleted or changed during the call is not stored | `TranslationTests.WhatChangesDuringTheCallIsNotStored`, `TranslationTests.ADeletedTranslationIsNotSent` | Written |
| One sensitive use keeps an instruction or a template inside | `TranslationSafetyTests.AnInstructionOfASensitiveCategoryIsSentOnlyWithThePermission`, `TranslationSafetyTests.AnInstructionThatBecomesSensitiveWhileItWaitsIsNotSent`, `TranslationSafetyTests.EachUseForAnIncidentKeepsTheInstruction`, `TranslationSafetyTests.ALastControlIsAsSensitiveAsTheWorkThatAsksForIt`, `TranslationSafetyTests.ATemplateOfSensitiveWorkIsSentOnlyWithThePermission` | Written |

## M8, workforce and work schedule

The state changes to Passed with the first green run.

| Requirement | Tests | State |
| --- | --- | --- |
| M8-T: of two overlapping bookings for one person only one is stored | `BookingTests.OfTwoOverlappingBookingsAtTheSameMomentOneIsStored`, `WorkforceIsolationTests.TheDatabaseRefusesASecondBookingAtTheSameTime` | Passed |
| M8-T: a proposal does not change the present assignment | `DispatchTests.AProposalChangesNothing`, `workSchedule.test.tsx` | Passed |
| M8-T: postponed and cancelled work gives its time back | `CapacityTests.PostponedAndCancelledWorkGivesItsTimeBack` | Passed |
| M8: work of a person who is no longer a technician goes back to the pool | `CapacityTests.WorkOfAPersonWhoIsNoLongerATechnicianGoesBackToThePool`, `CapacityTests.ARoleThatEndsInOneSiteLeavesTheTimeInTheOther` | Passed |
| M8-E: a freer person without the skill is not chosen, and the order of candidates is always the same | `AutomaticAssignmentTests.TheFreerPersonWithoutTheSkillIsNotChosen`, `CandidateOrderTests` | Passed |
| M8-E: without a candidate the work stays open and a warning is visible | `AutomaticAssignmentTests.WithoutACandidateTheWorkStaysAndSaysWhy`, `workSchedule.test.tsx` | Passed |
| M8-E: what a person assigned by hand is not changed | `AutomaticAssignmentTests.WhatAPersonDecidedStays` | Passed |
| A08-T: a night shift that passes midnight is one shift | `ShiftTimesTests.AShiftThatPassesMidnightIsOneShift`, `CapacityTests.ANightShiftIsOneShift`, `schedule.test.ts`, `workSchedule.test.tsx` | Passed |
| A08-T: a team that does not fit is refused, and state and recorded times stay | `ShiftHandoverTests.ATeamThatDoesNotFitIsRefused`, `ShiftHandoverTests.TheRecordAndItsTimesStay` | Passed |
| A08: a handover needs a reason, and the load of both shifts is shown before | `ShiftHandoverTests.AHandoverNeedsAReasonAndAnotherShift`, `workSchedule.test.tsx` | Passed |
| A32-T: of two moves the first stays, and the other person sees the current row | `BookingTests.OfTwoMovesTheFirstStays`, `workSchedule.test.tsx` | Passed |
| A32-T: a failed move goes back with its reason | `workSchedule.test.tsx`, `workforce.spec.ts` | Passed |
| A32: work is moved with the keyboard only, at 320 px, and its state stays | `BookingTests.AMoveDoesNotChangeTheStateOfTheWork`, `workforce.spec.ts` | Passed |
| E04-T: one conflict does not stop the others, and its reason stays | `DispatchTests.OneConflictDoesNotStopTheOthers`, `workSchedule.test.tsx`, `workforce.spec.ts` | Passed |
| E04-T: a repeat does nothing twice | `DispatchTests.ARepeatChangesNothingTwice` | Passed |
| U01, U02: work moves in the calendar, and the filters stay between people and states | `CapacityTests.TheFiltersNameTheTeamTheDepartmentAndThePerson`, `workSchedule.test.tsx` | Passed |
| M8: sensitive work shows in no pool and no calendar outside of its teams, only their people get it, and a booking ends when its person may not have the work | `SensitiveScheduleTests` | Passed |
| People, shifts, skills and the assignment help of a site are kept on their page | `WorkforceTests`, `workforce.test.tsx` | Passed |

## M9, field service

The state changes to Passed with the first green run.

| Requirement | Tests | State |
| --- | --- | --- |
| M9-T: a refused place does not block the record of the service | `VisitTests.AVisitWithoutAPositionArrivesAndFinishes`, `visits.test.tsx`, `fieldService.spec.ts` | Passed |
| M9-T: the call centre sees only the sites that it may see | `ServiceCallTests.ThePlannerOfOneSiteSeesOnlyItsCalls`, `FieldServiceIsolationTests.TheApiOfAnotherOrganizationKnowsNeitherTheCallNorTheVisit`, `calls.test.tsx` | Passed |
| M9-T: the end of a visit does not skip the approval of the work | `VisitTests.FinishingAVisitLeavesTheWorkAndItsReviewAlone`, `visits.test.tsx` | Passed |
| M9-E: the way from the list into work and back keeps filter and page | `calls.test.tsx`, `visits.test.tsx` | Passed |
| M9-E: reopened work does not reset the old timer | `CallCentreTests.ReopeningKeepsTheOldTime`, `CallCentreTests.TheDispatcherHoldsAndContinuesWithoutTouchingTheOldTime`, `calls.test.tsx` | Passed |
| M9-E: no list, report or file shows a telephone number | `CallCentreTests.TheTelephoneNumberStandsInNoListReportOrExport`, `ServiceCallTests.OnlyThePlannerReadsTheTelephoneNumber`, `calls.test.tsx` | Passed |
| E05-T: the list works without a place and without a map service | `FieldDayTests.TheDayWorksWithoutAPositionAndAMap`, `visits.test.tsx` | Passed |
| E05-T: an old place is never shown as the present one | `FieldDayTests.AnOldPositionSaysHowOldItIs`, `visits.test.tsx` | Passed |
| E05-T: no tracking starts by itself | `VisitTests.EachActionKeepsAtMostOnePosition`, `FieldServiceIsolationTests.ASecondPositionForAnActionIsRefused`, `visits.test.tsx` | Passed |
| M9: work gets a person and a time with the keyboard | `visits.test.tsx`, `fieldService.spec.ts` | Passed |
| M9: a visit that nobody can finish ends with a reason | `VisitClosingTests.APlannerEndsTheVisitOfSomebodyWhoIsGone`, `visits.test.tsx` | Passed |

## Gate of F2, one day of work

The state changes to Passed with the first green run. The browser cannot move the clock of an installation. A round that
is late and the make-up round for a place that was left out are therefore only in the integration test.

| Requirement | Tests | State |
| --- | --- | --- |
| Gate of F2: a plan, a request, an inspection with corrective work and a cleaning round go through one day, and at the end nothing is open or counted twice | `OperationsDayTests`, `day.spec.ts` in `web/live` | Written, not run yet |

## Gate of F3, from a missing part to the figures

The state changes to Passed with the first green run. An installation has no translation provider, its clock cannot be moved
and its consumers cannot be told to run twice. The translation, the planned delivery of a report, the end of a trial and the
second run are therefore only in the integration tests. In the browser the administrator writes and sends the order and
reserves the parts through the API.

| Requirement | Tests | State |
| --- | --- | --- |
| Gate of F3: a part that is short is asked for, ordered, approved, delivered in two parts, used and given back, and stock, costs, budget, views, a saved report and its delivery count each amount once, also after a second run | `SupplyStoryTests.AShortPartIsBoughtUsedAndCountedOnceInEveryPlace`, `supply.spec.ts` in `web/live` | Written, not run yet |
| Gate of F3: a translated text keeps its original and is marked as a translation | `SupplyStoryTests.AShortPartIsBoughtUsedAndCountedOnceInEveryPlace` | Written, not run yet |
| Gate of F3: whoever may not see costs finds no amount on any of these ways | `SupplyStoryTests.WhoMayNotSeeCostsFindsNoAmountOnAnyWay`, `supply.spec.ts` in `web/live` | Written, not run yet |
| Gate of F3: another organization sees nothing of it | `SupplyStoryTests.AnotherOrganizationSeesNothingOfTheStory` | Written, not run yet |
| Gate of F3: what a trial bought and spent stays readable after its end, and nothing is added until it continues | `TrialSupplyTests.WhatATrialBoughtAndSpentIsReadableAfterItsEndAndNothingIsAdded` | Written, not run yet |

## Gate of F4, machines and sensors that report by themselves

The gate asks whether the cards of the phase work together. `MachineDataStoryTests` tells one story of 200 days in one
organization through the API and the real sweeps and consumers. What a single card proves stands in the section of that card.
The screens are shown by the browser tests of the cards, so there is no test of the gate against a running installation.

| Requirement | Tests | State |
| --- | --- | --- |
| Samples and machine codes come with their own keys. The same delivery twice, a wrong unit, an unknown channel, a late code and an end without a start change no figure; a person closes what waits | `MachineDataStoryTests` | Written, not run yet |
| A confirmed code opens one downtime and one piece of work, and its end closes it | `MachineDataStoryTests` | Written, not run yet |
| A sensor that moves leaves its earlier values with the first machine. A gap is told apart and is never zero, also after the samples became sums | `MachineDataStoryTests` | Written, not run yet |
| The proposal for the plan counts exactly the stops of the machine and changes nothing by itself | `MachineDataStoryTests` | Written, not run yet |
| A draft changes nothing until a person accepts it, a rejected one changes nothing, a broken or late server leaves the work usable and is named, a function that is off asks nobody | `MachineDataStoryTests` with a fake server | Written, not run yet |
| Another organization reads and changes nothing of it, and its machine with the same name gets no message of the first one | `MachineDataStoryTests` | Written, not run yet |
| Twelve channels with a value a minute for 90 days: the report of a week has the right figures well inside the time limit of a command. The log names the time and the rows read | `SampleSpeedTests` | Written, not run yet |
| A live pilot with a real sensor, a real outside system and a real model | None | Not done, needs a customer's system |

## M10, operation screens and rights

The tests are written and have not run yet.

| Requirement | Tests | State |
| --- | --- | --- |
| M10-T: a narrower right narrows list, search, counters, files, PDF and export together | `WorkTypeGrantTests.ALimitNarrowsEverythingTogether` | Written, not run yet |
| M10-T: the schedule, calls, their export, visits and the day show hidden work only as busy time, and nobody takes, plans or begins it | `WorkTypeFieldTests` | Written, not run yet |
| M10-T: meters, downtimes, planned maintenance, last controls and cleaning rounds follow the limit | `MeterAccessTests.WorkOutsideTheLimitOfAPersonIsNoWorkOfTheMeterForThem`, `DowntimeTests.ADowntimeDoesNotNameWorkOutsideTheLimit`, `ReliabilityTests.ThePlannedMaintenanceLeavesOutTypesOutsideTheLimit`, `LastControlTests.TheControlFollowsTheLimitOfItsWork`, `LastControlTests.NobodyOutsideTheLimitGetsAControl`, `CleaningFollowUpTests.AFollowUpOutsideTheLimitOfTheReaderIsHidden` | Written, not run yet |
| M10-T: measurements, held batches, results and their links follow the limit | `MeasurementAlarmTests.WorkOutsideTheLimitOfAPersonIsNotShownWithItsMeasurement`, `QualityHoldTests.ACaseDoesNotNameWorkOutsideTheLimitOfTheReader`, `QualityHoldTests.ACaseOfWorkOutsideTheLimitIsHidden`, `QualityHoldTests.NobodyConfirmsAnIsolationWhoseWorkANewLimitHides`, `WorkTypeGrantTests.AFormAndAFindingFollowTheirWork` | Written, not run yet |
| M10-T: a move on the board uses the present transitions, also with the keyboard only | `board.test.tsx`, `workOrders.spec.ts` | Written, not run yet |
| M10-E: work in two groups does not raise the total | `WorkOverviewTests.WorkInTwoGroupsCountsOnce` | Written, not run yet |
| M10-E: priority and delay are not told by colour alone | `board.test.tsx` | Written, not run yet |
| M10-E: a card opens exactly the records that it counted | `WorkOverviewTests.EachFigureOpensItsRecords`, `dashboard.test.tsx` | Written, not run yet |
| A11-T: notification after the first hour, handover after the second, once with two workers | `EscalationHandoverTests.TheFirstLevelTellsAndTheSecondHandsOverOnce`, `escalations.test.tsx` | Written, not run yet |
| A11-T: work finished in between is not handed over | `EscalationHandoverTests.WorkThatWasHandedInStaysWhereItIs` | Written, not run yet |
| E01-T: each of the 22 labels, corrective work counts once, and a safety incident opens no other module | `WorkLabelTests`, `WorkLabelsTests` | Written, not run yet |
| E02-T: a look at a list marks nothing as read, and the first reading of the assigned person is recorded once | `WorkListTests.ALookAtTheListMarksNothingAsRead`, `WorkListTests.TheFirstReadingIsRecordedOnce` | Written, not run yet |
| E03-T: another first day changes the view and leaves the due time | `UserPreferenceTests.AnotherFirstDayLeavesTheDueTimeOfTheSite`, `week.test.ts`, `weekStrip.test.tsx` | Written, not run yet |
| E03-T: without data a target is not reached | `RepairTargetTests.WithoutDataNoTargetIsReached`, `dashboard.test.tsx` | Written, not run yet |
| The week shows what is due and what was finished, and a number opens its records | `WorkOverviewTests.TheWeekShowsWhatIsDueAndWhatWasFinished`, `weekStrip.test.tsx` | Written, not run yet |
| A person keeps, opens, changes and deletes filters, and nobody else sees them | `SavedFilterTests`, `savedFilters.test.tsx`, `workOrders.spec.ts` | Written, not run yet |
| A location is copied with everything below it under new codes, without labels, assets, work and history | `LocationCopyTests`, `LocationCodesTests`, `locations.test.tsx`, `locations.spec.ts` | Written, not run yet |
| Pages: limits by work type | `workTypeLimits.test.tsx`, `members.spec.ts` | Written, not run yet |

## S1, parts and stores

| Requirement | Tests | State |
| --- | --- | --- |
| S1-T: only one of two requests gets the last unit | `WorkPartTests.OnlyOneOfTwoReservationsHoldsTheLastUnit`, `StockLedgerTests.OnlyOneOfTwoTransfersTakesTheLastUnit` | Written, not run yet |
| S1-T: a transfer whose second line fails undoes the first | `StockLedgerTests.ATransferWhoseSecondLineFailsLeavesNothing` | Written, not run yet |
| S1-T: a repeated return does not raise the stock | `WorkPartTests.ARepeatedReturnCountsOnce`, `WorkPartTests.TwoReturnsAtTheSameMomentNeverExceedTheIssue` | Written, not run yet |
| S1-E: a repeated low stock makes one open proposal | `StockProposalTests.ALowStockIsProposedOnceHoweverOftenItIsReported`, `StockProposalTests.TwoWorkersAtTheSameMomentProposeOnce` | Written, not run yet |
| S1-E: an open order that meets the target leaves no second draft | `StockProposalTests.AnOpenOrderThatCoversTheTargetLeavesNothingToPropose` | Written, not run yet |
| U17: transfer between stores | `StockLedgerTests.ATransferWritesTwoLinesWithOneNumber`, `stock.test.tsx`, `parts.spec.ts` | Written, not run yet |
| U18: a proposed order is decided by a person, and nothing is sent | `StockProposalTests.AProposalIsAcceptedOnce`, `StockProposalTests.OnlyWhoeverReceivesGoodsThereDecides`, `stock.test.tsx`, `parts.spec.ts` | Written, not run yet |
| U19: needed, reserved and used belong to the work | `WorkPartTests.NeededReservedAndUsedAreThreeFacts`, `workParts.test.tsx`, `parts.spec.ts` | Written, not run yet |
| E10-T: two parts that look alike can be told apart | `PartCatalogTests.TwoPartsThatLookAlikeCanBeToldApart`, `parts.test.tsx`, `parts.spec.ts` | Written, not run yet |
| E10-T: a scan alone moves nothing | `StockLedgerTests.AScanNeverMovesStock`, `parts.test.tsx`, `parts.spec.ts` | Written, not run yet |
| E10-T: whoever may only look changes no quantity | `StockLedgerTests.EachRoleMovesOnlyWhatItMay`, `parts.test.tsx`, `stock.test.tsx` | Written, not run yet |
| A count that differs needs a reason | `StockLedgerTests.ACountWithADifferenceNeedsAReason`, `stock.test.tsx` | Written, not run yet |
| The stock never tells of hidden sensitive work | `WorkPartTests.TheStockNeverTellsOfHiddenSensitiveWork`, `StockReportTests.TheLedgerInAFileNeverTellsOfHiddenSensitiveWork`, `StockReportTests.SlowPartsNeverTellOfHiddenSensitiveWork`, `stock.test.tsx` | Written, not run yet |
| The stock never tells of work outside a limit by type | `WorkPartTests.TheStockNeverTellsOfWorkOutsideALimitByType`, `StockReportTests.ReportsNeverTellOfWorkOutsideALimitByType` | Written, not run yet |
| Clearing a person keeps the movements of stock without the name | `PersonalDataTests.ClearingKeepsTheMovementsOfStockWithoutTheName` | Written, not run yet |
| A store that fails does not hold up the comparison of the others | `FailingRecordTests.AStoreIsComparedBehindStoresThatFail` | Written, not run yet |

## S2, vendors and outside service

The amounts come from the orders of S3; S4 adds the expenses. Without an order the page of a vendor says that no spending is recorded.

| Requirement | Tests | State |
| --- | --- | --- |
| S2-T: a vendor sees only its own valid job | `VendorPortalTests.APersonSeesOnlyTheJobsOfTheInvitation`, `VendorPortalTests.AJobShowsOnlyWhatAVendorNeeds`, `VendorEndpointTests.EveryOtherEndpointRefusesAPersonOfAVendor`, `vendorPortal.test.tsx`, `vendors.spec.ts` | Written, not run yet |
| S2-T: a vendor sees only a file that was shared on purpose | `VendorPortalTests.OnlyASharedAttachmentGoesOut`, `workVendor.test.tsx` | Written, not run yet |
| S2-T: a cancelled job closes the old address | `VendorClosingTests.ACancelledJobCloses`, `vendorPortal.test.tsx` | Written, not run yet |
| S2-E: two vendors at one site cannot see each other | `VendorIsolationTests.TwoVendorsAtOneSiteDoNotSeeEachOther`, `VendorIsolationTests.TheDatabaseKeepsTheVendorsApartWithoutTheQueries`, `vendors.spec.ts` | Written, not run yet |
| S2-E: nobody writes under a contract that is over | `VendorClosingTests.AContractWhoseLastDayIsOverCloses`, `VendorClosingTests.AContractThatIsEndedCloses`, `vendors.spec.ts` | Written, not run yet |
| S2-E: a vendor cannot change its own rating | `VendorRecordTests.OnlyTheOrganizationRatesAFinishedJobOnce`, `VendorRecordTests.TheDatabaseLetsNobodyChangeARating`, `vendorPortal.test.tsx` | Written, not run yet |
| E11-T: only the amount of an allowed site shows | `VendorRecordTests.TheAmountOfASiteIsAskedOnlyForThoseWhoMaySeeIt`, with a stand-in for the amounts of S3 and S4, `vendors.test.tsx` | Written, not run yet |
| E11-T: a document that ends gives a notice apart from the contract | `VendorNoticeTests.ADocumentAndAContractRemindApartFromEachOther`, `vendors.test.tsx`, `vendorRecords.test.tsx` | Written, not run yet |
| U21: targets of the contract | `VendorRecordTests.TheOverviewCountsJobsAndTargetsOfTheOwnSites`, `vendors.test.tsx`, `vendorRecords.test.tsx` | Written, not run yet |
| U23: a rating belongs to a finished job | `VendorRecordTests.OnlyTheOrganizationRatesAFinishedJobOnce`, `VendorRecordTests.ACancelledJobIsNeverRated`, `workVendor.test.tsx` | Written, not run yet |
| U24: portal for people from outside | `VendorPortalTests.TheVendorTakesAJobThroughAllSteps`, `VendorPortalTests.EvidenceWaitsForTheScanner`, `vendorPortal.test.tsx`, `vendors.spec.ts` | Written, not run yet |
| An ended access or a removed person is out at once | `VendorClosingTests.AnAccessThatIsEndedCloses`, `VendorClosingTests.AnAccessClosesAtItsTime`, `VendorClosingTests.ARemovedMemberIsOut`, `vendorPortal.test.tsx` | Written, not run yet |
| Hidden sensitive work never goes to a vendor | `VendorPortalTests.HiddenWorkIsNeverGivenAway`, `VendorClosingTests.WorkThatBecomesSensitiveCloses` | Written, not run yet |
| M10: the internal note stays out of the portal, and the organization records a service itself | `VendorRecordTests.ANoteOfTheOrganizationStaysOutOfThePortal`, `VendorRecordTests.AJobWithoutThePortalIsRecordedAndCompletedByTheOrganization`, `workVendor.test.tsx` | Written, not run yet |
| Personal data of vendors can be cleared | `VendorRecordTests.TheContactOfAVendorCanBeCleared`, `VendorRecordTests.APersonOfAVendorIsClearedEverywhere`, `vendors.test.tsx` | Written, not run yet |
| Contracts are added, changed and ended early | `vendorRecords.test.tsx`, `vendors.test.tsx` | Written, not run yet |
| Documents are added, renewed and withdrawn, and their file is sent, refused or sent again | `vendorRecords.test.tsx` | Written, not run yet |
| A person is invited for chosen jobs and a limited time, and the access is changed, sent again and ended | `vendors.test.tsx`, `vendorRecords.test.tsx` | Written, not run yet |

## S3, purchasing

The live connection to a supplier is a later card (I1). Until then a purchaser sends an order through the portal, or records the
answer of the vendor.

| Requirement | Tests | State |
| --- | --- | --- |
| S3-T: an order of ten is received with four and six | `PurchaseReceiptTests.FourAndSixFillAnOrderOfTen`, `receipts.test.tsx`, `purchasing.spec.ts` | Written, not run yet |
| S3-T: a repeat of the first receipt leaves four in stock | `PurchaseReceiptTests.ARepeatedReceiptBooksOnce`, `PurchaseReceiptTests.TwoReceiptsAtTheSameMomentBookOnce`, `receipts.test.tsx` | Written, not run yet |
| S3-T: more than ordered and the own approval are refused | `PurchaseReceiptTests.MoreThanOrderedIsRefused`, `receipts.test.tsx`, `PurchaseOrderTests.NobodyApprovesTheOwnOrder`, `orders.test.tsx` | Written, not run yet |
| S3-T: the rest is cancelled for a reason | `PurchaseReceiptTests.TheRestIsCancelledForAReason`, `orders.test.tsx` | Written, not run yet |
| S3-E: a pack of ten for 900 and a single one for 95 show 90 and 95 | `PurchaseOfferTests.PacksAndSinglesAreComparedByTheUnit`, `offers.test.tsx`, `purchasing.spec.ts` | Written, not run yet |
| S3-E: an expired offer cannot be chosen | `PurchaseOfferTests.AnExpiredOfferCannotBeChosen`, `offers.test.tsx` | Written, not run yet |
| S3-E: without a rate, different currencies are not ranked | `PurchaseOfferTests.DifferentCurrenciesAreNotRanked`, `offers.test.tsx` | Written, not run yet |
| A10-T: a technician with the right to request cannot publish an order | `PurchaseRequestTests.ATechnicianRequestsButPublishesNoOrder` | Written, not run yet |
| A10-T: the purchaser of maintenance sees only the own queue | `PurchaseRequestTests.APurchaserSeesOnlyTheOwnQueue`, `requests.test.tsx` | Written, not run yet |
| A10-T: the same shortage is not bought twice | `PurchaseRequestTests.TheSameShortageIsNotBoughtTwice`, `PurchaseRequestTests.TwoRequestsAtTheSameMomentBuyOnce`, `PurchaseRequestTests.OneOrderTakesARequest`, `requests.test.tsx`, `purchasing.spec.ts` | Written, not run yet |
| E12-T: a corrected order keeps the old decision | `PurchaseOrderTests.ARejectedVersionAndItsDecisionStay`, `orders.test.tsx` | Written, not run yet |
| E12-T: an old version receives nothing | `PurchaseReceiptTests.AnOldVersionReceivesNothing` | Written, not run yet |
| E12-T: totals with and without tax agree to the cent | `PurchaseMoneyTests.TotalsWithAndWithoutTaxAgreeToTheCent`, `PurchaseOrderTests.TheTotalsOfAnOrderAreTheSumOfItsLines`, `orders.test.tsx` | Written, not run yet |
| A technician asks for a missing part from the work order, and an accepted proposal leads to its request | `requests.test.tsx`, `stock.test.tsx`, `purchasing.spec.ts` | Written, not run yet |
| A purchaser adds an offer with several prices, and an imported price list leads to the offers | `offers.test.tsx`, `imports.test.tsx` | Written, not run yet |
| An offer or a request becomes a draft, which is submitted, decided, sent and answered on the screen | `orders.test.tsx`, `purchasing.spec.ts` | Written, not run yet |
| A vendor accepts, ships and follows a partial delivery, and reads only what was sent to it | `PurchasePortalTests.AVendorFollowsItsOrder`, `PurchasePortalTests.AVendorSeesNothingOfTheInside`, `PurchasePortalTests.AVendorReadsOnlyWhatWasSentToIt`, `portalOrders.test.tsx`, `purchasing.spec.ts` | Written, not run yet |
| The page of a vendor shows what was really bought, by currency, and no zero when nothing was bought | `PurchaseReceiptTests.TheSpendingCountsWhatStayed`, `vendors.test.tsx` | Written, not run yet |
| The role of the purchaser can be given and tried in the preview of a service | `members.test.tsx`, `requestCatalog.test.tsx` | Written, not run yet |
| A purchase request tells nothing of hidden sensitive work, and a person of a vendor buys for no queue | `PurchaseRequestTests.ARequestNeverTellsOfHiddenSensitiveWork`, `PurchaseIsolationTests.APersonOfAVendorBuysForNoQueue` | Written, not run yet |
| No form of the purchases is sent while a day or a quantity in it cannot be read | `offers.test.tsx`, `requests.test.tsx`, `orders.test.tsx`, `receipts.test.tsx`, `portalOrders.test.tsx` | Written, not run yet |
| S2 and ADR-0054: jobs of other types of work are neither listed, counted nor given away | `VendorRecordTests.TheRecordLeavesOutJobsOfOtherTypesOfWork`, `VendorPortalTests.WorkOfAnotherTypeIsNeverGivenAway`, `VendorPortalTests.AnAccessGetsNoJobOfAnotherType`, `VendorPortalTests.AClosedAccessOpensNoJobOfAnotherTypeAgain` | Written, not run yet |
| S2: a person of a vendor is no candidate in the lists of the organization | `VendorIsolationTests.APersonOfAVendorStandsInNoListAndGetsNothing`, `VendorIsolationTests.ARuleOrAProcedureNamesNobodyOfAVendor` | Written, not run yet |

## D4, regional planning, qualifications and leave

The state changes to Passed with the first green run.

| Requirement | Tests | State |
| --- | --- | --- |
| D4-T: the nearest technician whose qualification ends before the work is not assigned automatically | `RegionalPlanningTests.WhoseQualificationEndsBeforeTheWorkIsNotAssignedAutomatically`, `RegionalPlanningTests.AQualificationThatEndsBeforeTheNextFreeTimeDoesNotCount`, `FieldDayTests.TheNearestPersonWithoutAValidQualificationIsNotProposed`, `QualificationTests.TheQualificationHasToBeValidForTheWholeBooking` | Written, not run yet |
| D4-T: a booking of a person who is busy at the same time conflicts | `QualificationTests.APersonWhoIsBusyAtTheSameTimeGetsNoSecondBooking` | Written, not run yet |
| D4-T: a changed right or leave gives no work to somebody else unseen | `AffectedWorkTests.AChangeLeavesTheWorkWithThePersonAndNamesIt`, `AffectedWorkTests.WorkOfAPersonWithoutTheRightWaitsForThePlanner`, `RegionalPlanningTests.WorkOfAPersonWhoLostTheQualificationIsNotHandedOver` | Written, not run yet |
| D4-T: the planner gets the list of affected work and can assign it again | `AffectedWorkTests.AChangeLeavesTheWorkWithThePersonAndNamesIt`, `AffectedWorkTests.OnlyAPlannerOfTheSiteReadsTheList`, `leave.test.tsx`, `leave.spec.ts` | Written, not run yet |
| D4: only the people of a zone get its work | `ServiceZoneTests`, `zones.test.tsx`, `RegionalPlanningTests.TheFreerPersonOfAnotherZoneIsNotChosen`, `RegionalPlanningTests.WorkInAZoneWithoutPeopleStaysAndSaysWhy` | Written, not run yet |
| D4: a distance names its source and its time | `FieldDayTests.TheDistanceSortsPeopleWhoAreFreeAtTheSameTime`, `calls.test.tsx` | Written, not run yet |
| D4: the document of a qualification is open to the person and the planners only | `QualificationDocumentTests`, `QualificationTests.ATechnicianReadsOnlyTheOwnQualifications`, `qualifications.test.tsx` | Written, not run yet |
| A04-T: the leave of the only qualified person shows the critical work | `LeaveRequestTests.WhenTheOnlyQualifiedPersonAsksTheCriticalWorkIsVisible`, `LeaveRequestTests.ADeputyIsFreeQualifiedAndNotAwayAtTheTime`, `leave.test.tsx`, `leave.spec.ts` | Written, not run yet |
| A04: the look at a leave shows the coming maintenance, without the name of a plan of another site | `LeaveMaintenanceTests` | Written, not run yet |
| A04: planners hear of a request and the person of the decision, without a reason or the work | `LeaveNotificationTests`, `notifications.test.tsx` | Written, not run yet |
| A04: another planner decides about the leave of a planner, while there is one | `LeaveRequestTests.APlannerDecidesAboutTheOwnLeaveOnlyWhenNobodyElseCan` | Written, not run yet |
| A04: a planner cannot go around that with their own absence | `LeaveRequestTests.APlannerWritesTheOwnAbsenceOnlyWhenNobodyElseCan`, `APlannerTakesBackTheOwnApprovedLeaveWithoutAnother`, `leave.test.tsx` | Written, not run yet |
| A04: a look at a year of many plans is limited and says so | `LeaveMaintenanceTests.ALongLeaveReadsTheMostUrgentAndTheFirstPeriodsAndSaysSo`, `ManyRecordsEndTheLookEarlierAndPromiseNothingWrong`, `leave.test.tsx` | Written, not run yet |
| A04-T: a waiting leave does not change the shift | `LeaveRequestTests.AWaitingRequestDoesNotChangeTheShift` | Written, not run yet |
| A04-T: the approval looks at the assigned work again | `LeaveRequestTests.TheApprovalLooksAtTheWorkAgainAndMovesNothing`, `leave.test.tsx`, `leave.spec.ts` | Written, not run yet |
| A04-T: cancelling gives the time back | `LeaveRequestTests.CancellingGivesTheTimeBack`, `leave.test.tsx` | Written, not run yet |
| A04: clearing a person removes the leave, the zones and the qualifications | `PersonalDataTests.ClearingForgetsTheLeaveTheZonesAndTheQualifications` | Written, not run yet |
| D4 with M10: a limit by work type and a zone hold together for a booking and for the candidates | `ServiceZoneTests.ALimitByWorkTypeAndAZoneHoldTogether` | Written |
| D4 with M10: affected work and deputies follow the type, and a planner reads only the own types | `AffectedWorkTests.ALaterLimitByWorkTypeAffectsOnlyTheWorkOfOtherTypes`, `LeaveRequestTests.ADeputyWithALimitTakesOnlyWorkOfItsTypes` | Written |
| A04 with M10: work and maintenance outside the limit of the planner are a time without a name | `LeaveRequestTests.APlannerWithALimitReadsOtherWorkAsATimeWithoutAContent`, `LeaveMaintenanceTests.MaintenanceOutsideTheLimitOfThePlannerIsATimeWithoutAName` | Written |

## S5, messages

The state changes to Passed with the first green run.

| Requirement | Tests | State |
| --- | --- | --- |
| S5-T: the end of a membership or of a department closes the history, the live connection and the files at once | `MessageEndTests` | Written, not run yet |
| S5-T: a repeated send makes no second message | `MessageTests.ARepeatWithTheSameKeyMakesNoSecondMessage`, `MessageTests.TwoRepeatsAtTheSameMomentMakeOneMessage` | Written, not run yet |
| S5-T: after a lost connection the client gets exactly what it has missed | `MessageTests.WhatFollowsANumberIsExactlyWhatWasMissed`, `MessageTests.MessagesOfTheSameMomentLeaveNoGap`, `MessageLiveTests.ANewConnectionBeginsWithEveryPosition` | Written, not run yet |
| S5-T: the comments of work stay separate | `MessageTests.CommentsAndMessagesStayApart` | Written, not run yet |
| A28-T: nobody outside of the organization reaches the internal conversation | `MessageTests.OnlyTheTwoPeopleSeeTheirConversation`, `MessageTests.WhoOnlyAsksHasNoMessages`, `MessageIsolationTests`. The part about prices and orders waits for S2 and S3 | Written, not run yet |
| A31-T: whoever joins a department reads nothing of restricted work, also not in a notification | `MessageTests.ALinkToWorkGivesNoAccess`, `MessageTests.ALimitToKindsOfWorkHidesLinkedWorkAndStopsNoMessage`, `MessageNotificationTests.ANotificationSaysNothingAboutTheMessageOrTheWork` | Written, not run yet |
| A31-T: the live connection of somebody who left is cut | `MessageEndTests.TheEndOfTheMembershipEndsAnOpenConnection`, `MessageEndTests.LeavingTheDepartmentClosesItsConversationOnAnOpenConnection` | Written, not run yet |
| E13-T: a mention in a direct conversation makes one notification | `MessageNotificationTests.AMentionInADirectConversationMakesOneNotification` | Written, not run yet |
| E13-T: without a connection the presence gets old | `MessageLiveTests.WithoutANewSignAPersonIsNotOnlineAnyMore` | Written, not run yet |
| E13-T: without mail the history in the application stays | `MessageNotificationTests.WithoutMailTheNotificationStaysInTheApp` | Written, not run yet |
| E13: the duty comes from shifts and absences, not from the connection | `MessageLiveTests.TheDutyDoesNotFollowTheConnection` | Written, not run yet |
| S5: the text stands in no mail, no event and no log | `MessageNotificationTests.TheTextStandsInNoMailNoEventAndNoLog` | Written, not run yet |
| S5: a photo, a sound or a document goes with a message and opens after the scan, only for the conversation | `MessageFileTests` | Written, not run yet |
| S5: every person chooses which messages they hear of, and mutes a conversation | `MessageNotificationTests.ThePersonChoosesWhichMessagesTheyHearOf`, `MessageNotificationTests.AMutedConversationIsSilent` | Written, not run yet |
| S5: messages stay without the name after personal data was cleared | `MessagePersonalDataTests` | Written, not run yet |
| S5: the list shows what is unread and what is muted, and can be searched; the navigation counts what is unread | `web/src/features/messages/messages.test.tsx` | Written, not run yet |
| S5: a message says whether it is on its way, sent or not sent, and a second try has the same key | `web/src/features/messages/messages.test.tsx` | Written, not run yet |
| S5: mentions, pictures, files and a sound go with a message; the microphone is asked only when a recording begins, and without one the rest works | `web/src/features/messages/messages.test.tsx` | Written, not run yet |
| S5: what the live connection says appears by itself and is read out politely, and a missing connection is said and caught up | `web/src/features/messages/live.test.tsx` | Written, not run yet |
| S5-T: the end of a membership or of a department takes the conversation off the open page | `web/src/features/messages/live.test.tsx`, `web/live/messages.spec.ts` | Written, not run yet |
| A31-T: a link to work that the reader may not see says nothing about it | `web/src/features/messages/messages.test.tsx` | Written, not run yet |
| E13: being online and being on duty are two facts, and the presence is read only while somebody is at the screen | `web/src/features/messages/messages.test.tsx`, `web/src/features/messages/live.test.tsx` | Written, not run yet |
| E13: the choice between all, direct, mentions and nothing, and email apart from it | `web/src/features/notifications/notifications.test.tsx` | Written, not run yet |
| S5: two people exchange messages and a picture on a fresh installation | `web/live/messages.spec.ts` | Written, not run yet |
| S5: the pages fit a narrow screen and are accessible | `web/e2e/screens.spec.ts` | Written, not run yet |
| S5: the gateway allows the microphone and the live connection only for its own pages | `GatewayTests.TheGatewayAllowsTheMicrophoneAndTheLiveConnectionOnlyForItsOwnPages` | Written, not run yet |

## WB4, operation panel

The state changes to Passed with the first green run.

| Requirement | Tests | State |
| --- | --- | --- |
| WB4-T: the cards, the list and the people show the same number for the same filters | `WorkDistributionTests.TheCardsTheListAndThePeopleAgree`, `workBoard.test.tsx` | Written, not run yet |
| WB4-T: a limit by type hides the work and its requests, also in the numbers | `WorkDistributionTests.ALimitByWorkTypeHidesTheWorkFromTheBoard`, `SupportRequestTests.ALimitByWorkTypeHidesTheRequest` | Written, not run yet |
| WB4-T: a card moves with the mouse and with the keyboard through the same dialog, and an old version is refused | `workBoard.test.tsx`, `workforce.spec.ts` | Written, not run yet |
| WB4-T: a request changes nothing, and only an approved handover gives the work to somebody else, once | `SupportRequestTests.TheRequestAloneChangesNothing`, `SupportRequestTests.TwoApprovalsAtTheSameMomentGiveOneResult`, `support.test.tsx` | Written, not run yet |
| WB4-T: a handover keeps the zone, the type of work, the skill, the leave and the limit of the next person | `SupportRequestTests.AHandoverKeepsTheConditionsOfTheWork`, `SupportRequestTests.AHandoverGoesToNobodyWhoseLimitHidesTheWork` | Written, not run yet |
| WB4-T: a page that the menu does not have is closed | `closedPages.test.tsx`, `workforce.spec.ts` | Written, not run yet |

## S4, costs and the life of assets

The state changes to Passed with the first green run.

| Requirement | Tests | State |
| --- | --- | --- |
| S4-T: two filters, one returned, and two hours cost 1,100 | `CostTests.TwoFiltersOneReturnedAndTwoHoursAreElevenHundred` | Written, not run yet |
| S4-T: a new rate does not change the past | `CostTests.ANewRateNeverChangesCountedTime`, `budgets.test.tsx` | Written, not run yet |
| S4-T: nothing moves before both sites accepted | `AssetTransferTests.NothingMovesBeforeBothSitesAccepted`, `AssetTransferTests.TwoDifferentPeopleAcceptEachAtTheirOwnSite`, `transfers.test.tsx` | Written, not run yet |
| S4-E: cost before the move stays at the old site | `AssetTransferTests.CostBeforeTheMoveStaysAtTheOldSite` | Written, not run yet |
| S4-E: a person chooses on a clash of the serial number | `AssetTransferTests.APersonChoosesOnAClashOfTheSerialNumber`, `AssetTransferTests.AClashThatCameAfterTheNewSiteAcceptedStopsTheMove`, `transfers.test.tsx`, `costs.spec.ts` | Written, not run yet |
| S4-E: a calculated value writes no accounting entry | `AssetValueTests.TheCalculationWritesNothing` | Written, not run yet |
| S4: time that ends while a rate is added is counted with it | `CostTests.TimeThatEndsWhileARateIsAddedIsCountedWithIt` | Written, not run yet |
| S4: time that a new limit by type ends is counted | `CostTests.TimeThatANewLimitEndsIsCounted` | Written, not run yet |
| S4: a limit by type hides the cost of other work | `CostAccessTests.ALimitByTypeHidesTheCostOfOtherWork` | Written, not run yet |
| S4: a person of a vendor sees no costs, rates, budgets or moves | `CostAccessTests.APersonOfAVendorSeesNothingOfCostsAndMoves` | Written, not run yet |
| S4: a date or number that cannot be read is not saved | `costs.test.tsx`, `budgets.test.tsx`, `assetLife.test.tsx` | Written, not run yet |
| S4: a sum without labour is never shown as complete | `costs.test.tsx`, `costs.spec.ts` | Written, not run yet |
| S4: an own cost is taken back for a reason | `costs.test.tsx`, `costs.spec.ts` | Written, not run yet |
| S4: a plan of the loss of value is marked as a calculation | `assetLife.test.tsx`, `costs.spec.ts` | Written, not run yet |
| S4: an asset out of use comes back for a reason | `AssetLifeTests`, `assetLife.test.tsx` | Written, not run yet |
| S4: a work order shows time, parts and extra costs as lines of their own | `workCosts.test.tsx` | Written, not run yet |
| S4: a scan of a label leads to history and to new work | `labels.test.tsx` | Written, not run yet |
| S4: planned stands against actual | `BudgetTests.PlannedStandsAgainstActualInItsOwnCurrency`, `budgets.test.tsx`, `costs.spec.ts` | Written, not run yet |
| S4: labour is hidden from whoever may not read its rate | `CostAccessTests.ACostReaderFindsNoLabourInAnyForm`, `CostAccessTests.OneLineThatIsLeftOutMarksTheSum`, `CostAccessTests.ARateOfTheOwnSiteShowsTheLabour` | Written, not run yet |
| S4: a sum tells nothing of hidden work | `CostAccessTests.NoSumTellsOfHiddenWork` | Written, not run yet |
| S4: the vendor of an event needs its own right | `AssetLifeTests.TheVendorNeedsTheRightToSeeVendors`, `AssetLifeTests.AHiddenVendorIsRefusedLikeAnUnknownOne` | Written, not run yet |

## WB5, material and labour before work

| Scenario | Test | State |
| --- | --- | --- |
| WB5-T: the same serial number is not used in two open works | `ScannedPartTests.TheSameSerialIsNotUsedInTwoOpenWorks`, `ScannedPartTests.OfTwoIssuesAtTheSameMomentOneGetsTheSerial` | Written, not run yet |
| WB5-T: an hour and a half at 300 for an hour is 450 | `TimeEntryTests.AnHourAndAHalfAtThreeHundredIsFourHundredFifty` | Written, not run yet |
| WB5-T: time by hand that the timer measured is not written twice | `TimeEntryTests.TimeThatTheTimerMeasuresIsNotWrittenTwice` | Written, not run yet |
| WB5-T: nothing is bought while new work waits for its approval | `WorkMaterialTests.NothingIsBoughtWhileTheApprovalIsPending` | Written, not run yet |
| WB5: a template carries parts, cost, document and vendor into the work | `WorkMaterialTests.ATemplateCarriesPartsCostDocumentAndVendorIntoTheWork`, `WorkMaterialTests.ALaterChangeOfTheTemplateChangesNoWork` | Written, not run yet |
| WB5: the missing quantity is shown, and the start can wait for the parts | `WorkMaterialTests.TheMissingQuantityIsShownAndOnlyOfferedForPurchase`, `WorkMaterialTests.WorkThatAsksForItsPartsStartsOnlyWhenTheyAreThere` | Written, not run yet |
| WB5: an expected cost is never counted | `WorkMaterialTests.AnExpectedCostIsNeverCountedAsACost` | Written, not run yet |
| WB5: a rate is shown only to whoever may read it | `TimeEntryTests.WhoMayNotReadTheRateSeesOnlyTheTime`, `WorkMaterialTests.WhoSeesNoCostsSeesNoExpectedOnes` | Written, not run yet |
| WB5: a scanned code belongs to the reserved part, and a piece comes back once | `ScannedPartTests.OnlyTheCodeOfTheReservedPartTakesIt`, `ScannedPartTests.OnlyAPieceOfTheIssueComesBackAndOnlyOnce` | Written, not run yet |
| WB5: a refusal of a serial number tells nothing of the other use | `ScannedPartTests.WithoutTheRightAUsedSerialAnswersLikeAFreeOne`, `ScannedPartTests.ASerialInUseAtAnUnseenSiteIsRefusedWithoutDetails` | Written, not run yet |
| A07-T: a later rate changes no closed amount | `CostTests.ANewRateNeverChangesCountedTime` | Written, not run yet |
| A07-T: outside hours and their invoice are counted once | `CostTests.OutsideHoursAndTheirInvoiceAreCountedOnce` | Written, not run yet |
| A18-T: two works that need 4 and 6 of 7 miss 3 | `WindowNeedTests.TwoWorksInOneWindowMissTogetherWhatNeitherMissesAlone` | Written, not run yet |
| A18-T: a late delivery is not stock | `WindowNeedTests.ALateDeliveryIsNotStock` | Written, not run yet |
| A33-T: outside the limit only one work follows | `FollowUpWorkTests.OutsideTheLimitOneWorkFollows` | Written, not run yet |
| A33-T: a wrong serial number is refused | `FollowUpWorkTests.AWrongSerialIsRefused` | Written, not run yet |
| A33-T: the need for a service orders nothing | `FollowUpWorkTests.TheNeedForAServiceOrdersNothing` | Written, not run yet |
| A33: a step is confirmed with the document and video of its version, and proves no qualification | `ProcedureReviewTests.TheConfirmationNamesTheDocumentAndTheVideoOfItsVersion`, `ProcedureReviewTests.LookingAtAVideoGivesNoQualification` | Written, not run yet |
| A33: the work that follows tells nothing of a hidden finding or a hidden origin | `FollowUpWorkTests.WhoSeesTheWorkButNotTheFindingLearnsNothingOfIt`, `FollowUpWorkTests.TheAssigneeReadsTheFindingAndNoNumberOfAHiddenWork` | Written, not run yet |
| WB5, screens: a template says what new work needs, and the work shows what is there and what is missing | `templateMaterials.test.tsx`, `workMaterials.test.tsx`, `materials.spec.ts` | Written, not run yet |
| WB5, screens: a part is handed out and comes back with its code and its serial numbers, and its history names the work | `workParts.test.tsx`, `serials.test.tsx`, `materials.spec.ts` | Written, not run yet |
| WB5, screens: the page of a window shows what works need together, and sends no request by itself | `windowNeeds.test.tsx`, `materials.spec.ts` | Written, not run yet |
| WB5, screens: time shows its activity and its cost only with the right, and hours of a vendor are entered once | `field.test.tsx`, `workCosts.test.tsx`, `materials.spec.ts` | Written, not run yet |
| WB5, screens: the look at a manual is confirmed for oneself, and a value outside the range takes a serial number along | `handIn.test.tsx`, `procedureFiles.test.tsx`, `findings.test.tsx`, `inspections.spec.ts` | Written, not run yet |

## WB6, operation views

| Requirement | Tests | State |
| --- | --- | --- |
| WB6-T: four works in two hours are two works an hour, and without time there is no rate | `OperationViewTests.FourWorksInTwoHoursAreTwoWorksAnHour`, `OperationViewTests.WithoutTimeThereIsNoRateAndTheReasonStandsInItsPlace`, `OperationTimeTests` | Written, not run yet |
| WB6-T: a count opens the works behind it, and the list has the same number for the same reader | `OperationAccessTests.EveryCountOpensAsManyWorksForTheSameReader` | Written, not run yet |
| WB6-T: the first and the last day have a time by the clock of the site, and a wrong filter is refused | `OperationViewTests.TheTimeOfDayBelongsToTheSite`, `OperationViewTests.ADayWithAChangeOfTheClockHasAllItsHours`, `OperationAccessTests.AWrongFilterIsRefusedAndNamed`, `WorkPeriodTests` | Written, not run yet |
| WB6-T: costs and persons are checked each on its own | `OperationAccessTests.CostsVendorsPlacesAndPlansEachNeedTheirOwnRight`, `OperationAccessTests.WithoutTheRightToSeePersonsNobodyIsNamedAndNobodyCanBeGuessed`, `OperationAccessTests.WithoutTheRightToSeePersonsAServiceJobShowsNeitherItsArrivalNorItsStart` | Written, not run yet |
| WB6-T: the views are saved views of the reports in the catalogue | `OperationViewTests.TheViewsStandOnReportsOfTheCatalogue` | Written, not run yet |
| A23-T: two people for twenty minutes are forty minutes of labour and twenty of elapsed time, and the waiting is named | `OperationViewTests.TwoPeopleForTwentyMinutesAreFortyMinutesOfLabourAndTwentyOfElapsedTime` | Written, not run yet |
| A23: only like work is compared, and the split by person is no ranking | `OperationViewTests.OnlyLikeWorkIsComparedAndTheMiddleValueCounts`, `OperationViewTests.ThePersonalSplitIsInTheOrderOfTheNamesAndComparesNobodyWithThePlan` | Written, not run yet |
| WB6-T, screens: the list names the views, what each answers, its reports and what is missing | `operationViews.test.tsx`, `screens.spec.ts` | Written, not run yet |
| WB6-T, screens: days, times and every choice stand in the address, and a refused filter is named | `filter.test.tsx`, `operationViews.spec.ts` | Written, not run yet |
| WB6-T, screens: 4 works in 2 hours are 2 an hour, a missing value has its reason, and currencies are not added | `table.test.tsx` | Written, not run yet |
| WB6-T, screens: the drawing and the table of the productivity show the same numbers from one answer | `pivot.test.tsx`, `operationViews.spec.ts` | Written, not run yet |
| WB6-T, screens: a count leads to as many works with the same filter, and back | `works.test.tsx`, `operationViews.spec.ts` | Written, not run yet |
| A23-T, screens: the times stand apart with their explanation, and the split by person is off at first | `times.test.tsx`, `operationViews.spec.ts` | Written, not run yet |
| WB6, screens: the file has the filter of the page and its own language, and one that is too large is refused | `file.test.tsx`, `operationViews.spec.ts` | Written, not run yet |

## S6, reports and own dashboards

The state changes to Passed with the first green run.

| Requirement | Tests | State |
| --- | --- | --- |
| U32 to U35: 44 reports have the known result | `ReportOperationsTests`, `ReportScheduleFigureTests`, `ReportMaintenanceTests`, `ReportReliabilityTests`, `ReportMeterTests`, `ReportRoundTests`, `ReportFindingTests`, `ReportVendorTests`, `ReportStockTests`, `ReportPurchaseTests`, `ReportCostTests` | Written, not run yet |
| S6-T: an own dashboard widens no access | `ReportBoardTests.ASharedDashboardDoesNotWidenWhatItsReaderSees`, `ReportBoardTests.ACardOfASharedDashboardDoesNotNameATeamThatItsReaderMayNotSee` | Written, not run yet |
| S6-T: the right is asked again at the sending and at the download | `ReportScheduleTests.TheRightOfARecipientIsCheckedAgainAtTheSending`, `ReportScheduleTests.ARecipientWhoLostTheRightCannotUseTheOldLink` | Written, not run yet |
| S6-T: a share of nothing says that there is no data | `ReportCatalogueTests.EveryReportWithoutDataSaysSoAndNeverGivesAShareOfZero` | Written, not run yet |
| S6-T: one delivery for each recipient and period | `ReportScheduleTests.OnePeriodGivesOneDeliveryToEachRecipient` | Written, not run yet |
| S6-E: a lost right closes the cards and the link | `ReportBoardTests.ALostRightClosesTheCardsOfAnOwnDashboardAtOnce`, `ReportScheduleTests.ARecipientWhoLostTheRightCannotUseTheOldLink` | Written, not run yet |
| S6-E: PDF, CSV, XLSX, card and detail agree | `ReportConsistencyTests.TheSameFilterGivesTheSameRowsAndTotalInTheDetailTheCardAndEveryFile` | Written, not run yet |
| S6: the catalogue shows every report and says why one cannot be opened | `catalogue.test.tsx` | Written, not run yet |
| S6: a report opens from its address, offers only its own filters and never shows no data as zero | `result.test.tsx`, `catalogue-reports.spec.ts` | Written, not run yet |
| S6: a lost right takes the figures of a card from the page and from the memory of the browser | `dashboards.test.tsx` | Written, not run yet |
| S6: a dashboard is put together with the mouse or the keyboard, and a conflict loses nothing | `editor.test.tsx`, `draft.test.ts`, `dashboard-editor.spec.ts` | Written, not run yet |
| S6-E: a dashboard can be read on a phone | `screens.spec.ts`, `dashboard-editor.spec.ts` | Written, not run yet |
| E14: a report is planned, stopped and started again, and each delivery tells its result | `schedules.test.tsx`, `screens.spec.ts` | Written, not run yet |
| E14: the link in the mail gives the file only after a press, and a closed link does not tell what it held | `reportRun.test.tsx`, `report-run.spec.ts` | Written, not run yet |
| E14-T: two people with different rights get different rows | `ReportScheduleTests.TwoRecipientsWithDifferentRightsGetDifferentRows` | Written, not run yet |
| E14-T: a change of the clock gives one delivery | `ReportScheduleTests.AChangeOfTheClockGivesOneDeliveryForThePeriod`, `ReportCalendarTests.AChangeOfTheClockGivesOneRunForEachDay` | Written, not run yet |
| E14-T: an old link is closed for a recipient without the right | `ReportScheduleTests.ARecipientWhoLostTheRightCannotUseTheOldLink` | Written, not run yet |
| A file names no team that its reader may not see | `ReportFilterNameTests.AFileDoesNotNameATeamOfASiteThatItsReaderMayNotSee`, `ReportScheduleTests.NoAnswerNamesTheTeamOfTheFilter` | Written, not run yet |

## D5, budget of a year and supply of parts

The screens stand in the same table.

| Scenario | Test | State |
| --- | --- | --- |
| D5-T: of 100,000 planned, 30,000 spent and 20,000 ordered leave 50,000 | `BudgetFigureTests.WhatWasOrderedAndIsUsedIsCountedOnce` | Written, not run yet |
| D5-T: as 5,000 of the order are used, what is left stays the same | `BudgetFigureTests.WhatWasOrderedAndIsUsedIsCountedOnce` | Written, not run yet |
| D5-T: an order, its use and its invoice are one expense | `BudgetFigureTests.WhatWasOrderedAndIsUsedIsCountedOnce`, `BudgetFigureTests.TheInvoiceOfAnOrderIsNoSecondExpense` | Written, not run yet |
| D5-T: every three and every four months are compared over the same days | `BudgetScenarioTests.ThreeAndFourMonthsAreComparedOverTheSameDays` | Written, not run yet |
| D5: an approved version never changes | `AnnualBudgetTests.AChangeOfAnApprovedPlanIsANewVersion`, `AnnualBudgetTests.TheDatabaseKeepsAnApprovedVersion` | Written, not run yet |
| D5: a year is spread over its months without losing a cent | `BudgetMathTests.AYearIsSpreadWithoutLosingACent` | Written, not run yet |
| D5: a version tells nothing of sites that the person does not see | `AnnualBudgetTests.AVersionWithoutAnOwnLineIsNotThere`, `AnnualBudgetTests.APersonSeesThePlanOfTheirSites` | Written, not run yet |
| D5: goods that move to another site are bound there, and no transfer changes the total | `BudgetFigureTests.GoodsThatMoveToAnotherSiteAreBoundThere`, `BudgetFigureTests.GoodsOfAHiddenOrderOfAnotherSiteAreNotTold`, `BudgetMathTests.NoTransferChangesTheSum` | Written, not run yet |
| D5: goods that came at the same moment have one order | `BudgetMathTests.GoodsOfTheSameMomentHaveOneOrder` | Written, not run yet |
| D5: a transfer is offered before a purchase | `PartSupplyTests.ATransferIsOfferedBeforeAPurchase`, `PartSupplyTests.WhatAnotherStoreHasIsNotBought` | Written, not run yet |
| D5: imported stock has one source and the time of its last list | `StockSourceTests.OnlyTheNamedSystemChangesTheQuantities`, `StockSourceTests.AListSetsTheBinsAndTheTimeOfTheReconciliation`, `StockSourceTests.AListOfAnotherSystemIsRefused` | Written, not run yet |
| D5, screens: the budgets of the departments stay, and the plans of a year stand beside them | `plans.test.tsx`, `screens.spec.ts` | Written, not run yet |
| D5, screens: a new plan names a month only where one was chosen, and says that other amounts are spread over the year | `plans.test.tsx` | Written, not run yet |
| D5, screens: of 100,000 planned, 30,000 are spent and 20,000 ordered, so 50,000 are available | `figures.test.tsx`, `budgets.spec.ts` | Written, not run yet |
| D5, screens: the drawing and the table show the same numbers by month, kind and site | `figures.test.tsx` | Written, not run yet |
| D5, screens: what the person may not see is not shown with its reason, never as zero, and other currencies are never added | `figures.test.tsx` | Written, not run yet |
| D5, screens: each open commitment leads to its order, page by page | `figures.test.tsx`, `budgets.spec.ts` | Written, not run yet |
| D5, screens: each version can be read with its reason, its dates and its amounts | `versions.test.tsx` | Written, not run yet |
| D5, screens: a draft is changed, a new version asks for its reason, and a draft counts only after a confirmation | `versions.test.tsx` | Written, not run yet |
| D5, screens: when somebody else was faster, nothing that was typed is lost | `versions.test.tsx` | Written, not run yet |
| D5, screens: three and four months between the works of a plan are compared over the same days, and no plan changes | `scenario.test.tsx`, `budgets.spec.ts` | Written, not run yet |
| D5, screens: a part names its stores, vendors, last purchase and movements, and a missing quantity is offered as a transfer before a purchase | `supply.test.tsx`, `parts.spec.ts` | Written, not run yet |
| D5, screens: stock that another system keeps names its source and the time of its last list, and changes only with a list | `sources.test.tsx`, `parts.spec.ts` | Written, not run yet |
| D5, screens: an expense of an order is not entered a second time, and the costs are narrowed to one currency | `costs.test.tsx` | Written, not run yet |

## D6, views from which a manager steps in

| Scenario | Test | State |
| --- | --- | --- |
| D6-T: two reopenings of one work, a planned repeat and a separate fault do not mix | `OperationInterventionTests.ReopeningPlannedRepeatAndNewFaultStayApart` | Written, not run yet |
| D6-T: two sites in two zones each keep their own hours and days | `OperationHourViewTests.EachSiteKeepsItsOwnHours`, `OperationSameSetTests.AFaultBelongsToTheDayOfItsOwnSite` | Written, not run yet |
| D6-T: one page, the table and the file rest on the same works | `OperationSameSetTests.OnePageTheWholeTableAndTheFileHoldTheSameRowsAndTotals`, `OperationAccessTests.EveryCountOpensAsManyWorksForTheSameReader` | Written, not run yet |
| D6: every view can be narrowed on the server, and a wrong filter is refused | `OperationFilterTests.AWrongOrUnfittingFilterIsRefusedInTheViewAndTheFile`, `OperationFilterTests.PriorityAndPersonNarrowEveryFigureTheListAndTheFile` | Written, not run yet |
| D6, V01: the hour of the request stands apart from the hour of the work, beside the capacity of the shift | `OperationHourViewTests.TheHourOfTheRequestStandsApartFromTheHourOfTheWork`, `OperationHourViewTests.TheCapacityCountsAPersonOnceAndNotWhileAway`, `OperationHourViewTests.AShiftWhoseOnlyPersonIsAwayKeepsItsNameAndHasNoCapacity` | Written, not run yet |
| D6, V01: a day that loses an hour has nothing in that hour | `OperationHourViewTests.ADayThatLosesAnHourHasNothingInIt` | Written, not run yet |
| D6, V02: maintenance, measurement, inspection and fault are groups of their own | `OperationInterventionTests.MaintenanceMeasurementInspectionAndFaultAreFourGroupsAtEachPlace` | Written, not run yet |
| D6, V04: the first and the present target and the time that is left stand together | `OperationInterventionTests.ALateWorkShowsItsFirstAndItsPresentTargetWithTheTimeThatIsLeft` | Written, not run yet |
| D6, V05: unknown time never counts as running | `OperationAssetViewTests.RunningPlannedUnplannedAndUnknownTimeStayApart` | Written, not run yet |
| D6, V06: the share of late works names its samples of the time before | `OperationInterventionTests.TheShareOfLateWorksStandsBesideAsManyDaysBeforeWithItsNumberOfWorks` | Written, not run yet |
| D6, V07: prices, use and faults by vendor, and no vendor is held responsible | `OperationSupplyViewTests.VendorsOfAPartShowTheirPricesAndNoneIsHeldResponsible` | Written, not run yet |
| D6, V08: results, critical findings and corrections, and the evidence only with its right | `OperationInspectionViewTests.AnswersResultsAndCorrectionsStandTogetherForEachInspection`, `InspectionEvidenceTests.TheViewOfInspectionsCountsSignaturesAndOnlyTheInspectionShowsThem` | Written, not run yet |
| D6: a row offers the steps that the work itself allows this reader, and the step is checked again | `OperationActionTests.EachStateOffersWhatTheWorkItselfOffersToTheSameReader`, `OperationActionTests.AStepThatTheViewOfferedIsStillRefusedAfterTheWorkChanged` | Written, not run yet |
| D6: sensitive categories and other kinds of work are in no count, row or file | `OperationSameSetTests.ASensitiveCategoryIsInNoCountNoRowAndNoFile`, `OperationSameSetTests.AKindOfWorkThatTheReaderMayNotSeeIsInNoCountNoRowAndNoFile` | Written, not run yet |
| A13-T: the age of a pause grows while the clock of the service level stands | `SlaTests.ThePauseInTheViewGrowsWhileTheClockOfTheServiceLevelStands` | Written, not run yet |
| A13-T: a work that goes on leaves the list | `OperationActionTests.OnlyWhoeverDoesTheWorkGoesOnWithItAndNotBesideAnotherOne`, `OperationPauseTests.WorkThatGoesToSomebodyElseIsNoLongerPaused` | Written, not run yet |
| A21-T: a machine that runs longer is not taken for a worse one, and zero hours give no rate | `OperationSupplyViewTests.AnAssetThatRunsLongerIsNotTakenForAWorseOne` | Written, not run yet |
| D6: the views show their numbers on the page, and a colour never stands alone | `interventions.test.tsx` | Written, not run yet |
| D6: a step from the row keeps filter and page, and a work that no longer belongs leaves the list | `steps.test.tsx`, `interventions.spec.ts` | Written, not run yet |
| D6: when somebody else was first the row is read again, and a lost answer sends the same change once | `steps.test.tsx` | Written, not run yet |
| D6: a card opens the view with its filter, the way back brings the same page, and lost filters are named | `ways.test.tsx`, `interventions.spec.ts` | Written, not run yet |
| D6: the days of a repeated fault are set by the organization, and an unreadable number is not saved | `organization.test.tsx` | Written, not run yet |
| A13-T: a paused work goes on from its row and leaves the list, on a phone too | `steps.test.tsx`, `interventions.spec.ts` | Written, not run yet |
| X1-T: no page, no planned page and no menu entry of an area that is left out, and each menu entry has a page | `scope.test.ts` | Written, not run yet |
| X1-T: no data collection: no path, field, choice, permission, role, table, column or setting of such an area | `ScopeTests` | Written, not run yet |
| X1-T: no outside call: no event of such an area, and only known code opens a connection | `OutboundTests` | Written, not run yet |
| X1-T: the browser calls only its own server | `GatewayTests.TheGatewayAllowsTheMicrophoneAndTheLiveConnectionOnlyForItsOwnPages` | Written, not run yet |

## WB7, costs to a ledger and people from outside

The ledger and the system for people are made up ones for tests. No real product was used. The other parts of the card and the
screens are not built yet.

| Requirement | Tests | State |
| --- | --- | --- |
| A02-T: one of four lines is refused, and only this one goes again | `LedgerLineTests.EveryLineOfTheWorkGetsItsOwnNumber`, `LedgerLineTests.OnlyTheRefusedLineGoesAgain` | Written, not run yet |
| A02-T: a correction in a closed period makes no second expense | `LedgerLineTests.ACorrectionInAClosedPeriodNamesTheFirstLine`, `LedgerLineTests.ACorrectionWaitsUntilTheLedgerHasTheFirstLine`, `LedgerTests.AClosedPeriodTakesOnlyACorrectionOfALineInIt` | Written, not run yet |
| A02: a line is never booked twice, also with two workers or a lost answer | `LedgerLineTests.ALostAnswerBooksNothingTwice`, `LedgerLineTests.TwoWorkersSendALineOnce`, `LedgerLineTests.TwoPeopleWhoSendAtTheSameTimeMakeOneSetOfLines`, `LedgerTests.TheSameLineIsBookedOnce` | Written, not run yet |
| A02: a line without an answer is tried again, then a person looks | `LedgerSweepTests.ALineWithoutAnAnswerGoesAgainUntilAPersonHasToLook` | Written, not run yet |
| A02: costs leave only with the scope, for the sites and by a person who manages costs | `LedgerAccessTests` | Written, not run yet |
| A02: a person sees the lines, sends one again, and sends the costs of a work order | `ledger.test.tsx`, `sendToLedger.test.tsx`, `ledger.spec.ts` | Written, not run yet |
| A27-T: a proof that is out of date stops the automatic assignment | `OutsidePeopleTests.AProofThatIsOutOfDateStopsTheAutomaticAssignment`, `OutsidePeopleTests.AProofFromOutsideCountsOnlyAfterAPlannerAcceptedIt`, `OutsidePlanTests` | Written, not run yet |
| A27-T: a leave that does not fit stops the automatic assignment | `OutsidePeopleTests.ALeaveFromOutsideStopsTheAutomaticAssignment` | Written, not run yet |
| A27-T: the planner sees only the state that planning needs | `OutsidePeopleAccessTests.ThePlannerSeesOnlyWhatPlanningNeeds`, `OutsidePeopleAccessTests.AFieldThatPlanningDoesNotNeedIsRefusedAndKeptNowhere`, `conflicts.test.tsx` | Written, not run yet |
| A27: a conflict waits for a planner and overwrites nothing | `OutsidePeopleTests.APeriodThatDoesNotFitWaitsAndOverwritesNothing`, `OutsidePeopleTests.SomebodyWhoIsThereByTheOutsideSystemStaysAwayInOurPlan` | Written, not run yet |
| A27: a repeated or old message changes nothing | `OutsidePeopleTests.TheSameMessageTwiceAndAnOldOneChangeNothing`, `OutsidePeopleTests.TwoMessagesAtTheSameTimeLeaveOnePeriod` | Written, not run yet |
| A27: scope, site, organization and the match of a person hold | `OutsidePeopleAccessTests` | Written, not run yet |
| A27: somebody away by an outside system is not on duty and shares no position | `SharingSessionTests.AnAbsenceFromAnOutsideSystemEndsIt`, `MessageLiveTests.SomebodyAwayByAnOutsideSystemIsNotOnDuty` | Written, not run yet |
| A27: a number of an outside system is matched with a member | `outsidePeople.test.tsx`, `outside-people.spec.ts` | Written, not run yet |
| A27: a planner sees both sides on the clock of the site and decides | `conflicts.test.tsx`, `outside-people.spec.ts` | Written, not run yet |
| A27: an absence from outside says so where work is planned | `workforce.test.tsx`, `workSchedule.test.tsx`, `visits.test.tsx` | Written, not run yet |
| A30-T: a manual of another model of the same manufacturer never reaches a suggestion | `ManualTests.AManualOfAnotherModelOfTheSameMakerNeverFits`, `ManualSuggestionTests.TheManualOfAnotherModelIsNeverSent`, `ManualCopyTests.AnAssetThatGotAnotherModelMeanwhileGetsNoStep` | Written, not run yet |
| A30-T: a draft from a document that is not in force any more is reviewed before it is published | `ManualReviewTests`, `manualReview.test.tsx`, `manuals.spec.ts` | Written, not run yet |
| WB7-T: an instruction names the manual of the manufacturer, its version, the page and the quote | `ManualSuggestionTests.EachStepNamesTheManualItsVersionThePageAndTheQuote`, `ManualCopyTests.ChosenStepsMakeANewDraftWithTheirSources`. The product does not compare the quote with the PDF and says so. | Written, not run yet |
| WB7-T: without a fitting document no step is made up | `ManualSuggestionTests.WithoutAUsableManualNothingIsSentAndNothingIsKept`, `ManualSuggestionTests.AStepWithoutAPageOrAQuoteOrOutsideTheDocumentIsDropped` | Written, not run yet |
| WB7-T: a person confirms when a picture shows something else than the report | `SuggestionDraftTests.AnObjectThatDiffersFromTheReportNeedsTheWordOfAPerson`, `suggestion.test.tsx` | Written, not run yet |
| A30: a published procedure stays as it is | `ManualCopyTests.AnOpenDraftGetsTheStepsAndThePublishedVersionStays`, `ManualReviewTests.PublishedProceduresAreListedAndStay` | Written, not run yet |
| A30: two editions, two copies, or a publication and a withdrawal at the same time | `ManualTests.OfTwoNewEditionsAtOnceOneWins`, `ManualCopyTests.TwoPersonsWhoCopyAtOnceMakeOneProcedure`, `ManualReviewTests.APublicationAndAWithdrawalAtOnceNeverSkipTheReview` | Written, not run yet |
| A30: a planner keeps the editions of a manual, reads the fitting ones at the asset and copies chosen steps into a draft | `manuals.test.tsx`, `manualSteps.test.tsx`, `manuals.spec.ts` | Written, not run yet |
| A30: the help is off until the organization switches it on | `ManualSuggestionTests.ItIsOffUntilTheOrganizationTurnsItOn`, `AssistanceSettingsTests` | Written, not run yet |

## Planned cards

| Card | Feature | Acceptance ids | State |
| --- | --- | --- | --- |
| M1 (F2) | Maintenance plans and calendar | M1-T, M1-E, A19-T, E09-T, U09, U10, U11, U12 | Passed |
| M2 (F2) | Procedures and form studio | M2-T, M2-E, A05-T, A15-T, E06-T, U25, U29 | Passed |
| D1 (F2) | Work by location and QR code without an asset | D1-T | Passed |
| WB1 (F2) | Service catalog and changing request form | WB1-T, A35-T | Passed |
| WB2 (F2) | Request approval and conditional routing | WB2-T | Passed |
| G4 (F2) | Guest requests without an account | G4-T | Passed |
| M3 (F2) | Inspections and field forms | M3-T, M3-E, A06-T, E07-T, U26, U27, U29, U30 | Passed |
| WB3 (F2) | Field rules by type of work | WB3-T | Passed |
| M4 (F2) | Findings and corrective action | M4-T, M4-E, A03-T, E08-T, U12, U28, U31 | Passed |
| G5 (F2) | Cleaning rounds | G5-T | Passed |
| M5 (F2) | Examination and calibration | M5-T, A16-T | Passed |
| M6 (F2) | Meters and usage based maintenance | M6-T, A26-T, U09 | Passed |
| D2 (F2) | Measurements, reading tasks and alarms | D2-T | Passed |
| D3 (F2) | Inspection results and quality records | D3-T, A12-T | Passed |
| M7 (F2) | Downtime and reliability | M7-T, A17-T | Passed |
| M8 (F2) | Workforce and work schedule | M8-T, M8-E, A08-T, A32-T, E04-T, U01, U02 | Passed |
| M9 (F2) | Field service | M9-T, M9-E, E05-T | Passed |
| M10 (F2) | Operation screens and rights | M10-T, M10-E, A11-T, E01-T, E02-T, E03-T | Tests are written and not run yet |
| D4 (F2) | Regional planning and skills | D4-T, A04-T | Tests are written and not run yet, see the table of D4 |
| WB4 (F2) | Operation panel and navigation by role | WB4-T, A20-T | Written |
| G6 (F2) | Physical security | G6-T | Tests are written and not run yet, see the rows of G6 |
| G7 (F2) | Work permits | G7-T | Tests are written and not run yet, see the rows of G7 |
| G7: a vendor does not begin work that needs a permit, and reads nothing about permits | `VendorPermitTests.AVendorDoesNotBeginWorkThatNeedsAPermit`, `VendorPermitTests.ReturnedWorkOfAVendorDoesNotGoOnWithoutAPermit`, `VendorPermitTests.TheDatabaseHidesEveryPermitFromAVendor` | Written, not run yet |
| G7: the time up to the end of a permit is a cost of labour, and an own role that approves permits is asked | `WorkPermitExpiryTests.TheTimeUpToTheEndOfThePeriodIsACost`, `WorkPermitExpiryTests.AnOwnRoleThatApprovesPermitsIsAsked` | Written, not run yet |
| G8 (F2) | Environmental duties | G8-T: `EnvironmentPeriodTests`, `EnvironmentThresholdTests`, `EnvironmentBreachTests`, `EnvironmentEvidenceTests`; web: `environment.test.tsx`, `obligationSteps.test.tsx`, `evidence.test.tsx`, `notifications.test.tsx`, `environment.spec.ts` | Server part and pages written, not run yet |
| G8: a vendor reads nothing of the environment, own roles decide on limits and hear of a breach, and the worker opens corrective work by the rule | `EnvironmentBreachTests.TheDatabaseHidesTheEnvironmentFromAVendor`, `EnvironmentBreachTests.AnOwnRoleThatPlansHearsOfABreach`, `EnvironmentBreachTests.TheWorkerOpensCorrectiveWorkByTheRule`, `EnvironmentThresholdTests.AnOwnRoleDecidesOnLimitsOnlyWithThePermission` | Written, not run yet |
| G9 (F2) | Continuous location during a shift | G9-T | Server part written, not run yet, see the rows of G9. The pages are open |
| S1 (F3) | Parts and stores | S1-T, S1-E, E10-T, U17, U18, U19 | Written |
| S2 (F3) | Suppliers and outside service | S2-T, S2-E, E11-T, U21, U23, U24 | Written |
| S3 (F3) | Purchasing | S3-T, S3-E, A10-T, E12-T, U18, U20, U22 | Written, not run yet |
| S4 (F3) | Cost and life cycle | S4-T, S4-E, U05, U06, U08 | Written, not run yet |
| WB5 (F3) | Material and labor before work | WB5-T, A07-T, A18-T, A33-T | Written |
| D5 (F3) | Maintenance budget, supply and availability | D5-T | Planned |
| S5 (F3) | Messages | S5-T, A28-T, A31-T, E13-T | Tests are written and not run yet, see the table of S5. A28 waits for S2 and S3 |
| S6 (F3) | Reports and own dashboards | S6-T, S6-E, E14-T, U32, U33, U34, U35, U36 | The server part and the screens are written, not run yet |
| WB6 (F3) | Operation reports | WB6-T, A23-T | Written |
| D6 (F3) | Management view and meaning of reports | D6-T, A13-T, A21-T | Planned |
| S7 (F3) | Own roles, states and rules | S7-T | Written |
| G10 (F3) | Automatic translation of content | G10-T | Written |
| N3 (F3) | Free trial | N3-T | Passed |
| I1 (F4) | Integration center | I1-T, I1-E, A09-T, A14-T, U20, U36 | The server part is written, not run yet. The screens are planned |
| I2 (F4) | Sensors and energy | I2-T, A25-T, U09, U16 | The server part and the screens are written, not run yet |
| I3 (F4) | Assisted work drafts | I3-T, I3-E, A01-T, A22-T, A29-T, U14 | The server part and the screens are written, not run yet. I3-T: `SuggestionTests`, `SuggestionSourceTests`, `SuggestionIsolationTests`, `settings.test.tsx`, `suggestions.test.tsx`, `suggestionDecision.test.tsx`. I3-E and U14: `SuggestionOriginTests`, `suggestion.test.tsx`, `suggestions.test.tsx`, `assistance.spec.ts`. A01-T: `TranscriptTests`, `recording.test.tsx`, `assistance.spec.ts`. A22-T: `SuggestionDraftTests`, `SuggestionAssetTests`, `suggestion.test.tsx`. A29-T: `SuggestionAssetTests`, `suggestion.test.tsx`, `suggestionDecision.test.tsx` |
| WB7 (F4) | Integrations and suggestions with sources | WB7-T, A02-T, A27-T, A30-T | WB7-T: the server part and the screens of the events of machines are written, not run yet. The tests of the server are `MachineEventTests` (order, repeats, a start from before an end that a person gave, spaces around codes and keys), `MachineAlarmTests` (new work for a new stop when the work before is finished or waits for its review, a mark while the alarm is open), `MachineSettingsTests` and `AssetSignalTests` (use of the submeters in 7 days, with their gaps). The tests of the screens are `codes.test.tsx`, `devices.test.tsx`, `events.test.tsx`, `signals.test.tsx`, `reliability.test.tsx`, `connections.test.tsx`, `machines.spec.ts` and `screens.spec.ts`. The server and the screens of A02 and A27 are written, not run yet. The server and the screens of A30 are written, not run yet. The tests of its screens are `manuals.test.tsx`, `manualSteps.test.tsx`, `manualReview.test.tsx`, `suggestion.test.tsx` and `manuals.spec.ts` |
| D7 (F4) | Explanations and drafts from data | D7-T | Written, not run yet: `InsightReadingTests`, `InsightTests`, `InsightProtectionTests`, `InsightRemovalTests`, `newInsight.test.tsx`, `insight.test.tsx`, `insightDecision.test.tsx`, `insightNotes.test.tsx`, `settings.test.tsx`, `insights.spec.ts`, `screens.spec.ts` |
| I4 (F4) | Reliability pilot | I4-T, I4-E, U13, U15 | The server part and the screens are written, not run yet. I4-T: `RiskMethodTests`, `RiskTests`, `IntervalMethodTests`, `IntervalProposalTests`, `ReliabilityIsolationTests`, `VendorIsolationTests`, `risks.test.tsx`, `health.test.tsx`, `intervals.test.tsx`, `intervals.spec.ts`. I4-E: `RiskMethodTests`, `IntervalProposalTests`, `health.test.tsx`, `timeline.test.ts`, `intervals.test.tsx`. Analyses of failures: `FailureAnalysisTests`, `analyses.test.tsx`. Production and effectiveness: `EffectivenessTests`, `production.test.tsx`, `intervals.spec.ts` |
| D8 (F4) | Machine data and prediction pilot | D8-T, A24-T | The server part and the screens are written, not run yet. D8-T: `SensorPlacementTests`, `ConnectionEventTests`, `ConditionPilotTests`, `ReliabilityIsolationTests`, `channels.test.tsx`, `sensors.test.tsx`, `pilots.spec.ts`, `screens.spec.ts`. A24-T: `PilotMethodTests`, `ConditionPilotTests`, `pilots.test.tsx`, `pilots.spec.ts` |
| N1 (F5) | Android and iOS basics | N1-T, E15-T, E16-T, E17-T | Planned |
| N2 (F5) | Offline synchronization | N2-T, E18-T | Planned |
| G11 (F5) | Mobile feature parity | G11-T | Planned |
| X1 | Limits and final acceptance | X1-T | The limits are written, not run yet. The final acceptance is planned |
