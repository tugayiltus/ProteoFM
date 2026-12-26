# WB3: field rules for each type of work, server part

Decision: ADR-0046. Pages are not part of this plan. All tests run on GitHub.

## Requirements and their tests

| Requirement | Test |
| --- | --- |
| Separate conditions for creation, start, step and hand-in | `FieldRuleStageTests` |
| Administrators draft and publish, versions stay | `FieldRuleSetTests` |
| Work keeps the version it was created with | `FieldRuleSetTests.WorkKeepsItsVersion` |
| A conflict with a category stops publishing and names both | `FieldRuleSetTests.AConflictWithACategoryStopsPublishingAndNamesBoth` |
| Allowed groups and one named person | `FieldRuleStageTests` |
| Document read, video watched as declarations | `FieldRuleStageTests` |
| Evidence, sound recording, solution note | `FieldRuleEvidenceTests` |
| Signature of the reporting person | `FieldRuleEvidenceTests` |
| Final measurement with a confirmed unit of pressure, temperature or pH | `FieldRuleEvidenceTests`, `MeasuredUnitsTests` |
| Without a rule, picking a file and typing a code stay possible | `FieldRuleStageTests.WithoutARuleNothingChanges` |
| A picture from the gallery is not a live picture, and the source is not proven | `FieldRuleEvidenceTests` |
| A refused camera permission fulfils nothing | `FieldRuleEvidenceTests` |
| 300 m: 100 m accepted, 450 m refused, 295 m with 20 m accuracy uncertain | `PlaceDistanceTests`, `FieldRulePlaceTests` |
| Distance on the server, time and accuracy kept | `FieldRulePlaceTests` |
| Uncertain: measure again or a review by somebody else | `FieldRulePlaceTests` |
| No position without an active rule | `FieldRulePlaceTests.NobodyAsksForAPositionWithoutARule` |
| Positions end after the chosen days and with the clearing of personal data | `FieldRulePlaceTests`, `PersonalDataTests` |
| Exception by an authorized person with a reason, in the history | `FieldRuleExceptionTests` |
| An exceeded limit opens one follow-up | `FieldRuleEvidenceTests` |
| Service level exactly at the limit and one minute later | `SlaTests`, `EscalationTests` |
| Isolation of the new tables | `FieldRuleIsolationTests`, `IsolationCatalogTests` |
| The upgrade leaves present work alone | `UpgradeTests` |

## Steps

1. Rule sets, versions, conflicts.
2. Persons, declarations and evidence, with the gate at the four points.
3. Live picture.
4. Place, review, storage time.
5. Exceptions.
6. One follow-up for an exceeded limit.
7. Tests of the service level at the limit.
8. Policies, references, texts, then the migration as the last commit.
