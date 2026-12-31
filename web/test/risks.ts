import type { components } from '../src/api/schema';
import { BOOSTER, MOTOR } from './assets';
import { COUNTING } from './channels';
import type { Handler } from './fakeApi';
import { NORTH } from './people';
import { STANDING } from './reliability';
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

export function riskAnswers(): Record<string, Handler> {
  return {
    [`GET ${RISKS}`]: () => ({ items: ALL_RISKS, total: 60 }),
    ...Object.fromEntries(ALL_RISKS.map((risk) => [`GET ${RISKS}/${risk.id}`, () => risk])),
  };
}
