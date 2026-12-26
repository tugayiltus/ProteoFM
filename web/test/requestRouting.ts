import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { SITE } from './locations';
import { ADA, BORA, MEMBERS } from './members';
import { NORTH } from './people';
import { FAULT_TYPE, NO_POWER, POS_ITEM } from './requestCatalog';
import { WAITING } from './requests';
import { DEPARTMENTS, NIGHT, TEAMS } from './teams';
import { WATER } from './workCatalog';

type Schemas = components['schemas'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;

export const EMPTY_RULE: Schemas['RoutingRule'] = {
  id: id('ab00'), name: 'Everything else', order: 3,
  conditions: { facilityId: null, categoryId: null, definitionId: null, assetId: null, departmentId: null, answers: [] },
  result: { target: { assigneeId: null, teamId: null, departmentId: null }, estimateMinutes: null, approvers: [] },
};
export const POWER_RULE: Schemas['RoutingRule'] = {
  id: id('ab01'), name: 'Readers without power', order: 1,
  conditions: {
    ...EMPTY_RULE.conditions, facilityId: SITE.id, categoryId: WATER.id, definitionId: POS_ITEM.id,
    answers: [{ fieldId: FAULT_TYPE.id, optionId: NO_POWER.id, yes: null }],
  },
  result: {
    target: { ...EMPTY_RULE.result.target, teamId: NIGHT.id }, estimateMinutes: 45,
    approvers: [{ approverId: ADA.id, allowedMinutes: 60 }, { approverId: BORA.id, allowedMinutes: null }],
  },
};
export const WATER_RULE: Schemas['RoutingRule'] = {
  ...EMPTY_RULE, id: id('ab02'), name: 'All water', order: 2, conditions: { ...EMPTY_RULE.conditions, categoryId: WATER.id },
};
export const DRAFT_RULES: Schemas['RequestRoutingDraft'] = { rules: [POWER_RULE, WATER_RULE, EMPTY_RULE], publishedNumber: 2, version: 7 };

export const ROUTING = `/orgs/${NORTH.id}/request-routing`;

/** The answers for the pages of the rules. The services need `onCatalogAdministration` too. */
export function onRouting(api: FakeApi) {
  return api.on({
    [`GET ${ROUTING}`]: () => DRAFT_RULES,
    [`GET ${ROUTING}/versions`]: () => ({ items: [{ id: id('ab12'), number: 2, publishedAt: '2026-12-26T09:00:00Z' }], total: 1 }),
    [`GET ${ROUTING}/versions/2`]: () => ({ id: id('ab12'), number: 2, publishedAt: '2026-12-26T09:00:00Z', rules: DRAFT_RULES.rules }),
    [`POST ${ROUTING}/preview`]: () => ({ rule: POWER_RULE }),
    [`GET /orgs/${NORTH.id}/members`]: () => ({ items: MEMBERS, total: MEMBERS.length }),
    [`GET /orgs/${NORTH.id}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
    [`GET /orgs/${NORTH.id}/departments`]: () => ({ items: DEPARTMENTS, total: DEPARTMENTS.length }),
  });
}

/** The first of two approvals. It waits for the person who reads. */
export const OWN_STEP: Schemas['ApprovalStepItem'] = {
  id: id('ab21'), position: 0, approverId: ADA.id, approverName: ADA.displayName, isMine: true, mayDecide: true,
  openedAt: '2026-12-24T09:00:00Z', dueAt: '2026-12-24T10:00:00Z', decidedAt: null, decision: null, reason: null, transfers: [],
};
export const NEXT_STEP: Schemas['ApprovalStepItem'] = {
  ...OWN_STEP, id: id('ab22'), position: 1, approverId: BORA.id, approverName: BORA.displayName, isMine: false, openedAt: null, dueAt: null,
};
export const IN_STEPS: Schemas['ApprovalItem'] = {
  ...WAITING, steps: [OWN_STEP, NEXT_STEP],
  route: { number: 2, ruleId: POWER_RULE.id, ruleName: POWER_RULE.name, target: POWER_RULE.result.target, estimateMinutes: 45 },
};
