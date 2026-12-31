import type { components } from '../src/api/schema';
import { BOOSTER, MOTOR } from './assets';
import type { FakeApi } from './fakeApi';
import { SITE } from './locations';
import { NORTH } from './people';
import { NIGHT } from './teams';
import { INSPECTION, WATER } from './workCatalog';
import { CAN } from './workOrders';

type Schemas = components['schemas'];
type Meter = Schemas['MeterDetails'];
type Rule = Schemas['MeterRuleDetails'];
type Line = Schemas['MeterHistoryItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;
const reference = ({ id: assetId, code, name, isSample }: Schemas['AssetReference']) => ({ id: assetId, code, name, isSample });
const team = { id: NIGHT.id, name: NIGHT.name };
const inspection = { id: INSPECTION.id, key: INSPECTION.key, name: INSPECTION.name };

export const METERS = `/orgs/${NORTH.id}/meters`;

/** A rule by use that is close to its target. */
export const BY_USE: Rule = {
  id: id('c701'), version: 1, condition: 'EveryUse', threshold: 30_000, isActive: true, title: 'Change the seal', description: 'Take the new seal.',
  workType: inspection, category: { id: WATER.id, name: WATER.name }, priority: 'High', team,
  use: { lastValue: 12_500, lastAt: '2026-11-02T08:00:00Z', target: 42_500, remaining: 1_500 }, openWork: null,
};
/** A rule whose target is reached, with the work that it made. */
export const REACHED: Rule = {
  ...BY_USE, id: id('c702'), threshold: 10_000, title: 'Grease the bearing', category: null,
  use: { lastValue: 30_500, lastAt: null, target: 40_500, remaining: -500 },
  openWork: { id: id('c7f1'), number: '2026-00071', status: 'Open' },
};
/** The cycles of the pump. */
export const CYCLES: Meter = {
  meter: {
    id: id('c711'), name: 'Pump cycles', unit: 'cycles', kind: 'Counter', asset: reference(BOOSTER), facilityId: SITE.id, isActive: true,
    present: { value: 41_000, observedAt: '2026-12-20T08:00:00Z' }, nextReadingAt: '2027-01-19T08:00:00Z', isOverdue: false,
  },
  version: 4, intervalDays: 30, readingTitle: 'Read the cycles', readingWorkType: inspection, readingTeam: team, readingWork: null,
  rules: [BY_USE, REACHED],
};
/** A temperature that nobody has read yet, so a work order asks for it. */
export const HEAT: Meter = {
  meter: {
    id: id('c712'), name: 'Motor temperature', unit: '°C', kind: 'Gauge', asset: reference(MOTOR), facilityId: SITE.id, isActive: true,
    present: null, nextReadingAt: '2026-12-01T08:00:00Z', isOverdue: true,
  },
  version: 1, intervalDays: 7, readingTitle: 'Read the temperature', readingWorkType: inspection, readingTeam: team,
  readingWork: { id: id('c7f2'), number: '2026-00072', status: 'Assigned' }, rules: [],
};
/** A meter that is not read any more. */
export const OLD_HOURS: Meter = {
  ...CYCLES, meter: { ...CYCLES.meter, id: id('c713'), name: 'Old hours', unit: 'h', isActive: false }, rules: [],
};
const ALL_METERS = [HEAT, CYCLES, OLD_HOURS];

const LINE: Line = {
  id: id('c721'), kind: 'Reading', epoch: 0, value: 41_000, observedAt: '2026-12-20T08:00:00Z', recordedAt: '2026-12-20T08:05:00Z', recordedBy: CAN.name,
  work: null, correctsId: null, correctedById: null, reason: null,
};
/** The newest first: a reading, a correction with the wrong value beside it, and the reading at a maintenance. */
export const LINES: Line[] = [
  LINE,
  { ...LINE, id: id('c722'), value: 38_000, observedAt: '2026-12-01T08:00:00Z', correctsId: id('c723'), reason: 'Two digits were swapped.' },
  { ...LINE, id: id('c723'), value: 39_000, observedAt: '2026-12-01T08:00:00Z', correctedById: id('c722') },
  { ...LINE, id: id('c724'), value: 12_500, observedAt: '2026-11-02T08:00:00Z', work: { id: id('c7f3'), number: '2026-00060', status: 'Closed' } },
];
/** The history of a counter that was replaced. */
export const RESET_LINE: Line = {
  ...LINE, id: id('c725'), kind: 'Reset', epoch: 1, value: 0, observedAt: '2026-12-21T08:00:00Z', reason: 'The counter was replaced.',
};

/** Answers for every meter, its history and the list of all of them. */
export function onMeters(api: FakeApi) {
  api.on({ [`GET ${METERS}`]: () => ({ items: ALL_METERS.map(({ meter }) => meter), total: ALL_METERS.length }) });
  for (const one of ALL_METERS) {
    const lines = one === CYCLES ? LINES : [];
    api.on({
      [`GET ${METERS}/${one.meter.id}`]: () => one,
      [`GET ${METERS}/${one.meter.id}/history`]: () => ({ items: lines, total: lines.length }),
    });
  }
  return api;
}
