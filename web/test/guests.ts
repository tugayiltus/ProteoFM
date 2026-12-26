import type { components } from '../src/api/schema';
import { BUILDING, OTHER_SITE, SITE } from './locations';
import { POS_FORM, POS_SERVICE, published, RIDE_FORM, RIDE_SERVICE } from './requestCatalog';

type Schemas = components['schemas'];

const id = (last: string) => `0199b3a0-0000-7000-8000-0000000000${last}`;

export const GUEST_CODE = '3C'.repeat(32);
export const TRACKING_KEY = '4D'.repeat(32);

export const guestService = (service: Schemas['CatalogService'], definition: Schemas['ProcedureDefinition']): Schemas['GuestServiceItem'] => ({
  id: service.id, versionId: published(service, definition).versionId, title: service.title, description: service.description, icon: service.icon, definition,
});
export const GUEST_POS = guestService(POS_SERVICE, POS_FORM);
export const GUEST_RIDE = guestService(RIDE_SERVICE, RIDE_FORM);
export const GUEST_PLACE: Schemas['GuestPlace'] = {
  organizationName: 'North', place: [SITE.name, BUILDING.name], services: [GUEST_POS, GUEST_RIDE],
};
export const GUEST_RECEIPT: Schemas['GuestReceipt'] = { trackingKey: TRACKING_KEY, status: 'Waiting' };
export const GUEST_STATUS: Schemas['GuestRequestStatus'] = {
  status: 'InProgress', serviceTitle: POS_SERVICE.title, title: 'Reader at the counter', description: 'It stays dark.', createdAt: '2026-12-26T09:00:00Z',
};

export const GUEST_LINK: Schemas['GuestLinkItem'] = {
  id: id('c1'), facilityId: SITE.id, locationId: BUILDING.id, place: [SITE.name, BUILDING.name],
  services: [{ id: POS_SERVICE.id, name: POS_SERVICE.title }, { id: RIDE_SERVICE.id, name: RIDE_SERVICE.title }],
  status: 'Active', createdAt: '2026-12-26T08:00:00Z', expiresAt: null, requests: 4, version: 5,
};
export const CLOSED_LINK: Schemas['GuestLinkItem'] = {
  ...GUEST_LINK, id: id('c2'), facilityId: OTHER_SITE.id, locationId: null, place: [OTHER_SITE.name], status: 'Revoked',
  expiresAt: '2027-01-25T08:00:00Z', requests: 0,
};
export const GUEST_LINKS = [GUEST_LINK, CLOSED_LINK];
export const OFFERED = GUEST_LINK.services;
export const CREATED_GUEST_LINK: Schemas['CreatedGuestLink'] = {
  link: GUEST_LINK,
  address: `https://fm.test/guest/requests/new#code=${GUEST_CODE}`,
  qrCode: '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 2 2"><rect width="2" height="2" fill="#fff"/><path d="M0 0h1v1H0z"/></svg>',
};
