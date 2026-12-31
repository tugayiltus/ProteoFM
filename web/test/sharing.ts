import type { components } from '../src/api/schema';
import type { FakeApi, Handler, Reply } from './fakeApi';
import { NORTH } from './people';

type Schemas = components['schemas'];

export const POLICY = `/orgs/${NORTH.id}/location-sharing-policy`;

export const TERMS: Schemas['SharingTerms'] = {
  purpose: 'Send the nearest technician to an emergency.', audience: 'Site', samplingSeconds: 60, retentionHours: 24,
};
export const DECIDED: Schemas['SharingPolicyItem'] = { number: 3, terms: TERMS, decidedAt: '2027-01-04T06:00:00Z' };
export const UNDECIDED: Schemas['SharingPolicyItem'] = { number: 0, terms: null, decidedAt: null };

export const OWN = `/orgs/${NORTH.id}/profile/location-sharing`;

export const SHARING_SHIFT: Schemas['SharingShift'] = {
  shiftId: '5a1f0000-0000-4000-8000-000000000001', shiftName: 'Early shift', facilityId: '5a1f0000-0000-4000-8000-000000000002',
  facilityName: 'Harbour site', startsAt: '2027-01-04T06:00:00Z', endsAt: '2099-01-04T14:00:00Z',
};
export const OWN_SESSION: Schemas['OwnSharing'] = {
  id: '5a1f0000-0000-4000-8000-000000000003', shiftName: SHARING_SHIFT.shiftName, facilityName: SHARING_SHIFT.facilityName,
  startedAt: '2027-01-04T06:05:00Z', endsAt: SHARING_SHIFT.endsAt, isPaused: false, needsConsent: false, isThisDevice: true, lastPointAt: null,
};

/** An earlier session of the person, with one position that is still kept. */
export const SHARING_SESSION: Schemas['SharingSessionItem'] = {
  id: '5a1f0000-0000-4000-8000-000000000004', shiftName: 'Late shift', facilityName: SHARING_SHIFT.facilityName, startedAt: '2027-01-03T14:00:00Z',
  endedAt: '2027-01-03T22:00:00Z', endReason: 'ShiftOver', policyNumber: DECIDED.number, pointCount: 1,
};
export const SHARING_POINT: Schemas['SharingPointItem'] = {
  latitude: 41.0123, longitude: 29.0456, accuracyMeters: 12, measuredAt: '2027-01-03T21:59:00Z', receivedAt: '2027-01-03T21:59:01Z',
  keepUntil: '2027-01-04T21:59:00Z', isOld: false, isInaccurate: false,
};
export const SHARING_LOOK: Schemas['SharingLookItem'] = {
  sessionId: SHARING_SESSION.id, viewer: { id: '5a1f0000-0000-4000-8000-000000000005', name: 'Example Dispatcher', isActive: true },
  firstAt: '2027-01-03T15:00:00Z', lastAt: '2027-01-03T18:30:00Z', count: 3,
};

/** The state of the person, with a shift that runs now. */
export const sharingState = (session: Partial<Schemas['OwnSharing']> | null = null, policy = DECIDED): Schemas['SharingState'] => ({
  policy, session: session && { ...OWN_SESSION, ...session }, shifts: policy.terms ? [SHARING_SHIFT] : [],
});

export const BOARD = `/orgs/${NORTH.id}/dispatch/live`;

const measured = (secondsAgo: number) => new Date(Date.now() - secondsAgo * 1000).toISOString();

/** Somebody with a new position. */
export const livePerson = (more: Partial<Schemas['LivePerson']> = {}): Schemas['LivePerson'] => ({
  sessionId: OWN_SESSION.id, person: { id: '5a1f0000-0000-4000-8000-000000000006', name: 'Example Technician', isActive: true }, isPaused: false,
  endsAt: SHARING_SHIFT.endsAt,
  point: { latitude: 41.0123, longitude: 29.0456, accuracyMeters: 12, measuredAt: measured(20), isOld: false, isInaccurate: false }, ...more,
});

export const liveBoard = (...people: Schemas['LivePerson'][]): Schemas['LiveBoard'] => ({
  isCollecting: true, samplingSeconds: TERMS.samplingSeconds, at: measured(0), people,
});

/** The organization has decided about live positions, and the person shares nothing. */
export const onSharing = (api: FakeApi, more: Record<string, Handler | Reply> = {}): FakeApi => api.on({
  [`GET ${POLICY}`]: () => DECIDED,
  [`GET ${OWN}`]: () => sharingState(),
  [`GET ${OWN}/sessions`]: () => ({ items: [SHARING_SESSION], total: 1 }),
  [`GET ${OWN}/sessions/${SHARING_SESSION.id}/points`]: () => ({ items: [SHARING_POINT], total: 1 }),
  [`GET ${OWN}/looks`]: () => ({ items: [SHARING_LOOK], total: 1 }),
  [`GET ${BOARD}`]: () => liveBoard(livePerson()),
  ...more,
});
