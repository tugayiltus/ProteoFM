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

/** The organization has decided about live positions. */
export const onSharing = (api: FakeApi, more: Record<string, Handler | Reply> = {}): FakeApi => api.on({ [`GET ${POLICY}`]: () => DECIDED, ...more });
