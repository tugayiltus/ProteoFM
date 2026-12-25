import type { components } from '../src/api/schema';
import { SITE } from './locations';

type EscalationRuleSetItem = components['schemas']['EscalationRuleSetItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-0000000000${last}`;

export const FOR_ALL: EscalationRuleSetItem = {
  id: id('f5'), facilityId: null, version: 2,
  levels: [{ percent: 80, recipients: ['Assignee'] }, { percent: 100, recipients: ['Planner', 'FacilityAdmin'] }],
};
export const FOR_SITE: EscalationRuleSetItem = {
  id: id('f6'), facilityId: SITE.id, version: 5, levels: [{ percent: 150, recipients: ['OrgAdmin'] }],
};
export const RULE_SETS = [FOR_ALL, FOR_SITE];
