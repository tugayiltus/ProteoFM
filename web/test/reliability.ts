import type { components } from '../src/api/schema';
import { BOOSTER, MOTOR } from './assets';
import type { Handler } from './fakeApi';
import { NORTH } from './people';
import { PUMP_CHECK } from './workOrders';

type Downtime = components['schemas']['DowntimeItem'];
type Details = components['schemas']['AssetReliabilityDetails'];
type FailureMode = components['schemas']['FailureModeItem'];

/** The last four digits of an id. */
const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;

export const SEAL_LEAK: FailureMode = { id: id('b701'), name: 'Seal leak', isActive: true, version: 1 };
export const BLOCKED: FailureMode = { id: id('b702'), name: 'Blocked impeller', isActive: false, version: 2 };
export const FAILURE_MODES = [SEAL_LEAK, BLOCKED];

/** The pump stands still since the morning, and nobody ended it yet. */
export const STANDING: Downtime = {
  id: id('b711'), assetId: BOOSTER.id,
  values: {
    isPlanned: false, startedAt: '2027-01-04T06:00:20Z', endedAt: null, failureMode: { id: SEAL_LEAK.id, name: SEAL_LEAK.name },
    reason: 'Water on the floor', effect: 'Low pressure on floor 3', rootCause: null,
    work: { id: PUMP_CHECK.id, number: PUMP_CHECK.number, title: PUMP_CHECK.title, status: PUMP_CHECK.status },
  },
  recordedByName: 'Bora Kaya', recordedAt: '2027-01-04T06:10:00Z', endedByName: null, machine: null, isCorrected: false, version: 1,
};
/** An evening of maintenance that went past midnight, corrected once. */
export const SERVICE: Downtime = {
  id: id('b712'), assetId: BOOSTER.id,
  values: {
    isPlanned: true, startedAt: '2027-01-01T19:00:00Z', endedAt: '2027-01-01T23:00:00Z', failureMode: null,
    reason: 'Yearly service', effect: null, rootCause: null, work: null,
  },
  recordedByName: null, recordedAt: '2027-01-01T19:05:00Z', endedByName: null, machine: null, isCorrected: true, version: 3,
};
/** The controller of the motor opened it, and nobody recorded it. */
export const BY_MACHINE: Downtime = {
  ...STANDING, id: id('b713'), values: { ...STANDING.values, failureMode: null, reason: 'Motor overload', effect: null },
  recordedByName: null, machine: { sourceSystem: 'plant-control', device: 'line-2', code: 'F-12' },
};
export const DOWNTIMES = [STANDING, SERVICE];
export const CORRECTION: components['schemas']['DowntimeDetails']['corrections'][number] = {
  before: { ...SERVICE.values, endedAt: '2027-01-02T03:00:00Z', reason: 'Service' },
  reason: 'The end was a typing mistake', correctedByName: 'Ada Yılmaz', correctedAt: '2027-01-02T08:00:00Z',
};

export const KNOWN: Details = {
  figures: {
    from: '2026-12-06', to: '2027-01-04', timeZone: 'Europe/Istanbul', observedFrom: '2026-12-20T09:00:00Z', observedTo: '2027-01-04T09:00:00Z',
    isRecorded: true, standingHours: 7, unplannedHours: 3, failures: 1, hoursBetweenFailures: 353, maintenance: { due: 4, done: 3, share: 0.75 },
    commissionedOn: '2026-01-01', ageInDays: 368,
  },
  stretches: [
    { from: '2026-12-20T09:00:00Z', to: '2027-01-01T19:00:00Z', condition: 'Running' },
    { from: '2027-01-01T19:00:00Z', to: '2027-01-01T23:00:00Z', condition: 'PlannedStop' },
    { from: '2027-01-01T23:00:00Z', to: '2027-01-04T06:00:20Z', condition: 'Running' },
    { from: '2027-01-04T06:00:20Z', to: '2027-01-04T09:00:00Z', condition: 'UnplannedStop' },
  ],
};
/** Nobody ever recorded anything about this asset. */
export const UNKNOWN: Details = {
  figures: {
    ...KNOWN.figures, isRecorded: false, standingHours: null, unplannedHours: null, failures: null, hoursBetweenFailures: null,
    maintenance: { due: 0, done: 0, share: null }, commissionedOn: null, ageInDays: null,
  },
  stretches: [],
};

export function reliabilityAnswers(): Record<string, Handler> {
  const org = `/orgs/${NORTH.id}`;
  const pump = `${org}/assets/${BOOSTER.id}`;
  const critical = [{ asset: BOOSTER, figures: KNOWN.figures }, { asset: MOTOR, figures: UNKNOWN.figures }].map(({ asset, figures }) => ({
    asset: { id: asset.id, code: asset.code, name: asset.name, isSample: asset.isSample }, facilityId: asset.facilityId, figures,
  }));
  return {
    [`GET ${pump}/downtimes`]: () => ({ items: DOWNTIMES, total: 60 }),
    [`GET ${pump}/downtimes/${STANDING.id}`]: () => ({ downtime: STANDING, corrections: [] }),
    [`GET ${pump}/downtimes/${SERVICE.id}`]: () => ({ downtime: SERVICE, corrections: [CORRECTION] }),
    [`GET ${pump}/reliability`]: () => KNOWN,
    [`GET ${org}/assets/${MOTOR.id}/downtimes`]: () => ({ items: [], total: 0 }),
    [`GET ${org}/assets/${MOTOR.id}/reliability`]: () => UNKNOWN,
    [`GET ${org}/reports/critical-assets`]: () => ({ items: critical, total: critical.length }),
    // A choice asks for the active ones and reads to the end. The page of the list has more than one page.
    [`GET ${org}/failure-modes`]: (_body: unknown, _path: string, query?: URLSearchParams) => (
      query?.get('active') === 'true' ? { items: [SEAL_LEAK], total: 1 } : { items: FAILURE_MODES, total: 60 }
    ),
  };
}
