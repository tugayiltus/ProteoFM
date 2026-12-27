import type { components } from '../src/api/schema';
import type { FakeApi, Handler, Reply } from './fakeApi';
import { LEAKING } from './findings';
import { OPEN } from './inspections';
import { SITE } from './locations';
import { BORA } from './members';
import { NORTH } from './people';
import { PRESSURE, PUMP_ROUND } from './procedures';
import { NIGHT } from './teams';

type Schemas = components['schemas'];
type Details = Schemas['EnvironmentObligationDetails'];
type Threshold = Schemas['EnvironmentThresholdItem'];
type Document = Schemas['EnvironmentDocumentItem'];
type Period = Schemas['EnvironmentPeriodItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-0000000008${last}`;
const NOW = '2027-01-04T06:10:00Z';
const ADA = 'Ada Yılmaz';

export const OBLIGATIONS = `/orgs/${NORTH.id}/environment-obligations`;
export const EVIDENCE = `/orgs/${NORTH.id}/environment-evidence`;

/** The value that counts now. */
export const CURRENT_LIMIT: Threshold = {
  id: id('11'), number: 1, least: null, most: 6.5, basis: 'Discharge contract, page 4', state: 'Approved', isCurrent: true, writtenBy: BORA.displayName,
  writtenAt: '2026-10-01T09:00:00Z', decidedBy: ADA, decidedAt: '2026-10-02T09:00:00Z', refusalReason: null, canDecide: false,
};
/** Somebody else wrote it, so the person who looks at it can decide. */
export const DRAFT_LIMIT: Threshold = {
  ...CURRENT_LIMIT, id: id('12'), number: 2, least: 1, most: 5, basis: 'New contract', state: 'Draft', isCurrent: false, decidedBy: null, decidedAt: null,
  canDecide: true,
};

/** It has ended, and nobody has renewed it. */
export const ENDED_PERMIT: Document = {
  id: id('21'), name: 'Discharge permit', documentNumber: 'DP-7', validUntil: '2026-12-31', hasEnded: true, renewsId: null, renewedById: null, file: null,
  createdBy: BORA.displayName, createdAt: '2026-01-02T09:00:00Z',
};
export const CONTRACT: Document = {
  id: id('22'), name: 'Discharge contract', documentNumber: null, validUntil: null, hasEnded: false, renewsId: null, renewedById: null,
  file: { id: id('23'), name: 'contract.pdf', contentType: 'application/pdf', scanState: 'Clean' }, createdBy: null, createdAt: '2026-01-02T09:00:00Z',
};

export const WASTE_WATER: Details = {
  item: {
    id: id('01'), version: 3, facilityId: SITE.id, facilityName: SITE.name, medium: 'Water', name: 'Waste water of the laboratory', source: 'Discharge contract',
    responsible: { id: BORA.id, name: BORA.displayName, isActive: true }, team: null, procedureId: PUMP_ROUND.id, procedureTitle: PUMP_ROUND.title,
    fieldId: PRESSURE, fieldLabel: 'Pressure', unit: 'bar', periodUnit: 'Month', periodEvery: 1, startsOn: '2026-10-01', graceDays: 5, endsOn: null,
    counts: { total: 4, waiting: 1, missing: 1, within: 1, outside: 1, unjudged: 0 },
  },
  thresholds: [DRAFT_LIMIT, CURRENT_LIMIT], documents: [ENDED_PERMIT, CONTRACT],
  breaches: [
    { id: id('31'), kind: 'Late', periodFirstDay: '2026-12-01', documentId: null, createdAt: NOW, state: 'Open', findingId: LEAKING.item.id },
    { id: id('32'), kind: 'Threshold', periodFirstDay: '2026-11-01', documentId: null, createdAt: '2026-12-02T09:00:00Z', state: 'Closed', findingId: null },
    { id: id('33'), kind: 'RenewalLapsed', periodFirstDay: null, documentId: ENDED_PERMIT.id, createdAt: NOW, state: 'Open', findingId: LEAKING.item.id },
  ],
  canChange: true, canRecord: true,
};
/** A team is responsible. It has no limit, no document and no breach, and the person can only read it. */
export const NOISE: Details = {
  item: {
    ...WASTE_WATER.item, id: id('02'), version: 1, medium: 'Noise', name: 'Noise at the west fence', responsible: null, team: { id: NIGHT.id, name: NIGHT.name },
    fieldLabel: null, periodUnit: 'Week', periodEvery: 2, endsOn: '2027-06-30', counts: { total: 0, waiting: 0, missing: 0, within: 0, outside: 0, unjudged: 0 },
  },
  thresholds: [], documents: [], breaches: [], canChange: false, canRecord: false,
};

const measured = (firstDay: string, lastDay: string, more: Partial<Period>): Period => ({
  firstDay, lastDay, dueAt: '2027-02-05T20:59:59Z', state: 'Waiting', isLate: false, value: null, unit: 'bar', thresholdNumber: null, recordedAt: null,
  recordedBy: null, inspectionId: null, ...more,
});
export const WAITING_PERIOD = measured('2027-01-01', '2027-01-31', {});
export const MISSING_PERIOD = measured('2026-12-01', '2026-12-31', { state: 'Missing' });
export const OUTSIDE_PERIOD = measured('2026-11-01', '2026-11-30', {
  state: 'Outside', isLate: true, value: 7.25, thresholdNumber: 1, recordedAt: '2026-12-08T09:00:00Z', recordedBy: BORA.displayName, inspectionId: OPEN.id,
});
export const PERIODS = [WAITING_PERIOD, MISSING_PERIOD, OUTSIDE_PERIOD];

/** Every page of the environmental obligations has data. */
export const onEnvironment = (api: FakeApi, more: Record<string, Handler | Reply> = {}): FakeApi => {
  for (const one of [WASTE_WATER, NOISE]) {
    api.on({
      [`GET ${OBLIGATIONS}/${one.item.id}`]: () => one,
      [`GET ${OBLIGATIONS}/${one.item.id}/periods`]: () => (one === NOISE ? { items: [], total: 0 } : { items: PERIODS, total: 60 }),
    });
  }

  return api.on({ [`GET ${OBLIGATIONS}`]: () => ({ items: [WASTE_WATER.item, NOISE.item], total: 60 }), ...more });
};
