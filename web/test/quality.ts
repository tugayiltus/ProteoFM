import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { LEAKING, workOf } from './findings';
import { FAILED } from './inspections';
import { SITE } from './locations';
import { NORTH } from './people';
import { CAUSE, PROCEDURES, PUMP_ROUND } from './procedures';
import { JOB } from './workOrders';

type Schemas = components['schemas'];
type Hold = Schemas['QualityHoldItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;

export const HOLDS = `/orgs/${NORTH.id}/quality-holds`;
export const HOLD_RULE = `${PROCEDURES}/${PUMP_ROUND.id}/hold-rule`;

/** Waits for its isolation, and may already be rejected. */
export const HELD: Hold = {
  id: id('e101'), state: 'Open', facilityId: SITE.id, facilityName: SITE.name, timeZone: 'Europe/Istanbul', inspectionId: FAILED.id,
  product: 'Yoghurt 500 g', batch: 'L-2027-004', isolationWork: workOf(JOB), openedAt: '2027-01-04T10:00:00Z', isolation: null, decision: null,
  mayConfirmIsolation: true, mayDecide: true,
};
/** Stands apart, and somebody else decides about it. */
export const ISOLATED: Hold = {
  ...HELD, id: id('e102'), product: null, batch: 'L-2027-005',
  isolation: { place: 'Cold store, shelf 9', note: 'Taped off.', confirmedByName: 'Can Demir', confirmedAt: '2027-01-04T11:00:00Z' },
  mayConfirmIsolation: false, mayDecide: false,
};
export const REJECTED: Hold = {
  ...ISOLATED, id: id('e103'), state: 'Rejected', batch: null,
  decision: { outcome: 'Rejected', reason: 'Too warm for two hours.', decidedByName: 'Ece Arslan', decidedAt: '2027-01-04T12:00:00Z' },
};
export const HOLD_LIST = [HELD, ISOLATED, REJECTED];

export const holdDetails = (hold: Hold): Schemas['QualityHoldDetails'] => ({
  hold, findings: [LEAKING.item], notice: 'inspection.no_safety_decision',
});

export const RULE: Schemas['HoldRuleItem'] = {
  trigger: 'CriticalOnly', batchFieldId: CAUSE, productFieldId: null, isolationTitle: 'Set the batch apart', version: 2,
};
/** What the server says before anybody has set a rule. */
export const NO_RULE: Schemas['HoldRuleItem'] = { trigger: 'Never', batchFieldId: null, productFieldId: null, isolationTitle: null, version: 0 };

/** Answers for the pages of held batches and for the rule of a procedure. */
export function onQuality(api: FakeApi) {
  api.on({
    [`GET ${HOLDS}`]: (_body, _path, query) => ({ items: HOLD_LIST.filter(({ state }) => state === query?.get('state')), total: 60 }),
    [`GET ${HOLD_RULE}`]: () => RULE,
  });
  for (const hold of HOLD_LIST) {
    api.on({ [`GET ${HOLDS}/${hold.id}`]: () => holdDetails(hold) });
  }
  return api;
}
