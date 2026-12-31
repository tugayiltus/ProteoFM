import type { components } from '../src/api/schema';
import { BOOSTER, MOTOR } from './assets';
import { PUMP } from './categories';
import { COUNTING } from './channels';
import type { Handler } from './fakeApi';
import { ACTIVE_PLAN } from './maintenance';
import { NORTH } from './people';
import { BLOCKED, SEAL_LEAK, STANDING } from './reliability';
import { PUMP_CHECK } from './workOrders';

type Schemas = components['schemas'];
type Risk = Schemas['RiskItem'];

const ORG = `/orgs/${NORTH.id}`;
export const RISKS = `${ORG}/risks`;

/** The last four digits of an id. */
const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;
export const referenceOf = ({ id: assetId, code, name, isSample }: typeof BOOSTER): Schemas['AssetReference'] => ({ id: assetId, code, name, isSample });

const DAY = { from: '2026-12-29T09:00:00Z', until: '2026-12-30T09:00:00Z', sourceId: COUNTING.channel.id };

/** The pump is much warmer than usual, and its sensor was silent for five hours of the last day. */
export const WARM: Risk = {
  id: id('f101'), asset: referenceOf(BOOSTER), facilityId: BOOSTER.facilityId, kind: 'ChannelAnomaly', confidence: 'Medium', reason: 'FairSample',
  method: 'comparison_with_own_past', methodVersion: 1, horizonDays: 7, action: 'InspectAsset',
  factors: [
    { ...DAY, kind: 'MeanOfSensor', value: 71.5, usual: 48, unit: 'degC' },
    { ...DAY, kind: 'HoursWithoutValues', value: 5, usual: null, unit: null },
  ],
  sources: [{ kind: 'Channel', id: COUNTING.channel.id }],
  observedAt: '2026-12-28T09:00:00Z', checkedAt: '2026-12-30T09:00:00Z', endedAt: null,
};

const QUARTER = { from: '2026-09-20T00:00:00Z', until: '2026-12-19T00:00:00Z', sourceId: null, unit: null };

/** The pump broke more often than before, until the maintenance helped. */
export const TREND: Risk = {
  ...WARM, id: id('f102'), kind: 'FailureTrend', confidence: 'Low', reason: 'SmallSample', horizonDays: 30, action: 'ReviewMaintenance',
  factors: [
    { ...QUARTER, kind: 'Failures', value: 4, usual: 1.5 },
    { ...QUARTER, kind: 'UnplannedDowntimes', value: 3, usual: null },
    { ...QUARTER, kind: 'Repairs', value: 1, usual: null },
  ],
  sources: [{ kind: 'Downtime', id: STANDING.id }, { kind: 'WorkOrder', id: PUMP_CHECK.id }],
  observedAt: '2026-12-01T00:00:00Z', checkedAt: '2026-12-19T00:00:00Z', endedAt: '2026-12-19T00:00:00Z',
};

/** The motor was noisy for two days and is quiet again. */
export const NOISY: Risk = {
  ...WARM, id: id('f103'), asset: referenceOf(MOTOR), facilityId: MOTOR.facilityId, confidence: 'High', reason: 'LargeSample',
  factors: [{ ...DAY, kind: 'MeanOfSensor', value: 9, usual: 4, unit: 'mm/s' }],
  observedAt: '2026-12-10T09:00:00Z', checkedAt: '2026-12-12T09:00:00Z', endedAt: '2026-12-12T09:00:00Z',
};
export const ALL_RISKS = [WARM, TREND, NOISY];

type Basis = Schemas['HealthBasis'];

const UNUSUAL: Basis = { kind: 'ChannelAnomaly', isSign: true, confidence: 'Medium', reason: 'FairSample', horizonDays: 7, factors: WARM.factors };
const STEADY: Basis = {
  kind: 'FailureTrend', isSign: false, confidence: 'Low', reason: 'SmallSample', horizonDays: 30,
  factors: [{ ...QUARTER, kind: 'Failures', value: 1, usual: 1 }],
};

export const HEALTH_OF_PUMP: Schemas['AssetHealth'] = {
  asset: WARM.asset, state: 'Watch', confidence: 'Medium', assessedAt: '2026-12-30T10:00:00Z', lastValueAt: '2026-12-30T09:00:00Z',
  method: 'comparison_with_own_past', methodVersion: 1, basis: [UNUSUAL, STEADY], risks: [WARM],
};

/** Nobody knows how the motor is: it has no sensor and too few recorded failures. */
export const HEALTH_OF_MOTOR: Schemas['AssetHealth'] = {
  ...HEALTH_OF_PUMP, asset: NOISY.asset, state: 'Unknown', confidence: 'Insufficient', lastValueAt: null, risks: [],
  basis: [
    { ...UNUSUAL, isSign: false, confidence: 'Insufficient', reason: 'NoSensor', factors: [] },
    { ...STEADY, confidence: 'Insufficient', reason: 'FewFailures', factors: [] },
  ],
};

export const REVIEW: Schemas['RiskReview'] = {
  asset: WARM.asset, from: '2026-07-04', to: '2026-12-30', method: 'comparison_with_own_past', methodVersion: 1,
  results: [
    {
      kind: 'ChannelAnomaly', horizonDays: 7, checks: 26, checksWithoutData: 4, undecided: 1, hits: 7, falseAlarms: 3,
      failures: 12, foundFailures: 8, missedFailures: 2, failuresWithoutData: 5, isSampleSufficient: true,
    },
    {
      kind: 'FailureTrend', horizonDays: 30, checks: 26, checksWithoutData: 20, undecided: 0, hits: 0, falseAlarms: 6,
      failures: 9, foundFailures: 0, missedFailures: 9, failuresWithoutData: 0, isSampleSufficient: false,
    },
  ],
};
export const healthRoute = (assetId: string) => `GET ${ORG}/assets/${assetId}/health`;
export const reviewRoute = (assetId: string) => `GET ${ORG}/assets/${assetId}/risk-review`;

type Proposal = Schemas['IntervalProposalItem'];

/** The pump is checked more often than its downtimes ask for, so the check is proposed half as often. */
export const PROPOSED: Proposal = {
  id: id('f201'), planId: ACTIVE_PLAN.id, planVersion: ACTIVE_PLAN.version, asset: WARM.asset, facilityId: WARM.facilityId,
  method: 'half_time_between_failures', methodVersion: 1, confidence: 'Medium', reason: 'FairSample',
  from: '2026-03-01T00:00:00Z', until: '2026-12-30T00:00:00Z', failures: 6,
  present: { unit: 'Week', every: 1, workMinutes: 4680, downtimeMinutes: 1440 }, proposed: { unit: 'Week', every: 2, workMinutes: 2340, downtimeMinutes: 2880 },
  costs: [{ currency: 'EUR', present: 1200, proposed: 950.5 }], isWithoutLabour: false,
  state: 'Open', decisionReason: null, decidedBy: null, decidedAt: null, createdBy: 'Ada Yılmaz', createdAt: '2026-12-30T09:00:00Z', version: 1,
};
export const ACCEPTED: Proposal = {
  ...PROPOSED, state: 'Accepted', decisionReason: 'The weekly check finds nothing', decidedBy: 'Ada Yılmaz', decidedAt: '2026-12-30T10:00:00Z', version: 2,
};
/** Rejected, and seen by a person who may not see costs. */
export const REJECTED: Proposal = {
  ...PROPOSED, id: id('f202'), costs: null, state: 'Rejected', decisionReason: 'A new pump is ordered', decidedBy: null, decidedAt: '2026-12-29T10:00:00Z', version: 2,
};
export const ALL_PROPOSALS = [PROPOSED, REJECTED];
export const PROPOSALS = `${ORG}/interval-proposals`;

type Analysis = Schemas['FailureAnalysisItem'];

export const LEAK_OF_PUMP: Analysis = {
  id: id('f301'), asset: WARM.asset, categoryId: null, categoryName: null, failureModeId: SEAL_LEAK.id, failureMode: SEAL_LEAK.name,
  rating: { effect: 'Water on the floor', cause: 'The seal is worn', control: 'Look at the seal each month', severity: 6, occurrence: 5, detection: 4 },
  productOfRatings: 120, isActive: true, createdBy: 'Ada Yılmaz', createdAt: '2026-12-01T09:00:00Z', version: 3,
};
/** What is said about a whole category, by a person who has left. Nothing is done about it yet. */
export const BLOCK_OF_PUMPS: Analysis = {
  id: id('f302'), asset: null, categoryId: PUMP.id, categoryName: PUMP.name, failureModeId: BLOCKED.id, failureMode: BLOCKED.name,
  rating: { effect: 'No water', cause: 'Leaves in the inlet', control: null, severity: 8, occurrence: 2, detection: 3 },
  productOfRatings: 48, isActive: false, createdBy: null, createdAt: '2026-11-01T09:00:00Z', version: 1,
};
export const ANALYSES = `${ORG}/failure-analyses`;
export const LEAK_CHANGE: Schemas['FailureAnalysisChangeItem'] = {
  id: id('f311'), rating: { ...LEAK_OF_PUMP.rating, control: null, detection: 9 }, productOfRatings: 270, isActive: true,
  reason: 'A monthly look was agreed', changedBy: null, changedAt: '2026-12-10T09:00:00Z',
};

type ProductionRecord = Schemas['ProductionRecordItem'];

export const MORNING: ProductionRecord = {
  id: id('f401'), assetId: BOOSTER.id, startedAt: '2026-12-29T05:00:00Z', endedAt: '2026-12-29T13:00:00Z', plannedMinutes: 480,
  produced: 1200, good: 1140, idealPerHour: 200, unit: 'pieces', recordedBy: 'Ada Yılmaz', recordedAt: '2026-12-29T14:00:00Z',
  withdrawnAt: null, withdrawalReason: null, version: 1,
};
/** Nobody counted the good pieces or knew the ideal rate, and the record was taken back. */
export const WITHDRAWN: ProductionRecord = {
  ...MORNING, id: id('f402'), startedAt: '2026-12-28T05:00:00Z', endedAt: '2026-12-28T13:00:00Z', produced: 900, good: null, idealPerHour: null,
  withdrawnAt: '2026-12-28T15:00:00Z', withdrawalReason: 'Wrong machine', version: 2,
};
export const EFFECTIVE: Schemas['AssetEffectiveness'] = {
  asset: WARM.asset, from: '2026-11-30T00:00:00Z', to: '2026-12-30T00:00:00Z', records: 1,
  figures: { availability: 0.9, performance: 0.8, quality: 0.95, effectiveness: 0.684, missing: [] },
};
export const PRODUCTION = `${ORG}/assets/${BOOSTER.id}/production-records`;

export function riskAnswers(): Record<string, Handler> {
  return {
    [`GET ${RISKS}`]: () => ({ items: ALL_RISKS, total: 60 }),
    [healthRoute(BOOSTER.id)]: () => HEALTH_OF_PUMP,
    [healthRoute(MOTOR.id)]: () => HEALTH_OF_MOTOR,
    [reviewRoute(BOOSTER.id)]: () => REVIEW,
    [reviewRoute(MOTOR.id)]: () => ({ ...REVIEW, asset: NOISY.asset }),
    [`GET ${PRODUCTION}`]: () => ({ items: [MORNING, WITHDRAWN], total: 60 }),
    [`GET ${ORG}/assets/${BOOSTER.id}/effectiveness`]: () => EFFECTIVE,
    [`GET ${ANALYSES}`]: () => ({ items: [LEAK_OF_PUMP, BLOCK_OF_PUMPS], total: 60 }),
    [`GET ${ANALYSES}/${LEAK_OF_PUMP.id}/history`]: () => ({ items: [LEAK_CHANGE], total: 1 }),
    [`GET ${PROPOSALS}`]: () => ({ items: ALL_PROPOSALS, total: 60 }),
    ...Object.fromEntries(ALL_PROPOSALS.map((proposal) => [`GET ${PROPOSALS}/${proposal.id}`, () => proposal])),
    ...Object.fromEntries(ALL_RISKS.map((risk) => [`GET ${RISKS}/${risk.id}`, () => risk])),
  };
}
