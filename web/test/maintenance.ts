import type { components } from '../src/api/schema';
import { BOOSTER, MOTOR } from './assets';
import type { FakeApi } from './fakeApi';
import { BUILDING, SITE } from './locations';
import { NORTH } from './people';
import { OLD_ROUND } from './procedures';
import { NIGHT } from './teams';
import { INSPECTION, WATER } from './workCatalog';
import { CAN, PUMP_CHECK } from './workOrders';

type Schemas = components['schemas'];
type Plan = Schemas['MaintenancePlanDetails'];
type Period = Schemas['MaintenanceOccurrenceItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-000000${last}`;
const reference = ({ id: assetId, code, name, isSample }: Schemas['AssetReference']) => ({ id: assetId, code, name, isSample });
const person = { assignee: CAN, team: null, department: null };
const team = { assignee: null, team: { id: NIGHT.id, name: NIGHT.name }, department: null };

export const PLANS = `/orgs/${NORTH.id}/maintenance-plans`;
export const PERIODS = `/orgs/${NORTH.id}/maintenance-occurrences`;

export const TERMS: Schemas['MaintenanceTerms'] = {
  title: 'Check the pump', description: 'Listen for noise and check the seal.', workTypeId: INSPECTION.id, categoryId: WATER.id, priority: 'High',
  estimateMinutes: 90, assigneeId: CAN.id, teamId: null, departmentId: null, unit: 'Week', every: 1, startsOn: '2027-01-04', endsOn: null,
  localMinute: 480, timeZone: 'Europe/Istanbul', months: [1, 2], skippedDays: [], warningDays: 2, procedureId: null,
};
export const REVISION: Schemas['MaintenanceRevisionDetails'] = {
  number: 1, terms: TERMS, category: { id: WATER.id, name: WATER.name }, workType: { id: INSPECTION.id, key: INSPECTION.key, name: null },
  maintainer: person, procedure: null, reason: null, publishedAt: '2027-01-02T09:00:00Z', createdBy: 'Ada Yılmaz', createdAt: '2027-01-01T09:00:00Z',
};

export const ACTIVE_PLAN: Plan = {
  id: id('c00001'), version: 4, asset: reference(BOOSTER), facilityId: SITE.id, state: 'Active', nextDueAt: '2027-01-20T05:00:00Z',
  suspendedAt: null, suspendedBy: null, suspensionReason: null, current: REVISION, draft: null, revisions: [REVISION],
};
export const SUSPENDED_PLAN: Plan = {
  ...ACTIVE_PLAN, id: id('c00002'), version: 7, asset: reference(MOTOR), state: 'Suspended', nextDueAt: null,
  suspendedAt: '2027-01-13T09:00:00Z', suspendedBy: 'Ada Yılmaz', suspensionReason: 'The motor is in repair.',
  current: { ...REVISION, terms: { ...TERMS, title: 'Grease the motor' }, maintainer: team },
  revisions: [{ ...REVISION, terms: { ...TERMS, title: 'Grease the motor' }, maintainer: team }],
};
const waiting = { ...REVISION, terms: { ...TERMS, title: 'Clean the pump' }, publishedAt: null };
export const DRAFT_PLAN: Plan = {
  ...ACTIVE_PLAN, id: id('c00003'), version: 1, state: 'Draft', nextDueAt: null, current: null, draft: waiting, revisions: [waiting],
};
/** A draft whose procedure was archived after somebody wrote it. */
const withArchived: Schemas['MaintenanceRevisionDetails'] = {
  ...waiting, terms: { ...waiting.terms, procedureId: OLD_ROUND.id }, procedure: { id: OLD_ROUND.id, code: OLD_ROUND.code, title: OLD_ROUND.title },
};
export const STALE_PLAN: Plan = { ...DRAFT_PLAN, draft: withArchived, revisions: [withArchived] };
/** A published plan whose procedure was archived later. */
const kept: Schemas['MaintenanceRevisionDetails'] = { ...REVISION, terms: withArchived.terms, procedure: withArchived.procedure };
export const KEPT_PLAN: Plan = { ...ACTIVE_PLAN, current: kept, revisions: [kept] };
export const ALL_PLANS = [ACTIVE_PLAN, SUSPENDED_PLAN, DRAFT_PLAN];

export function planItem({ id: planId, asset, facilityId, state, draft, current, nextDueAt }: Plan): Schemas['MaintenancePlanItem'] {
  const { terms, maintainer } = current ?? draft ?? REVISION;
  const { title, unit, every, startsOn, endsOn, localMinute, timeZone, estimateMinutes } = terms;
  return {
    id: planId, title, asset, facilityId, state, hasDraft: draft !== null, unit, every, startsOn, endsOn, localMinute, timeZone, estimateMinutes, maintainer, nextDueAt,
  };
}

const period = (plan: Plan, day: string, status: Period['status'], more: Partial<Period> = {}): Period => ({
  planId: plan.id, periodOn: day, title: plan.current?.terms.title ?? '', asset: plan.asset, facilityId: SITE.id, category: REVISION.category, status,
  firstDueAt: `${day}T05:00:00Z`, dueAt: `${day}T05:00:00Z`, endsAt: `${day}T06:30:00Z`, timeZone: 'Europe/Istanbul', isFirstDueBroken: false,
  maintainer: plan.current?.maintainer ?? person, workOrderId: null, workOrderNumber: null, ...more,
});

export const DONE_PERIOD = period(ACTIVE_PLAN, '2027-01-04', 'Done', { workOrderId: PUMP_CHECK.id, workOrderNumber: PUMP_CHECK.number });
export const LATE_PERIOD = period(ACTIVE_PLAN, '2027-01-11', 'Late', { isFirstDueBroken: true });
export const MISSED_PERIOD = period(SUSPENDED_PLAN, '2027-01-12', 'Missed', { isFirstDueBroken: true });
/** Due on Monday at first, and on Wednesday since somebody moved it. */
export const MOVED_PERIOD = period(ACTIVE_PLAN, '2027-01-18', 'Coming', { dueAt: '2027-01-20T05:00:00Z', endsAt: '2027-01-20T06:30:00Z' });
export const SUSPENDED_PERIOD = period(SUSPENDED_PLAN, '2027-01-19', 'Suspended');
export const COMING_PERIOD = period(ACTIVE_PLAN, '2027-01-25', 'Coming');
export const ALL_PERIODS = [DONE_PERIOD, LATE_PERIOD, MISSED_PERIOD, SUSPENDED_PERIOD, MOVED_PERIOD, COMING_PERIOD];

export const MOVES: Schemas['MaintenanceMoveItem'][] = [{
  fromDueAt: MOVED_PERIOD.firstDueAt, toDueAt: MOVED_PERIOD.dueAt, reason: 'The spare part comes on Tuesday.', movedBy: 'Ada Yılmaz', movedAt: '2027-01-15T09:00:00Z',
}];

export const CONFLICT: Schemas['MaintenanceConflict'] = {
  kind: 'Assignee', planId: SUSPENDED_PLAN.id, title: 'Grease the motor', dueAt: '2027-01-25T05:00:00Z',
  otherDueAt: '2027-01-25T05:30:00Z', otherEndsAt: '2027-01-25T07:00:00Z',
};

export const PREVIEW: Schemas['MaintenancePreview'] = {
  asset: reference(BOOSTER), facility: { id: SITE.id, name: SITE.name }, location: [SITE.name, BUILDING.name], timeZone: 'Europe/Istanbul',
  estimateMinutes: 90, maintainer: person,
  periods: [
    { periodOn: '2027-01-31', startsAt: '2027-01-31T05:00:00Z', endsAt: '2027-01-31T06:30:00Z', workAt: '2027-01-29T05:00:00Z' },
    { periodOn: '2027-02-28', startsAt: '2027-02-28T05:00:00Z', endsAt: '2027-02-28T06:30:00Z', workAt: '2027-02-26T05:00:00Z' },
  ],
};

export const ASSET_MAINTENANCE: Schemas['AssetMaintenance'] = {
  lastDoneAt: '2027-01-04T07:00:00Z', nextDueAt: '2027-01-20T05:00:00Z',
  plans: [
    { id: ACTIVE_PLAN.id, title: 'Check the pump', state: 'Active', timeZone: 'Europe/Istanbul', lastDoneAt: '2027-01-04T07:00:00Z', nextDueAt: '2027-01-20T05:00:00Z' },
    { id: SUSPENDED_PLAN.id, title: 'Grease the motor', state: 'Suspended', timeZone: 'Europe/Istanbul', lastDoneAt: null, nextDueAt: null },
  ],
};

/** The time of the site is three hours ahead, and no period of these data is due so late that its day differs. */
const dayOf = ({ dueAt }: Period) => dueAt.slice(0, 10);

/** Answers for plans and periods like the server: the periods of the days, the plan and the state that were asked for. */
export function onMaintenance(api: FakeApi): FakeApi {
  const chosen = (route: string) => {
    const query = new URLSearchParams(api.asked(route).at(-1));
    const [from, to] = [query.get('from') ?? '', query.get('to') ?? ''];
    const matches = (name: string, value: string) => (query.get(name) ?? value) === value;
    return ALL_PERIODS.filter((one) => (
      from <= dayOf(one) && dayOf(one) <= to && matches('status', one.status ?? '') && matches('planId', one.planId) && matches('assetId', one.asset.id)
    ));
  };
  api.on({
    [`GET ${PLANS}`]: () => ({ items: ALL_PLANS.map(planItem), total: ALL_PLANS.length }),
    [`GET ${PERIODS}`]: () => {
      const items = chosen(`GET ${PERIODS}`);
      return { items, total: items.length };
    },
    [`GET ${PERIODS}/summary`]: () => {
      const counts = new Map<Period['status'], number>();
      chosen(`GET ${PERIODS}/summary`).forEach(({ status }) => counts.set(status, (counts.get(status) ?? 0) + 1));
      return [...counts].map(([status, count]) => ({ category: REVISION.category, status, count }));
    },
  });
  for (const plan of ALL_PLANS) {
    api.on({ [`GET ${PLANS}/${plan.id}`]: () => plan, [`GET ${PLANS}/${plan.id}/conflicts`]: () => [] });
  }
  for (const one of ALL_PERIODS) {
    api.on({ [`GET ${PLANS}/${one.planId}/occurrences/${one.periodOn}`]: () => ({ occurrence: one, moves: one === MOVED_PERIOD ? MOVES : [] }) });
  }
  for (const { id: assetId } of [BOOSTER, MOTOR]) {
    api.on({ [`GET /orgs/${NORTH.id}/assets/${assetId}/maintenance`]: () => ASSET_MAINTENANCE });
  }
  return api;
}
