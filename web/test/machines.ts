import type { components } from '../src/api/schema';
import type { AssetSignals } from '../src/features/machines/machines';
import { BOOSTER, MOTOR } from './assets';
import { BY_HAND, COUNTING, SILENT } from './channels';
import type { FakeApi } from './fakeApi';
import { SITE } from './locations';
import { NORTH } from './people';
import { STANDING } from './reliability';
import { CLEANING, WATER } from './workCatalog';

type Schemas = components['schemas'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;

export const CODES = `/orgs/${NORTH.id}/machine-codes`;

/** The motor stops by itself, so this code opens a downtime and one work order. */
export const OVERLOAD: Schemas['MachineCodeItem'] = {
  id: id('ea01'), sourceSystem: 'plant-control', code: 'F-12', meaning: 'Motor overload', isDowntime: true,
  workType: { id: CLEANING.id, key: CLEANING.key, name: CLEANING.name }, category: { id: WATER.id, name: WATER.name }, priority: 'VeryHigh',
  changedByName: 'Ada Yılmaz', createdAt: '2026-12-01T08:00:00Z', version: 4,
};
export const WARM: Schemas['MachineCodeItem'] = {
  ...OVERLOAD, id: id('ea02'), code: 'W-3', meaning: 'Bearing is warm', isDowntime: false, workType: null, category: null, priority: null, version: 2,
};
/** A machine sent it for the first time, and nobody has said yet what it means. */
export const UNNAMED: Schemas['MachineCodeItem'] = {
  ...WARM, id: id('ea03'), code: 'X-9', meaning: null, changedByName: null, version: 1,
};
export const ALL_CODES = [OVERLOAD, WARM, UNNAMED];

export const DEVICES = `/orgs/${NORTH.id}/machine-devices`;

export const LINE: Schemas['MachineDeviceItem'] = {
  id: id('eb01'), sourceSystem: 'plant-control', key: 'line-2',
  asset: { id: BOOSTER.id, code: BOOSTER.code, name: BOOSTER.name, isSample: BOOSTER.isSample },
  facilityId: SITE.id, isActive: true, createdAt: '2026-12-01T08:00:00Z', version: 3,
};
export const RETIRED: Schemas['MachineDeviceItem'] = {
  ...LINE, id: id('eb02'), key: 'line-1', asset: { id: MOTOR.id, code: MOTOR.code, name: MOTOR.name, isSample: MOTOR.isSample }, isActive: false, version: 2,
};

export const EVENTS = `/orgs/${NORTH.id}/machine-events`;

/** The motor stopped, and everything went its usual way. */
export const STOPPED: Schemas['MachineEventItem'] = {
  id: id('ec01'), messageId: 'm-100', sourceSystem: LINE.sourceSystem, device: LINE.key, asset: LINE.asset, facilityId: LINE.facilityId,
  code: OVERLOAD.code, meaning: OVERLOAD.meaning, kind: 'Downtime', state: 'Opened',
  occurredAt: '2027-01-04T06:00:00Z', receivedAt: '2027-01-04T06:02:00Z', alarmId: id('ed01'), review: null,
  reviewedByName: null, reviewedAt: null, reviewNote: null, version: 1,
};
/** The machine says that something is over, but nothing was open. */
export const LOST_START: Schemas['MachineEventItem'] = {
  ...STOPPED, id: id('ec02'), messageId: 'm-101', code: UNNAMED.code, meaning: null, kind: 'Fault', state: 'Ended',
  occurredAt: '2027-01-04T07:00:00Z', receivedAt: '2027-01-04T07:01:00Z', alarmId: null, review: 'EndWithoutStart', version: 2,
};
export const CHECKED: Schemas['MachineEventItem'] = {
  ...LOST_START, id: id('ec03'), messageId: 'm-102', code: WARM.code, meaning: WARM.meaning, kind: 'Warning', review: 'OutOfOrder',
  reviewedByName: 'Bora Kaya', reviewedAt: '2027-01-04T08:00:00Z', reviewNote: 'The network was down', version: 3,
};

export const SIGNALS = `/orgs/${NORTH.id}/assets/${BOOSTER.id}/signals`;

/** The motor still stands, so the alarm has its downtime and its work. */
export const STOPPING: Schemas['MachineAlarmItem'] = {
  id: id('ed01'), sourceSystem: LINE.sourceSystem, device: LINE.key, code: OVERLOAD.code, meaning: OVERLOAD.meaning, kind: 'Downtime',
  openedAt: '2027-01-04T06:00:00Z', endedAt: null, downtimeId: STANDING.id, work: STANDING.values.work, version: 6,
};
/** A warning opens neither a downtime nor work. */
export const WARNING: Schemas['MachineAlarmItem'] = {
  ...STOPPING, id: id('ed02'), code: WARM.code, meaning: WARM.meaning, kind: 'Warning', openedAt: '2027-01-04T05:00:00Z',
  downtimeId: null, work: null, version: 1,
};
/** One submeter with all its values, one with a gap, and one of which nothing is known. */
const SUBMETERS: AssetSignals['submeters'] = [
  { id: id('ef01'), name: 'Pump power', unit: 'kWh', use: 168.5, useInGaps: 0, gapSeconds: 0, isComplete: true },
  { id: id('ef02'), name: 'Seal water', unit: 'm³', use: 20, useInGaps: 40, gapSeconds: 7200, isComplete: false },
  { id: id('ef03'), name: 'Heating', unit: 'kWh', use: null, useInGaps: 0, gapSeconds: 604_800, isComplete: false },
];
export const PUMP_SIGNALS: AssetSignals = {
  channels: [
    { channel: COUNTING.channel, lastValue: 1250.5, unit: 'pcs', lastQuality: 'Good' },
    { channel: SILENT.channel, lastValue: -4, unit: '°C', lastQuality: 'Uncertain' },
    { channel: BY_HAND.channel, lastValue: null, unit: 'pcs', lastQuality: null },
  ],
  submeters: SUBMETERS, openAlarms: [STOPPING, WARNING], openAlarmCount: 2,
};

/** Answers for every page about machines. */
export function onMachines(api: FakeApi) {
  return api.on({
    [`GET ${CODES}`]: (_body, _path, query) => {
      const isNamed = query?.get('isNamed');
      const items = ALL_CODES.filter(({ meaning }) => !isNamed || String(meaning !== null) === isNamed);
      return { items, total: items.length };
    },
    [`GET ${EVENTS}`]: (_body, _path, query) => {
      const items = query?.get('needsReview') === 'true' ? [LOST_START] : [LOST_START, CHECKED, STOPPED];
      return { items, total: items.length };
    },
    [`GET ${SIGNALS}`]: () => PUMP_SIGNALS,
    [`GET ${DEVICES}`]: () => ({ items: [LINE, RETIRED], total: 60 }),
  });
}
