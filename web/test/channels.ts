import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { COLD_STORE } from './measurements';
import { BORA } from './members';
import { CYCLES, HEAT } from './meters';
import { NORTH } from './people';

type Schemas = components['schemas'];
type Channel = Schemas['ChannelDetails'];

const id = (last: string) => `0199b3a0-0000-7000-8000-000000${last}`;

export const CHANNELS = `/orgs/${NORTH.id}/channels`;

export const UNITS: Schemas['QuantityUnits'][] = [
  { quantity: 'Energy', units: ['Wh', 'kWh', 'MWh'] },
  { quantity: 'Temperature', units: ['°C', 'K', '°F'] },
  { quantity: 'Pieces', units: ['pcs'] },
];

const meterOf = ({ meter: { id: meterId, name, unit, kind, asset, facilityId } }: typeof CYCLES): Schemas['ChannelMeter'] => (
  { id: meterId, name, unit, kind, asset, facilityId, isMeasurement: false, location: null }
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
};
/** The same cycles, read by people. It is there to compare. */
export const BY_HAND: Channel = {
  channel: {
    ...COUNTING.channel, id: id('e412'), name: 'Cycles by hand', source: 'Manual', sourceSystem: null, key: null, expectedSeconds: null,
    counts: false, lastSampleAt: null,
  },
  version: 2, needsReset: false, choices: COUNTING.choices,
};
/** A gateway in the cold store that has stopped sending. */
export const SILENT: Channel = {
  channel: {
    ...COUNTING.channel, id: id('e413'), name: 'Cold store sensor', source: 'Gateway', sourceSystem: 'gateway-1', key: 'cold.temperature',
    quantity: 'Temperature', unit: '°C', expectedSeconds: 60,
    meter: {
      ...meterOf(HEAT), id: COLD_STORE.measurement.id, name: COLD_STORE.measurement.name, unit: '°C', isMeasurement: true, asset: null,
      location: COLD_STORE.measurement.location,
    },
    lastSampleAt: '2026-12-29T08:00:00Z', isSilent: true,
  },
  version: 1, needsReset: false, choices: [],
};
/** A sensor that is not used any more. */
export const REMOVED: Channel = {
  ...COUNTING, channel: { ...COUNTING.channel, id: id('e414'), name: 'Old sensor', isActive: false, counts: false, isSubmeter: true },
};
const ALL_CHANNELS = [COUNTING, BY_HAND, SILENT, REMOVED];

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

/** Answers for the list and for every channel. */
export function onChannels(api: FakeApi) {
  api.on({
    [`GET ${CHANNELS}`]: () => ({ items: ALL_CHANNELS.map(({ channel }) => channel), total: ALL_CHANNELS.length }),
    [`GET ${CHANNELS}/units`]: () => UNITS,
  });
  for (const one of ALL_CHANNELS) {
    api.on({
      [`GET ${CHANNELS}/${one.channel.id}`]: () => one,
      [`GET ${CHANNELS}/${one.channel.id}/samples`]: () => ({ items: SAMPLES, total: 60 }),
    });
  }
  return api;
}
