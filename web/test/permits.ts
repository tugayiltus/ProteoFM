import type { components } from '../src/api/schema';
import type { FakeApi, Handler, Reply } from './fakeApi';
import { PHOTO } from './files';
import { NORTH } from './people';
import { INSPECTION, WATER } from './workCatalog';
import { CAN, ECE, PUMP_CHECK } from './workOrders';
import { ELECTRICAL } from './workforce';

type Schemas = components['schemas'];
type Permit = Schemas['WorkPermitDetails'];
type TypePage = Schemas['WorkPermitTypeDetails'];

const id = (last: string) => `0199b3a0-0000-7000-8000-0000000007${last}`;
const NOW = '2027-01-04T06:10:00Z';
const ADA = 'Ada Yılmaz';

export const PERMITS = `/orgs/${NORTH.id}/work-permits`;
export const PERMIT_TYPES = `/orgs/${NORTH.id}/work-permit-types`;
export const PUMP_WORK = `/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}`;

export const HOT_WORK: Schemas['WorkPermitTypeItem'] = { id: id('01'), key: 'hot_work', name: null, isActive: true, publishedNumber: 2, version: 4 };
export const ROOF_WORK: Schemas['WorkPermitTypeItem'] = { id: id('02'), key: null, name: 'Work on the roof', isActive: true, publishedNumber: null, version: 1 };
const CONFINED: Schemas['WorkPermitTypeItem'] = { id: id('03'), key: 'confined_space', name: null, isActive: true, publishedNumber: 1, version: 2 };

const TERMS: Schemas['PermitTerms'] = {
  risks: ['Sparks can set insulation on fire.'], preconditions: ['The area is free of paper.', 'A fire extinguisher stands ready.'],
  measures: ['Watch the place for one hour after the work.'], skillIds: [ELECTRICAL.id], longestHours: 12,
};
export const HOT_WORK_PAGE: TypePage = {
  item: HOT_WORK, draft: { ...TERMS, longestHours: 8 }, published: TERMS,
  requirements: [{ id: id('11'), workType: { id: INSPECTION.id, key: INSPECTION.key, name: null }, category: null }, { id: id('12'), workType: null, category: WATER }],
};

const step = (action: Schemas['PermitAction'], actorName: string | null, note: string | null = null): Permit['steps'][number] => (
  { action, actorName, at: NOW, note }
);
const reference = ({ id: typeId, key, name }: Schemas['WorkPermitTypeItem']) => ({ id: typeId, key, name });

/** Waits for its approval. Whoever looks at it has no part in the work. */
export const REVIEWED_PERMIT: Permit = {
  item: {
    id: id('21'), type: reference(HOT_WORK), state: 'Reviewed', workOrderId: PUMP_CHECK.id, workOrderNumber: PUMP_CHECK.number,
    workOrderTitle: PUMP_CHECK.title, place: PUMP_CHECK.place, validFrom: '2027-01-04T06:00:00Z', validUntil: '2027-01-04T14:00:00Z',
    timeZone: PUMP_CHECK.timeZone, applicantName: CAN.name,
  },
  typeVersion: 2, terms: TERMS, extraMeasures: 'Cover the drain.',
  crew: [{ id: CAN.id, name: CAN.name, isActive: true, isQualified: true }, { id: ECE.id, name: ECE.name, isActive: true, isQualified: false }],
  gap: 'CrewUnqualified', stopReason: null, steps: [step('Submit', CAN.name), step('Review', ADA)], approvalFileId: null, handBackFileId: null,
  renewedFromId: null, actions: ['Approve', 'Refuse'], isOwn: false, version: 5,
};
export const DRAFT_PERMIT: Permit = {
  ...REVIEWED_PERMIT, item: { ...REVIEWED_PERMIT.item, id: id('22'), state: 'Draft', applicantName: ADA }, gap: null, steps: [],
  actions: ['Edit', 'Submit', 'Withdraw'], isOwn: true, version: 1,
};
export const APPROVED_PERMIT: Permit = {
  ...REVIEWED_PERMIT, item: { ...REVIEWED_PERMIT.item, id: id('23'), state: 'Approved' }, gap: null, actions: ['Start', 'Suspend', 'Renew'],
  steps: [...REVIEWED_PERMIT.steps, step('Approve', ADA)],
};
/** Whoever asked for it looks at it: only somebody else can go on. */
export const OWN_PERMIT: Permit = {
  ...REVIEWED_PERMIT, item: { ...REVIEWED_PERMIT.item, id: id('24'), state: 'Submitted', applicantName: ADA }, gap: null,
  steps: [step('Submit', ADA)], actions: ['Withdraw'], isOwn: true,
};
export const SUSPENDED_PERMIT: Permit = {
  ...APPROVED_PERMIT, item: { ...REVIEWED_PERMIT.item, id: id('25'), state: 'Suspended' }, stopReason: 'ByPerson', actions: ['Renew', 'HandBack'],
  steps: [...APPROVED_PERMIT.steps, step('Start', CAN.name), step('Suspend', ADA, 'Somebody smelled gas.')],
};

const NEXT = {
  submit: ['Submitted', 'Submit'], review: ['Reviewed', 'Review'], approve: ['Approved', 'Approve'], refuse: ['Refused', 'Refuse'],
  withdraw: ['Withdrawn', 'Withdraw'], start: ['Active', 'Start'], suspend: ['Suspended', 'Suspend'], 'hand-back': ['HandedBack', 'HandBack'],
  close: ['Closed', 'Close'],
} as const satisfies Record<string, readonly [Schemas['WorkPermitState'], Schemas['PermitAction']]>;

/** Answers for one permit. Each step changes it, and nothing more is offered after that. */
export function permitServer(first: Permit): Record<string, Handler> {
  let permit = first;
  const one = `${PERMITS}/${first.item.id}`;
  const take = ([state, action]: (typeof NEXT)[keyof typeof NEXT]): Handler => (body) => {
    const { note = null } = body as { note?: string | null };
    permit = {
      ...permit, item: { ...permit.item, state }, actions: [], gap: null, version: permit.version + 1, steps: [...permit.steps, step(action, ADA, note)],
    };
    return permit;
  };
  return {
    [`GET ${one}`]: () => permit,
    [`PUT ${one}`]: () => permit,
    [`POST ${one}/renew`]: () => ({ ...DRAFT_PERMIT, renewedFromId: first.item.id }),
    ...Object.fromEntries(Object.entries(NEXT).map(([path, next]) => [`POST ${one}/${path}`, take(next)])),
  };
}

/** Takes the picture of a signature as a file of the work. */
export const SIGNED_FILE = id('31');
export const TAKES_SIGNATURE: Record<string, Handler> = { [`POST ${PUMP_WORK}/files`]: () => ({ ...PHOTO, id: SIGNED_FILE }) };

/** What a work order needs and has. */
export const PUMP_PERMITS: Schemas['WorkOrderPermits'] = {
  needs: [{ type: reference(HOT_WORK), gap: 'Missing', isOwn: true }],
  lifted: [{ type: reference(CONFINED), liftedByName: ADA, liftedAt: NOW, reason: 'The tank stays closed.' }],
  permits: [REVIEWED_PERMIT.item], canRequest: true, canRequire: true, canLift: true,
};

export const CREW: Schemas['PermitCrewPerson'][] = REVIEWED_PERMIT.crew;

/** Every page of the permits has data. */
export const onPermits = (api: FakeApi, more: Record<string, Handler | Reply> = {}): FakeApi => {
  for (const permit of [REVIEWED_PERMIT, DRAFT_PERMIT, APPROVED_PERMIT, OWN_PERMIT, SUSPENDED_PERMIT]) {
    api.on(permitServer(permit));
  }

  return api.on({
    [`GET ${PERMITS}`]: () => ({ items: [REVIEWED_PERMIT, DRAFT_PERMIT, SUSPENDED_PERMIT].map(({ item }) => item), total: 60 }),
    [`GET ${PERMIT_TYPES}`]: () => ({ items: [HOT_WORK, CONFINED, ROOF_WORK], total: 3 }),
    [`GET ${PERMIT_TYPES}/${HOT_WORK.id}`]: () => HOT_WORK_PAGE,
    [`GET ${PERMIT_TYPES}/${HOT_WORK.id}/versions`]: () => ({
      items: [2, 1].map((number) => ({ number, publishedAt: NOW, publishedByName: ADA, terms: TERMS })), total: 2,
    }),
    [`GET ${PUMP_WORK}/permits`]: () => PUMP_PERMITS,
    [`GET ${PUMP_WORK}/permit-crew`]: () => CREW,
    ...more,
  });
};
