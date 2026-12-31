import type { components } from '../src/api/schema';
import { PAGE_SIZE } from '../src/shell/useAddressFilter';
import type { FakeApi } from './fakeApi';
import { OTHER_SITE, SITE } from './locations';
import { BORA } from './members';
import { SMALL_SEAL } from './parts';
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

/** An order whose number of a part is unknown here. */
export const FAILED_ENTRY: Schemas['InboxItem'] = {
  id: id('f301'), connectorId: PURCHASING_LINK.id, sourceSystem: PURCHASING_LINK.sourceSystem, kind: 'Order', key: 'PO-2001', externalVersion: 4,
  facilityId: SITE.id, facilityName: SITE.name, state: 'Failed', attempts: 2, error: 'validation.failed', errorFields: ['lines[0].sku: not_supported'],
  receivedAt: '2027-01-12T08:15:00Z', appliedAt: null, purchaseOrderId: null, version: 2,
};
export const LATE_ENTRY: Schemas['InboxItem'] = {
  ...FAILED_ENTRY, id: id('f302'), kind: 'Stock', key: 'count-of-monday', externalVersion: 1, state: 'OutOfOrder', attempts: 1, error: null, errorFields: [], version: 1,
};
export const APPLIED_ENTRY: Schemas['InboxItem'] = {
  ...LATE_ENTRY, id: id('f303'), kind: 'Order', key: 'PO-2000', state: 'Applied', appliedAt: '2027-01-12T08:16:00Z', purchaseOrderId: id('f399'),
};
export const ALL_ENTRIES = [FAILED_ENTRY, LATE_ENTRY, APPLIED_ENTRY];
/** The outside system wrote HTML and an address into its note. Both have to stay text. */
export const OUTSIDE_NOTE = '<b>Read</b> https://note.north.test/here';
const contentOf = ({ kind, key, externalVersion, facilityId }: Schemas['InboxItem']): Schemas['InboxDetails']['content'] => ({
  kind, key, version: externalVersion, facilityId,
  ...(kind === 'Stock' ? { stock: { warehouseCode: 'MAIN', at: '2027-01-11T06:00:00Z', items: [{ code: 'N-77', quantity: 4 }] } } : {
    order: {
      supplierCode: 'V-1', warehouseCode: 'MAIN', currency: 'EUR', deliveryAddress: 'Dock 2', invoiceAddress: 'Office 1',
      lines: [{ quantity: 3, sku: 'UNKNOWN-1' }], note: OUTSIDE_NOTE,
    },
  }),
});

export const DELIVERIES = `/orgs/${NORTH.id}/integrations/deliveries`;
/** Every try of this message is over. */
export const FAILED_MESSAGE: Schemas['DeliveryItem'] = {
  ...TEST_MESSAGE, id: id('f202'), eventType: 'OrderSent', state: 'Failed', attempts: 6, nextTryAt: null, error: 'HttpRequestException', answerStatus: 500,
  createdAt: '2027-01-12T09:00:00Z', version: 7,
};
export const REPEATED_MESSAGE: Schemas['DeliveryItem'] = {
  ...FAILED_MESSAGE, id: id('f203'), eventType: 'OrderCancelled', attempts: 1, nextTryAt: '2027-01-15T10:00:00Z', answerStatus: null, version: 2,
};
export const ALL_MESSAGES = [TEST_MESSAGE, FAILED_MESSAGE, REPEATED_MESSAGE];
const detailsOf = (item: Schemas['DeliveryItem']): Schemas['DeliveryDetails'] => ({
  item, payload: { type: item.eventType, number: 'PO-1' }, answer: item.answerStatus === null ? null : '<h1>Broken</h1>',
});

export const REVIEWS = `/orgs/${NORTH.id}/integrations/sku-reviews`;
export const OPEN_REVIEW: Schemas['SkuReviewItem'] = {
  id: id('f401'), sourceSystem: PURCHASING_LINK.sourceSystem, vendorId: id('f498'), vendorName: 'Harbour Seals', outsideCode: 'HS-2500', sku: 'SEAL-2S',
  name: 'Seal, 25 mm', reason: 'UnknownSku', state: 'Open', partId: null, partSku: null, partName: null, seenAt: '2027-01-12T07:00:00Z',
  decidedAt: null, version: 1,
};
/** It came with a report of stock, so nobody knows its vendor. */
export const STOCK_REVIEW: Schemas['SkuReviewItem'] = {
  ...OPEN_REVIEW, id: id('f402'), vendorId: null, vendorName: null, outsideCode: 'HS-9999', sku: null, name: null, reason: 'UnknownCode',
};
export const SOLVED_REVIEW: Schemas['SkuReviewItem'] = {
  ...OPEN_REVIEW, id: id('f403'), outsideCode: 'HS-4000', sku: 'SEAL-40', name: null, reason: 'WrongPrice', state: 'Resolved', version: 2,
};
export const ALL_REVIEWS = [OPEN_REVIEW, STOCK_REVIEW, SOLVED_REVIEW];

/** The system of the personnel department. It sends absences and certificates, and nothing else. */
export const PERSONNEL_LINK: Schemas['ConnectorItem'] = {
  ...PURCHASING_LINK, id: id('f105'), name: 'Personnel of North', sourceSystem: 'north-hr', scopes: ['SendPeople'], webhookAddress: null, webhookEvents: [], version: 1,
};
export const MATCHES = `/orgs/${NORTH.id}/integrations/people`;
export const MATCHED: Schemas['OutsidePersonItem'] = {
  id: id('f501'), sourceSystem: PERSONNEL_LINK.sourceSystem, outsideId: 'P-1007', membershipId: BORA.id, name: BORA.displayName, createdAt: '2027-01-11T07:00:00Z',
};

const matching = <T extends { state: string; connectorId: string }>(items: readonly T[], query: URLSearchParams | undefined) => items.filter((item) => (
  item.state === (query?.get('state') ?? item.state) && item.connectorId === (query?.get('connectorId') ?? item.connectorId)
));

/** The integration centre for the browser tests. */
export const onIntegrations = (api: FakeApi) => api.on({
  // The list has several pages. A filter reads all of them at once, and then these are all.
  [`GET ${CONNECTIONS}`]: (_body, _path, query) => page(ALL_CONNECTIONS, query?.get('pageSize') === String(PAGE_SIZE) ? 60 : ALL_CONNECTIONS.length),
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
  // The number of failed entries is asked with a page of one row.
  [`GET ${INBOX}`]: (_body, _path, query) => (query?.get('pageSize') === '1'
    ? page([], query.get('connectorId') === PURCHASING_LINK.id && query.get('state') === 'Failed' ? 3 : 0)
    : page(matching(ALL_ENTRIES, query))),
  ...Object.fromEntries(ALL_ENTRIES.map((item) => [`GET ${INBOX}/${item.id}`, { item, content: contentOf(item) }])),
  [`POST ${INBOX}/${FAILED_ENTRY.id}/replay`]: () => ({ ...FAILED_ENTRY, state: 'Applied', version: 3 }),
  [`POST ${INBOX}/${FAILED_ENTRY.id}/dismiss`]: () => ({ ...FAILED_ENTRY, state: 'Dismissed', version: 3 }),
  [`GET ${REVIEWS}`]: (_body, _path, query) => page(ALL_REVIEWS.filter(({ state }) => state === (query?.get('state') ?? state))),
  [`POST ${REVIEWS}/${OPEN_REVIEW.id}/map`]: () => ({
    ...OPEN_REVIEW, state: 'Mapped', partId: SMALL_SEAL.id, partSku: SMALL_SEAL.sku, partName: SMALL_SEAL.name, decidedAt: '2027-01-15T09:00:00Z', version: 2,
  }),
  [`POST ${REVIEWS}/${OPEN_REVIEW.id}/dismiss`]: () => ({ ...OPEN_REVIEW, state: 'Dismissed', decidedAt: '2027-01-15T09:00:00Z', version: 2 }),
  [`GET ${MATCHES}`]: () => page([MATCHED]),
  [`GET ${DELIVERIES}`]: (_body, _path, query) => page(matching(ALL_MESSAGES, query)),
  ...Object.fromEntries(ALL_MESSAGES.map((item) => [`GET ${DELIVERIES}/${item.id}`, detailsOf(item)])),
  [`POST ${DELIVERIES}/${FAILED_MESSAGE.id}/replay`]: () => ({ ...FAILED_MESSAGE, state: 'Waiting', nextTryAt: null, version: 8 }),
});
