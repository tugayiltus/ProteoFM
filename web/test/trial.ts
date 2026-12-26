import type { components } from '../src/api/schema';
import { SITE } from './locations';

type Entitlement = components['schemas']['Entitlement'];
type TrialAdministration = components['schemas']['TrialAdministration'];

/** An installation without trials, which is the default. */
export const NOT_OFFERED: Entitlement = {
  state: 'NotOffered', startedAt: null, endsAt: null, dataKeptUntil: null, canWrite: true, administration: null,
};

/** What the server gives to an administrator of the whole organization. */
export const ADMINISTRATION: TrialAdministration = {
  canStart: false, trialDays: 30, keepDataDays: 90, contactUrl: null, canAddSamples: false, samples: null,
};

export const AVAILABLE: Entitlement = { ...NOT_OFFERED, state: 'Available' };

// It starts and ends at 14:37 in Istanbul, because a trial ends to the minute and not with a day.
export const RUNNING: Entitlement = {
  ...NOT_OFFERED, state: 'Running', startedAt: '2026-12-31T11:37:00Z', endsAt: '2027-01-30T11:37:00Z',
};
export const ENDED_OPEN: Entitlement = { ...RUNNING, state: 'Ended' };
export const READ_ONLY: Entitlement = { ...ENDED_OPEN, canWrite: false };
export const CONTINUED: Entitlement = { ...RUNNING, state: 'Continued' };

export const SAMPLES: components['schemas']['SampleSummary'] = {
  id: '0199b3a0-0000-7000-8000-0000000000e1', createdAt: '2027-01-02T08:00:00Z', facilityId: SITE.id, records: 12, withRecordedTime: 2,
};

/** The same answer as an administrator gets it. */
export const forAdministrator = (entitlement: Entitlement, more: Partial<TrialAdministration> = {}): Entitlement =>
  ({ ...entitlement, administration: { ...ADMINISTRATION, ...more } });
