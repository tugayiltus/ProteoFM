import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { OTHER_SITE, SITE } from './locations';
import { NORTH } from './people';

type Schemas = components['schemas'];

export const CONNECTIONS = `/orgs/${NORTH.id}/integrations/connectors`;

export const INBOX = `/orgs/${NORTH.id}/integrations/events`;

/** Stands for a key of the server. It looks like none on purpose. */
export const SHOWN_ONCE = 'only for this test';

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

/** Where the purchasing system itself is read and changed. */
export const PURCHASING = `${CONNECTIONS}/${PURCHASING_LINK.id}`;

export const SYNCED: Schemas['SyncResult'] = { applied: 12, repeated: 1240, outOfOrder: 2, failed: 3, skipped: 4 };
export const DIFFERENCES: Schemas['InboxDifferences'] = {
  compared: 40,
  differences: [
    { key: 'PO-1001', kind: 'Missing', theirs: 1, ours: null, state: null },
    { key: 'PO-1002', kind: 'Older', theirs: 5, ours: 3, state: 'Applied' },
    { key: 'PO-1003', kind: 'Newer', theirs: 6, ours: 8, state: 'Applied' },
    { key: 'PO-1004', kind: 'NotApplied', theirs: 2, ours: 2, state: 'Failed' },
    { key: 'PO-1005', kind: 'Unknown', theirs: null, ours: 9, state: 'Applied' },
  ],
  isCut: true,
};
export const TESTS = `/orgs/${NORTH.id}/integrations/test`;
/** The test message that the server puts into its queue. */
export const TEST_MESSAGE: Schemas['DeliveryItem'] = {
  id: id('f201'), connectorId: PURCHASING_LINK.id, sourceSystem: PURCHASING_LINK.sourceSystem, eventType: 'Test', state: 'Waiting', attempts: 0,
  nextTryAt: '2027-01-15T09:05:00Z', error: null, answerStatus: null, createdAt: '2027-01-15T09:05:00Z', sentAt: null, version: 1,
};

/** The integration centre for the browser tests. */
export const onIntegrations = (api: FakeApi) => api.on({
  [`GET ${CONNECTIONS}`]: () => page(ALL_CONNECTIONS, 60),
  [`POST ${CONNECTIONS}`]: (body) => {
    const connector = { ...PURCHASING_LINK, ...body as Partial<Schemas['ConnectorItem']>, id: id('f104'), webhookAddress: null, webhookEvents: [], version: 1 };
    return { connector, key: SHOWN_ONCE };
  },
  ...Object.fromEntries(ALL_CONNECTIONS.map((item) => [`GET ${CONNECTIONS}/${item.id}`, item])),
  [`POST ${PURCHASING}/key`]: () => ({ connector: { ...PURCHASING_LINK, version: 4 }, key: SHOWN_ONCE }),
  [`PUT ${PURCHASING}/webhook`]: (body) => {
    const { address, events, newSecret } = body as Schemas['WebhookChange'];
    const connector = { ...PURCHASING_LINK, webhookAddress: address, webhookEvents: events, version: 4 };
    return { connector, secret: newSecret || (address !== null && address !== PURCHASING_LINK.webhookAddress) ? SHOWN_ONCE : null };
  },
  [`POST ${PURCHASING}/sync`]: () => SYNCED,
  [`GET ${PURCHASING}/differences`]: () => DIFFERENCES,
  [`POST ${TESTS}`]: () => TEST_MESSAGE,
  [`GET ${INBOX}`]: (_body, _path, query) => page([], query?.get('connectorId') === PURCHASING_LINK.id && query?.get('state') === 'Failed' ? 3 : 0),
});
