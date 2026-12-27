import type { components } from '../src/api/schema';
import { SITE } from './locations';
import { ADA, BORA } from './members';
import { NORTH } from './people';
import { NIGHT } from './teams';
import { INSPECTION, REQUEST_CATEGORIES, WATER, WORK_TYPES } from './workCatalog';
import { DRIP, PUMP_CHECK } from './workOrders';

type Schemas = components['schemas'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;
const work = ({ id: workId, number, title }: Schemas['WorkOrderDetails']) => ({ id: workId, number, title });
const anyWork: Schemas['RuleCondition'] = { facilityId: null, workTypeId: null, categoryId: null, priority: null, status: null, isRequest: null };

/** New water requests of the main site go to the night shift. */
export const WATER_RULE: Schemas['AutomationRuleItem'] = {
  id: id('5701'), name: 'Water at night', publishedNumber: 2, isActive: true, version: 6,
  definition: {
    trigger: 'WorkCreated',
    condition: { ...anyWork, facilityId: SITE.id, categoryId: WATER.id, isRequest: true },
    action: { kind: 'Assign', target: { teamId: NIGHT.id, assigneeId: null }, recipients: null, followUp: null },
  },
};
export const REPORT_RULE: Schemas['AutomationRuleItem'] = {
  id: id('5702'), name: 'Look at it again', publishedNumber: 0, isActive: false, version: 1,
  definition: {
    trigger: 'StatusChanged',
    condition: { ...anyWork, status: 'Closed' },
    action: {
      kind: 'FollowUp', target: null, recipients: null,
      followUp: { title: 'Check once more', description: 'Is it still dry?', workTypeId: INSPECTION.id, priority: 'Low', dueInDays: 7, target: null },
    },
  },
};
export const RULES = [WATER_RULE, REPORT_RULE];

export const VERSIONS: Schemas['AutomationVersionItem'][] = [
  { id: id('5712'), number: 2, name: WATER_RULE.name, definition: WATER_RULE.definition, publishedByName: ADA.displayName, publishedAt: '2026-12-26T09:00:00Z' },
  {
    id: id('5711'), number: 1, name: 'Water', publishedByName: null, publishedAt: '2026-12-20T09:00:00Z',
    definition: { ...WATER_RULE.definition, action: { kind: 'Notify', target: null, recipients: ['Planner'], followUp: null } },
  },
];

export const RUNS: Schemas['RuleRunItem'][] = [
  { id: id('5723'), number: 2, workOrder: work(DRIP), outcome: 'Done', code: null, made: null, createdAt: '2026-12-26T11:00:00Z' },
  { id: id('5722'), number: 2, workOrder: work(PUMP_CHECK), outcome: 'Refused', code: 'work_order.wrong_target', made: null, createdAt: '2026-12-26T10:00:00Z' },
  { id: id('5721'), number: 1, workOrder: null, outcome: 'Refused', code: 'something.new', made: null, createdAt: '2026-12-21T10:00:00Z' },
];

export const TRIAL: Schemas['RuleTrial'] = {
  checked: 60, fitting: 30, items: [{ workOrder: work(DRIP), refusal: null }, { workOrder: work(PUMP_CHECK), refusal: 'automation.booked' }],
};

export const READER: Schemas['RoleProfileItem'] = {
  id: id('5731'), name: 'Reader of reports', permissions: ['ViewWorkOrders', 'ViewReports'], isActive: true, version: 3, members: 2,
};
export const OLD_ROLE: Schemas['RoleProfileItem'] = {
  id: id('5732'), name: 'Night porter', permissions: ['ManageLabels'], isActive: false, version: 2, members: 0,
};
export const PROFILES: Schemas['RoleProfileList'] = {
  items: [READER, OLD_ROLE], offered: ['ViewLocations', 'ViewWorkOrders', 'ViewReports'],
};
export const BORAS_PROFILES: Schemas['MemberProfiles'] = {
  id: BORA.id, version: BORA.version, grants: [{ profileId: READER.id, facilityId: SITE.id }],
};

export const OWN_NAMES: Schemas['StatusNames'][] = [{ status: 'Open', names: { en: 'To plan', tr: 'Planlanacak' } }];

export const RULE_LIST = `/orgs/${NORTH.id}/automation-rules`;
export const PROFILE_LIST = `/orgs/${NORTH.id}/role-profiles`;

/** What the pages for rules, own roles and names of states ask for. */
export const workflowAnswers = () => ({
  [`GET ${RULE_LIST}`]: () => RULES,
  ...Object.fromEntries(RULES.flatMap((rule): [string, () => unknown][] => [
    [`GET ${RULE_LIST}/${rule.id}`, () => rule],
    [`GET ${RULE_LIST}/${rule.id}/versions`, () => (rule === WATER_RULE ? VERSIONS : [])],
    [`GET ${RULE_LIST}/${rule.id}/runs`, () => (rule === WATER_RULE ? { items: RUNS, total: 60 } : { items: [], total: 0 })],
  ])),
  [`POST ${RULE_LIST}/simulate`]: () => TRIAL,
  [`GET ${PROFILE_LIST}`]: () => PROFILES,
  [`GET /orgs/${NORTH.id}/members/${BORA.id}/role-profiles`]: () => BORAS_PROFILES,
  [`GET /orgs/${NORTH.id}/request-categories`]: () => ({ items: REQUEST_CATEGORIES, total: REQUEST_CATEGORIES.length }),
  [`GET /orgs/${NORTH.id}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
});
