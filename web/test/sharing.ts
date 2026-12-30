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

/** The state of the person, with a shift that runs now. */
export const sharingState = (session: Partial<Schemas['OwnSharing']> | null = null, policy = DECIDED): Schemas['SharingState'] => ({
  policy, session: session && { ...OWN_SESSION, ...session }, shifts: policy.terms ? [SHARING_SHIFT] : [],
});

/** The organization has decided about live positions, and the person shares nothing. */
export const onSharing = (api: FakeApi, more: Record<string, Handler | Reply> = {}): FakeApi => api.on({
  [`GET ${POLICY}`]: () => DECIDED,
  [`GET ${OWN}`]: () => sharingState(),
  ...more,
});
