import type { components } from '../src/api/schema';
import { BOOSTER, MOTOR } from './assets';
import { TAKEN_OFF } from './channels';
import type { Handler } from './fakeApi';
import { BORA } from './members';
import { NORTH } from './people';
import { referenceOf } from './risks';

type Pilot = components['schemas']['ConditionPilotItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;
const pilotsOf = (assetId: string) => `/orgs/${NORTH.id}/assets/${assetId}/condition-pilots`;
/** The motor has a sensor with values. No channel of the pump has any. */
export const PILOTS = pilotsOf(MOTOR.id);

/** The bearing was warm before two of the three failures in the test part. */
export const WARNED: Pilot = {
  id: id('f501'), asset: referenceOf(MOTOR), channel: { id: TAKEN_OFF.channel.id, name: TAKEN_OFF.channel.name, unit: '°C' },
  from: '2026-01-01', to: '2026-11-30', method: 'day_before_failure_against_normal_days', methodVersion: 1, windowHours: 24, horizonDays: 7,
  isWithoutRepairs: false,
  result: {
    splitAt: '2026-08-12T00:00:00Z', learningFailures: 4, testFailures: 5, normalPeriods: 48, confidence: 'Low', shortages: [],
    signal: {
      coveragePercent: 92.4, testCoveragePercent: 88.1, hoursWithoutValues: 610, gaps: 12,
      longestGaps: [{ startAt: '2026-09-03T00:00:00Z', endAt: '2026-09-09T00:00:00Z' }, { startAt: '2026-02-01T00:00:00Z', endAt: '2026-02-01T09:00:00Z' }],
    },
    pattern: { normalMean: 52, normalDeviation: 3.5, beforeFailureMean: 74, warningLine: 63 },
    model: {
      failures: 3, found: 2, missed: 1, unseen: 2, falseAlarms: 6, falseAlarmsPer30Days: 1.8, undecided: 1, shortestLeadHours: 11,
      medianLeadHours: 20.5, evaluatedHours: 2400,
    },
    modelReason: null,
    limit: {
      failures: 3, found: 0, missed: 3, unseen: 2, falseAlarms: 9, falseAlarmsPer30Days: 2.7, undecided: 0, shortestLeadHours: null,
      medianLeadHours: null, evaluatedHours: 2300,
    },
    limitReason: null,
  },
  createdBy: BORA.displayName, createdAt: '2026-12-30T09:00:00Z',
};
/** Too few failures and too few values, so there is no figure at all. The person who started it may not see work orders. */
export const TOO_LITTLE: Pilot = {
  ...WARNED, id: id('f502'), from: '2026-11-01', to: '2026-11-30', isWithoutRepairs: true, createdBy: null,
  result: {
    splitAt: '2026-11-21T00:00:00Z', learningFailures: 1, testFailures: 0, normalPeriods: 9, confidence: 'Insufficient',
    shortages: [
      { need: 'LearningFailures', found: 1, needed: 3 }, { need: 'TestFailures', found: 0, needed: 2 },
      { need: 'NormalPeriods', found: 9, needed: 14 }, { need: 'Coverage', found: 49.7, needed: 50 },
    ],
    signal: { coveragePercent: 61.2, testCoveragePercent: 49.7, hoursWithoutValues: 279, gaps: 1, longestGaps: [] },
    pattern: null, model: null, modelReason: null, limit: null, limitReason: null,
  },
};
/** The values before the failures were as always, and the channel has no limit. */
export const NOTHING_FOUND: Pilot = {
  ...WARNED, id: id('f503'),
  result: { ...WARNED.result, pattern: null, model: null, modelReason: 'NoDifference', limit: null, limitReason: 'NoLimit' },
};
export const ALL_PILOTS = [WARNED, TOO_LITTLE, NOTHING_FOUND];

export function pilotAnswers(): Record<string, Handler> {
  return {
    [`GET ${PILOTS}`]: () => ({ items: ALL_PILOTS, total: 60 }),
    [`GET ${pilotsOf(BOOSTER.id)}`]: () => ({ items: [], total: 0 }),
    ...Object.fromEntries(ALL_PILOTS.map((pilot) => [`GET ${PILOTS}/${pilot.id}`, () => pilot])),
  };
}
