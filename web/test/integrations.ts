import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { OTHER_SITE, SITE } from './locations';
import { NORTH } from './people';

type Schemas = components['schemas'];

export const CONNECTIONS = `/orgs/${NORTH.id}/integrations/connectors`;

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;
const page = <T>(items: T[], total = items.length) => ({ items, total });

/** The purchasing system of the whole organization. */
export const PURCHASING_LINK: Schemas['ConnectorItem'] = {
  id: id('f101'), name: 'Purchasing of North', sourceSystem: 'north-erp', scopes: ['ReadDatasets', 'SendOrders', 'SendParts'],
  facilityIds: [SITE.id, OTHER_SITE.id], status: 'Active', createdAt: '2027-01-04T08:00:00Z', validUntil: '2027-07-04T08:00:00Z', revokedAt: null,
  webhookAddress: 'https://erp.north.test/messages', webhookEvents: ['OrderSent'], version: 3,
};
export const STORE_LINK: Schemas['ConnectorItem'] = {
  ...PURCHASING_LINK, id: id('f102'), name: 'Counting of the store', sourceSystem: 'store-scales', scopes: ['SendParts'], facilityIds: [SITE.id],
  status: 'Expired', validUntil: '2027-01-10T08:00:00Z', webhookAddress: null, webhookEvents: [], version: 1,
};
export const CLOSED_LINK: Schemas['ConnectorItem'] = {
  ...STORE_LINK, id: id('f103'), name: 'Old purchasing', sourceSystem: 'old-erp', status: 'Revoked', revokedAt: '2027-01-08T09:30:00Z', version: 2,
};
export const ALL_CONNECTIONS = [PURCHASING_LINK, STORE_LINK, CLOSED_LINK];

/** The integration centre for the browser tests. */
export const onIntegrations = (api: FakeApi) => api.on({
  [`GET ${CONNECTIONS}`]: () => page(ALL_CONNECTIONS, 60),
});
