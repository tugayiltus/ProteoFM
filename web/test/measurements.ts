import type { components } from '../src/api/schema';
import { BOOSTER } from './assets';
import type { FakeApi } from './fakeApi';
import { FLOOR, SITE } from './locations';
import { BORA } from './members';
import { NORTH } from './people';
import { NIGHT } from './teams';
import { INSPECTION } from './workCatalog';
import { CAN } from './workOrders';

type Schemas = components['schemas'];
type Measurement = Schemas['MeasurementDetails'];
type Reading = Schemas['MeasurementReadingItem'];
type Limit = Schemas['MeasurementLimitItem'];
type Alarm = Schemas['MeasurementAlarmItem'];
type Series = Schemas['MeasurementSeries'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;
const inspection = { id: INSPECTION.id, key: INSPECTION.key, name: INSPECTION.name };
const team = { id: NIGHT.id, name: NIGHT.name };

export const MEASUREMENTS = `/orgs/${NORTH.id}/measurements`;

export const THERMOMETER = { id: id('d2a1'), code: 'TH-01', name: 'Thermometer', isSample: false };

/** The limits that count now, and the version before them. */
export const LIMIT: Limit = {
  id: id('d2b2'), number: 2, validFrom: '2026-12-15T08:00:00Z', operator: 'Outside', lower: 2, upper: 8, makesWork: true,
  title: 'Check the cooling', priority: 'High', createdBy: BORA.displayName, createdAt: '2026-12-15T07:55:00Z',
};
export const OLD_LIMIT: Limit = {
  ...LIMIT, id: id('d2b1'), number: 1, validFrom: '2026-11-01T08:00:00Z', operator: 'Above', lower: null, upper: 10, makesWork: false,
  title: null, priority: null, createdAt: '2026-11-01T08:00:00Z',
};

const READING: Reading = {
  id: id('d2c1'), value: 9.1, observedAt: '2026-12-24T08:00:00Z', recordedAt: '2026-12-24T08:05:00Z', recordedBy: CAN.name, origin: null, externalId: null,
  work: null, device: THERMOMETER, reviewReason: null, review: null,
};
/** Measured after the device had gone out of use, so nobody trusts it yet. */
export const WAITING: Reading = { ...READING, id: id('d2c5'), value: 3, observedAt: '2026-12-25T08:00:00Z', reviewReason: 'DeviceOutOfUse' };
export const REFUSED: Reading = {
  ...READING, id: id('d2c4'), value: 40, observedAt: '2026-12-10T08:00:00Z', reviewReason: 'CalibrationEnded',
  review: { isAccepted: false, reason: 'The thermometer lay in the sun.', decidedBy: BORA.displayName, decidedAt: '2026-12-10T10:00:00Z' },
};
/** The newest first. */
export const READINGS: Reading[] = [
  WAITING, READING, REFUSED,
  { ...READING, id: id('d2c3'), value: 5.5, observedAt: '2026-12-08T08:00:00Z' },
  { ...READING, id: id('d2c2'), value: 5, observedAt: '2026-12-01T08:00:00Z' },
];

export const ALARM: Alarm = {
  id: id('d2d2'), limitId: LIMIT.id, readingId: READING.id, value: READING.value, startedAt: READING.observedAt, endingReadingId: null, endedAt: null,
  work: { id: id('d2f1'), number: '2026-00081', status: 'Open' },
};
const ENDED_ALARM: Alarm = {
  ...ALARM, id: id('d2d1'), limitId: OLD_LIMIT.id, value: 11.5, startedAt: '2026-11-10T08:00:00Z', endingReadingId: id('d2c0'),
  endedAt: '2026-11-11T08:00:00Z', work: null,
};

/** The cold store on the second floor. It is too warm, and one reading waits for a decision. */
export const COLD_STORE: Measurement = {
  measurement: {
    id: id('d211'), name: 'Cold store temperature', kind: 'Temperature', unit: '°C', decimals: 1, asset: null,
    location: { id: FLOOR.id, code: FLOOR.code, name: FLOOR.name }, facilityId: SITE.id, team, isActive: true,
    present: { value: READING.value, observedAt: READING.observedAt }, nextReadingAt: '2026-12-31T08:00:00Z', isOverdue: false,
    alarmSince: ALARM.startedAt, waitingReadings: 1,
  },
  version: 6, intervalDays: 7, readingTitle: 'Read the cold store', readingWorkType: inspection, readingWork: null, device: THERMOMETER,
  reviewsInvalidDevice: true, limit: LIMIT, alarm: ALARM,
};
/** A pressure that nobody has read yet, so a work order asks for it. It has no limits. */
export const PRESSURE: Measurement = {
  measurement: {
    ...COLD_STORE.measurement, id: id('d212'), name: 'Pump pressure', kind: 'Pressure', unit: 'bar', decimals: 2,
    asset: { id: BOOSTER.id, code: BOOSTER.code, name: BOOSTER.name, isSample: BOOSTER.isSample }, location: null,
    present: null, nextReadingAt: '2026-12-01T08:00:00Z', isOverdue: true, alarmSince: null, waitingReadings: 0,
  },
  version: 1, intervalDays: 30, readingTitle: 'Read the pressure', readingWorkType: inspection,
  readingWork: { id: id('d2f2'), number: '2026-00082', status: 'Assigned' }, device: null, reviewsInvalidDevice: true, limit: null, alarm: null,
};
/** A measurement that is not read any more. */
export const OLD_LIGHT: Measurement = {
  ...PRESSURE, measurement: { ...PRESSURE.measurement, id: id('d213'), name: 'Old light level', kind: 'Light', unit: 'lx', isActive: false, isOverdue: false },
  readingWork: null,
};
const ALL_MEASUREMENTS = [COLD_STORE, PRESSURE, OLD_LIGHT];

/** Three values that count. Between the last two nobody measured for more than two weeks. */
export const SERIES: Series = {
  unit: '°C', from: '2026-09-27T08:00:00Z', to: '2026-12-26T08:00:00Z', isCut: false,
  points: READINGS.filter(({ reviewReason }) => reviewReason === null).reverse().map(({ id: readingId, observedAt, value }) => (
    { readingId, observedAt, value, isOutside: readingId === READING.id, alarmId: readingId === READING.id ? ALARM.id : null }
  )),
  limits: [OLD_LIMIT, LIMIT], alarms: [ENDED_ALARM, ALARM],
};
const NO_SERIES: Series = { ...SERIES, points: [], limits: [], alarms: [] };

const listOf = <T>(items: T[]) => () => ({ items, total: items.length });

/** Answers for every measurement, its readings, its limits, its alarms and the list of all of them. */
export function onMeasurements(api: FakeApi) {
  api.on({
    [`GET ${MEASUREMENTS}`]: listOf(ALL_MEASUREMENTS.map(({ measurement }) => measurement)),
    [`GET ${MEASUREMENTS}/kinds`]: () => ['Light', 'Pressure', 'Temperature'],
  });
  for (const one of ALL_MEASUREMENTS) {
    const path = `GET ${MEASUREMENTS}/${one.measurement.id}`;
    const isRead = one === COLD_STORE;
    api.on({
      [path]: () => one,
      [`${path}/readings`]: listOf(isRead ? READINGS : []),
      [`${path}/limits`]: listOf(isRead ? [LIMIT, OLD_LIMIT] : []),
      [`${path}/alarms`]: listOf(isRead ? [ALARM, ENDED_ALARM] : []),
      [`${path}/series`]: () => (isRead ? SERIES : NO_SERIES),
    });
  }
  return api;
}
