import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { OTHER_SITE, SITE } from './locations';
import { COLD_STORE } from './measurements';
import { BORA } from './members';
import { CYCLES, HEAT, METERS } from './meters';
import { NORTH } from './people';

type Schemas = components['schemas'];
type Channel = Schemas['ChannelDetails'];
type Placement = Schemas['SensorPlacement'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;

export const CHANNELS = `/orgs/${NORTH.id}/channels`;

export const UNITS: Schemas['QuantityUnits'][] = [
  { quantity: 'Energy', units: ['Wh', 'kWh', 'MWh'] },
  { quantity: 'Temperature', units: ['°C', 'K', '°F'] },
  { quantity: 'Pieces', units: ['pcs'] },
];

const meterOf = ({ meter: { id: meterId, name, unit, kind, asset, facilityId } }: typeof CYCLES): Schemas['ChannelMeter'] => (
  { id: meterId, name, unit, kind, asset, facilityId, isMeasurement: false, location: null }
);

/** A sensor that has been at its place from the beginning and is still there. */
const placed = (channelId: string, meter: Schemas['ChannelMeter'], more: Partial<Placement> = {}): Placement => (
  { channelId, meter, installedAt: null, removedAt: null, removedBy: null, reason: null, ...more }
);

/** The controller of the pump counts its cycles every 15 minutes. */
export const COUNTING: Channel = {
  channel: {
    id: id('e411'), name: 'Pump controller', meter: meterOf(CYCLES), quantity: 'Pieces', unit: 'pcs', source: 'Machine',
    sourceSystem: 'plant-control', key: 'pump.cycles', expectedSeconds: 900, isSubmeter: false, isActive: true, counts: true,
    lastSampleAt: '2026-12-30T08:00:00Z', isSilent: false,
  },
  version: 5, needsReset: false,
  choices: [{ channelId: id('e411'), channelName: 'Pump controller', validFrom: '2026-12-01T08:00:00Z', chosenBy: null, reason: null }],
  placements: [placed(id('e411'), meterOf(CYCLES))], hidesPlacements: false,
};
/** The same cycles, read by people. It is there to compare. */
export const BY_HAND: Channel = {
  channel: {
    ...COUNTING.channel, id: id('e412'), name: 'Cycles by hand', source: 'Manual', sourceSystem: null, key: null, expectedSeconds: null,
    counts: false, lastSampleAt: null,
  },
  version: 2, needsReset: false, choices: COUNTING.choices, placements: [], hidesPlacements: false,
};
const COLD_METER: Schemas['ChannelMeter'] = {
  ...meterOf(HEAT), id: COLD_STORE.measurement.id, name: COLD_STORE.measurement.name, unit: '°C', isMeasurement: true, asset: null,
  location: COLD_STORE.measurement.location,
};
/** A gateway in the cold store that has stopped sending. */
export const SILENT: Channel = {
  channel: {
    ...COUNTING.channel, id: id('e413'), name: 'Cold store sensor', source: 'Gateway', sourceSystem: 'gateway-1', key: 'cold.temperature',
    quantity: 'Temperature', unit: '°C', expectedSeconds: 60,
    meter: COLD_METER,
    lastSampleAt: '2026-12-29T08:00:00Z', isSilent: true,
  },
  version: 1, needsReset: false, choices: [], placements: [placed(id('e413'), COLD_METER)], hidesPlacements: false,
};
/** A sensor that is not used any more. */
export const REMOVED: Channel = {
  ...COUNTING, channel: { ...COUNTING.channel, id: id('e414'), name: 'Old sensor', isActive: false, counts: false, isSubmeter: true },
  placements: [placed(id('e414'), meterOf(CYCLES))],
};
/** A sensor that was in the cold store first, and was taken off the pump afterwards. */
export const TAKEN_OFF: Channel = {
  ...COUNTING,
  channel: {
    ...COUNTING.channel, id: id('e415'), name: 'Bearing sensor', key: 'pump.bearing', quantity: 'Temperature', unit: '°C', meter: meterOf(HEAT),
    isActive: false, counts: false,
  },
  version: 7, choices: [],
  placements: [
    placed(id('e415'), meterOf(HEAT), {
      installedAt: '2026-12-10T08:00:00Z', removedAt: '2026-12-28T08:00:00Z', removedBy: BORA.displayName, reason: 'The bearing is replaced',
    }),
    placed(id('e416'), COLD_METER, { removedAt: '2026-12-10T07:00:00Z', reason: 'Needed at the pump' }),
  ],
  hidesPlacements: true,
};
const ALL_CHANNELS = [COUNTING, BY_HAND, SILENT, REMOVED, TAKEN_OFF];

/** After somebody has let the readings by hand count. */
export const CHOSEN: Channel = {
  ...BY_HAND, channel: { ...BY_HAND.channel, counts: true }, version: 3,
  choices: [
    { channelId: BY_HAND.channel.id, channelName: 'Cycles by hand', validFrom: '2026-12-30T09:00:00Z', chosenBy: BORA.displayName, reason: 'The sensor is broken' },
    ...COUNTING.choices,
  ],
};

/** What the server says about a value that it would take. */
export const TAKEN: Schemas['SampleResult'] = {
  index: 0, channel: 'pump.cycles', observedAt: '2026-12-30T08:00:00Z', outcome: 'Stored', reason: null, meterValue: 41_500, meterUnit: 'cycles',
};

const sample = (time: string, value: number, quality: Schemas['ChannelSample']['quality']): Schemas['ChannelSample'] => (
  { observedAt: `2026-12-30T${time}:00Z`, receivedAt: `2026-12-30T${time}:05Z`, value, meterValue: value, quality }
);
/** The newest values, the newest first. */
export const SAMPLES = [sample('08:00', 41_000, 'Good'), sample('07:45', 40_990, 'Uncertain'), sample('07:30', 0, 'Bad')];

type Break = Schemas['ConnectionEvent'];
/** The gateway of the cold store is lost now, and was lost for a night before. */
export const LOST_NOW: Break = {
  id: id('e451'), lastSampleAt: '2026-12-29T06:00:00Z', openedAt: '2026-12-29T07:00:00Z', endedAt: null, nextSampleAt: null,
};
export const LOST_BEFORE: Break = {
  id: id('e452'), lastSampleAt: '2026-12-20T18:00:00Z', openedAt: '2026-12-20T19:00:00Z', endedAt: '2026-12-21T06:00:05Z',
  nextSampleAt: '2026-12-21T06:00:00Z',
};
/** Nobody waited for values any more, because the sensor was removed. */
export const LOST_UNTIL_REMOVED: Break = {
  ...LOST_BEFORE, id: id('e453'), endedAt: '2026-12-28T08:00:00Z', nextSampleAt: null,
};
const BREAKS = new Map([[SILENT, [LOST_NOW, LOST_BEFORE]], [TAKEN_OFF, [LOST_UNTIL_REMOVED]]]);

const part = (day: string, use: number | null, more: Partial<Schemas['SeriesPart']> = {}): Schemas['SeriesPart'] => ({
  startAt: `2026-12-${day}T21:00:00Z`, endAt: `2026-12-${Number(day) + 1}T21:00:00Z`, use, isEstimated: false, average: null, lowest: null,
  highest: null, good: 96, uncertain: 0, bad: 0, lower: 0, gapSeconds: 0, ...more,
});
/** Three days in Istanbul. On the second one the source was silent, and the third one is partly estimated. */
export const CYCLES_SERIES: Schemas['Series'] = {
  meter: COUNTING.channel.meter, unit: 'cycles', timeZone: 'Europe/Istanbul', step: 'Day', use: 300, useInGaps: 80, gapSeconds: 100_800,
  isComplete: false,
  sources: [{ channelId: COUNTING.channel.id, name: 'Pump controller', startAt: '2026-12-01T21:00:00Z', endAt: '2026-12-04T21:00:00Z' }],
  parts: [
    part('10', 200), part('11', null, { good: 0, gapSeconds: 86_400 }), part('12', 100, { isEstimated: true, uncertain: 2, bad: 1, lower: 1, gapSeconds: 14_400 }),
  ],
};
/** Two days in the cold store, without a gap. */
export const COLD_SERIES: Schemas['Series'] = {
  ...CYCLES_SERIES, meter: SILENT.channel.meter, unit: '°C', use: null, useInGaps: 0, gapSeconds: 0, isComplete: true, sources: [],
  parts: [
    part('10', null, { average: 4, lowest: 2, highest: 6 }), part('11', null, { average: 5, lowest: 3, highest: 9 }),
  ],
};

/** Nobody measured the heat of the motor in this time. */
const HEAT_SERIES: Schemas['Series'] = { ...COLD_SERIES, meter: meterOf(HEAT), parts: [] };

/** A submeter of the pump, and a second site whose values are incomplete. */
export const ENERGY: Schemas['EnergyReport'] = {
  from: '2026-12-01', to: '2026-12-07', unit: 'kWh',
  facilities: [
    { id: SITE.id, name: SITE.name, timeZone: 'Europe/Istanbul', use: 1200, useInGaps: 0, gapSeconds: 0, isComplete: true },
    { id: OTHER_SITE.id, name: OTHER_SITE.name, timeZone: 'Europe/Istanbul', use: 300, useInGaps: 50, gapSeconds: 7200, isComplete: false },
  ],
  assets: [
    { facilityId: SITE.id, asset: CYCLES.meter.asset, isSubmeter: true, use: 400, useInGaps: 0, gapSeconds: 0, isComplete: true },
    { facilityId: OTHER_SITE.id, asset: HEAT.meter.asset, isSubmeter: false, use: 300, useInGaps: 50, gapSeconds: 7200, isComplete: false },
  ],
};

/** Answers for the list and for every channel. */
export function onChannels(api: FakeApi) {
  api.on({
    [`GET ${CHANNELS}`]: (_body, _path, query) => {
      const meterId = query?.get('meterId');
      const assetId = query?.get('assetId');
      const items = ALL_CHANNELS.map(({ channel }) => channel)
        .filter(({ meter }) => (!meterId || meter.id === meterId) && (!assetId || meter.asset?.id === assetId));
      return { items, total: items.length };
    },
    [`GET ${CHANNELS}/units`]: () => UNITS,
    [`GET /orgs/${NORTH.id}/energy`]: () => ENERGY,
    [`GET ${METERS}/${CYCLES.meter.id}/series`]: () => CYCLES_SERIES,
    [`GET ${METERS}/${COLD_STORE.measurement.id}/series`]: () => COLD_SERIES,
    [`GET ${METERS}/${HEAT.meter.id}/series`]: () => HEAT_SERIES,
  });
  for (const one of ALL_CHANNELS) {
    api.on({
      [`GET ${CHANNELS}/${one.channel.id}`]: () => one,
      [`GET ${CHANNELS}/${one.channel.id}/samples`]: () => ({ items: SAMPLES, total: 60 }),
      [`GET ${CHANNELS}/${one.channel.id}/connection-events`]: () => {
        const items = BREAKS.get(one) ?? [];
        return { items, total: items.length };
      },
    });
  }
  return api;
}
