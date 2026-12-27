import type { components } from '../src/api/schema';
import { BOOSTER, SCRAPPED } from './assets';
import type { FakeApi } from './fakeApi';
import { OTHER_SITE, SITE } from './locations';
import { onMeters } from './meters';
import { NORTH } from './people';
import { PUMP_CARE } from './vendors';

type Schemas = components['schemas'];
type Step = Schemas['AssetEventItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;
const root = (assetId: string) => `/orgs/${NORTH.id}/assets/${assetId}`;

export const EVENTS = `${root(BOOSTER.id)}/events`;
export const DEPRECIATION = `${root(BOOSTER.id)}/depreciation`;
export const PUT_BACK = `${root(SCRAPPED.id)}/reactivate`;

export const PURCHASE: Step = {
  id: id('e101'), kind: 'Purchase', occurredOn: '2025-12-15', endsOn: null, facilityId: SITE.id, facilityName: SITE.name, amount: 12000, currency: 'EUR',
  vendorId: PUMP_CARE.id, vendorName: PUMP_CARE.name, reference: 'INV-42', note: null, transferId: null, recordedBy: 'Ada Yilmaz',
  recordedAt: '2025-12-15T09:00:00Z',
};
export const WARRANTY: Step = {
  ...PURCHASE, id: id('e102'), kind: 'Warranty', occurredOn: '2026-01-01', endsOn: '2027-12-31', amount: null, currency: null, reference: null,
  note: 'Seals are not covered',
};
/** What a person sees without the rights to costs and vendors. */
export const PLAIN_PURCHASE: Step = { ...PURCHASE, amount: null, currency: null, vendorId: null, vendorName: null };

export const SCENARIO: Schemas['DepreciationScenario'] = {
  assetId: BOOSTER.id, currency: 'EUR', today: '2026-12-27', netValue: 9000,
  steps: [
    { number: 1, startsOn: '2026-01-01', endsOn: '2026-12-31', amount: 3000, netValue: 9000 },
    { number: 2, startsOn: '2027-01-01', endsOn: '2027-12-31', amount: 3000, netValue: 6000 },
  ],
  renewal: null,
};

export const TRANSFERS = `/orgs/${NORTH.id}/asset-transfers`;
/** Nobody has accepted yet. */
export const MOVE: Schemas['AssetTransferItem'] = {
  id: id('e201'), assetId: BOOSTER.id, assetCode: BOOSTER.code, assetName: BOOSTER.name, serialNumber: BOOSTER.serialNumber,
  fromFacilityId: SITE.id, fromFacilityName: SITE.name, toFacilityId: OTHER_SITE.id, toFacilityName: OTHER_SITE.name, toLocationId: null,
  status: 'Requested', reason: 'The hotel needs a stronger pump', requestedBy: 'Ada Yilmaz', requestedAt: '2026-12-20T09:00:00Z',
  fromAcceptedBy: null, fromAcceptedAt: null, toAcceptedBy: null, toAcceptedAt: null, serialChoice: null,
  closedBy: null, closedAt: null, closeReason: null, openWork: 2, version: 1,
};
export const HALF_ACCEPTED: Schemas['AssetTransferItem'] = {
  ...MOVE, fromAcceptedBy: 'Ada Yilmaz', fromAcceptedAt: '2026-12-21T09:00:00Z', version: 2,
};
export const REFUSED_MOVE: Schemas['AssetTransferItem'] = {
  ...MOVE, id: id('e202'), status: 'Refused', closedBy: 'Bora Kaya', closedAt: '2026-12-01T09:00:00Z', closeReason: 'No room for it', version: 2,
};

/** The life of the booster pump and of the asset that is out of use. */
export function onAssetLife(api: FakeApi) {
  return onMeters(api).on({
    [`GET ${EVENTS}`]: () => ({ items: [WARRANTY, PURCHASE], total: 2 }),
    [`GET ${root(SCRAPPED.id)}/events`]: () => ({ items: [], total: 0 }),
    [`GET ${DEPRECIATION}`]: () => SCENARIO,
    [`GET ${TRANSFERS}`]: () => ({ items: [MOVE, REFUSED_MOVE], total: 2 }),
  });
}
