import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { SITE } from './locations';
import { ADA } from './members';
import { LARGE_SEAL, MAIN_STORE, SHELF, SMALL_SEAL } from './parts';
import { NORTH } from './people';
import { FLOW_WORKS, onVendors, PUMP_CARE } from './vendors';
import { HEATING, WATER } from './workCatalog';
import { PUMP_CHECK } from './workOrders';

type Schemas = components['schemas'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;
const page = <T>(items: T[], total = items.length) => ({ items, total });

export const REQUESTS = `/orgs/${NORTH.id}/purchase-requests`;
export const QUEUES = `/orgs/${NORTH.id}/purchase-queues`;
export const COMPARISONS = `/orgs/${NORTH.id}/purchase-comparisons`;
export const OFFERS = `/orgs/${NORTH.id}/supplier-offers`;
export const PURCHASE_NEEDS = `/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}/purchase-needs`;

const rights = (...permissions: Schemas['Permission'][]) => permissions.map((permission) => ({ permission, facilityIds: null }));
/** A technician asks for parts and may do nothing else with the purchases. */
export const ASKING = rights('ViewLocations', 'ViewStock', 'ViewWorkOrders', 'RequestPurchases');
/** A purchaser buys, and never approves. */
export const BUYING = rights('ViewLocations', 'ViewStock', 'ViewStockCosts', 'ViewVendors', 'RequestPurchases', 'ManagePurchases');
/** Whoever approves may do everything with the purchases. */
export const APPROVING: Schemas['Account']['permissions'] = [...BUYING, ...rights('ApprovePurchases', 'ReceiveStock')];

export const MAINTENANCE_QUEUE: Schemas['PurchaseQueueItem'] = {
  id: id('c101'), facilityId: SITE.id, kind: 'Maintenance', name: 'Technical purchases', isActive: true, categoryIds: [WATER.id], memberIds: [ADA.id],
  isMine: true, version: 3,
};
export const GENERAL_QUEUE: Schemas['PurchaseQueueItem'] = {
  ...MAINTENANCE_QUEUE, id: id('c102'), kind: 'General', name: 'Office supplies', isActive: false, categoryIds: [HEATING.id], memberIds: [], isMine: false, version: 1,
};

export const WORK_REQUEST: Schemas['PurchaseRequestItem'] = {
  id: id('c201'), facilityId: SITE.id, queue: { id: MAINTENANCE_QUEUE.id, name: MAINTENANCE_QUEUE.name },
  partId: SMALL_SEAL.id, sku: SMALL_SEAL.sku, partName: SMALL_SEAL.name, unit: SMALL_SEAL.unit, quantity: 4, warehouseId: MAIN_STORE.id,
  workOrderId: PUMP_CHECK.id, workOrderNumber: PUMP_CHECK.number, isFromStock: false, vendor: { id: PUMP_CARE.id, name: PUMP_CARE.name },
  neededOn: '2027-01-05', note: 'The pump stands still.', state: 'Open', orderId: null, requestedBy: 'Bora Kaya', createdAt: '2026-12-26T08:00:00Z',
  cancelReason: null, mayCancel: true, version: 1,
};
export const STOCK_REQUEST: Schemas['PurchaseRequestItem'] = {
  ...WORK_REQUEST, id: id('c202'), queue: null, partId: LARGE_SEAL.id, sku: LARGE_SEAL.sku, quantity: 9, workOrderId: null, workOrderNumber: null,
  isFromStock: true, vendor: null, neededOn: null, note: null, requestedBy: null, mayCancel: false,
};

/** Four are still missing. Of the other part everything is already being bought. */
export const SHORTAGE: Schemas['PurchaseNeed'] = {
  partId: SMALL_SEAL.id, sku: SMALL_SEAL.sku, partName: SMALL_SEAL.name, unit: SMALL_SEAL.unit, needed: 10, covered: 4, requested: 2, missing: 4,
  proposedVendor: { id: PUMP_CARE.id, name: PUMP_CARE.name },
};
export const BOUGHT: Schemas['PurchaseNeed'] = {
  ...SHORTAGE, partId: LARGE_SEAL.id, sku: LARGE_SEAL.sku, needed: 2, covered: 0, requested: 2, missing: 0, proposedVendor: null,
};

/** Ten in a pack for 900. One of them costs 90. */
export const PACK_OFFER: Schemas['ComparedOffer'] = {
  rank: 1, obstacle: null, quoteLineId: id('c401'), offerId: id('c301'), reference: 'Q-10', vendor: { id: PUMP_CARE.id, name: PUMP_CARE.name },
  vendorCode: 'PC-25', currency: 'TRY', packSize: 10, packPrice: 900, discountPercent: 0, taxPercent: 20, carriage: 0, deliveryDays: 3,
  validFrom: '2026-12-01', validUntil: '2027-01-31', packs: 1, orderedQuantity: 10, unitPrice: 90, net: 900, tax: 180, gross: 1080,
};
export const SINGLE_OFFER: Schemas['ComparedOffer'] = {
  ...PACK_OFFER, rank: 2, quoteLineId: id('c402'), offerId: id('c302'), reference: null, vendor: { id: FLOW_WORKS.id, name: FLOW_WORKS.name },
  vendorCode: 'FW-S25', packSize: 1, packPrice: 95, packs: 10, unitPrice: 95, net: 950, tax: 190, gross: 1140, deliveryDays: null,
};
export const EXPIRED_OFFER: Schemas['ComparedOffer'] = {
  ...SINGLE_OFFER, rank: null, obstacle: 'Expired', quoteLineId: id('c403'), offerId: id('c303'), vendorCode: 'FW-OLD', packPrice: 50, unitPrice: 50,
  net: 500, tax: 100, gross: 600, validUntil: '2026-12-20',
};
export const COMPARED: Schemas['PurchaseComparison'] = {
  partId: SMALL_SEAL.id, facilityId: SITE.id, quantity: 10, isRanked: true, offers: [PACK_OFFER, SINGLE_OFFER, EXPIRED_OFFER],
};
export const PUMP_OFFER: Schemas['SupplierOfferItem'] = {
  id: PACK_OFFER.offerId, vendor: PACK_OFFER.vendor, catalogNumber: null, reference: 'Q-10', currency: 'TRY', validFrom: PACK_OFFER.validFrom,
  validUntil: PACK_OFFER.validUntil, obstacle: null, withdrawnAt: null, version: 1,
  lines: [{
    id: PACK_OFFER.quoteLineId, partId: SMALL_SEAL.id, sku: SMALL_SEAL.sku, partName: SMALL_SEAL.name, unit: SMALL_SEAL.unit,
    price: { packSize: 10, packPrice: 900, discountPercent: 0, taxPercent: 20, carriage: 0, deliveryDays: 3, vendorCode: 'PC-25' },
  }],
};

export const ORDERS = `/orgs/${NORTH.id}/purchase-orders`;
const PACK_PRICE: Schemas['PurchasePrice'] = {
  packSize: 10, packPrice: 900, discountPercent: 0, taxPercent: 20, carriage: 0, deliveryDays: 3, vendorCode: 'PC-25',
};
export const DRAFT: Schemas['PurchaseOrderItem'] = {
  id: id('c501'), number: 'PO-000007', state: 'Draft', facilityId: SITE.id, vendor: { id: PUMP_CARE.id, name: PUMP_CARE.name },
  warehouse: { id: MAIN_STORE.id, name: MAIN_STORE.name }, queue: { id: MAINTENANCE_QUEUE.id, name: MAINTENANCE_QUEUE.name },
  currentVersion: 1, totals: { currency: 'TRY', net: 900, tax: 180, gross: 1080 }, createdAt: '2026-12-26T08:00:00Z', version: 4,
};
export const ORDER = `${ORDERS}/${DRAFT.id}`;
/** Ten seals in one pack, just written. */
export const FIRST_VERSION: Schemas['PurchaseOrderVersionItem'] = {
  number: 1, deliveryAddress: 'Dock Street 1', invoiceAddress: 'Office Road 2', note: null, totals: DRAFT.totals, writtenBy: 'Bora Kaya',
  createdAt: '2026-12-26T08:00:00Z', submittedBy: null, submittedAt: null, decision: null, decidedBy: null, decidedAt: null, decisionReason: null,
  lines: [{
    id: id('c601'), partId: SMALL_SEAL.id, sku: SMALL_SEAL.sku, partName: SMALL_SEAL.name, unit: SMALL_SEAL.unit, requestId: null,
    quoteLineId: PACK_OFFER.quoteLineId, quantity: 10, received: 0, price: PACK_PRICE, net: 900, tax: 180, gross: 1080,
  }],
};
export const DRAFT_DETAILS: Schemas['PurchaseOrderDetails'] = {
  order: DRAFT, sentVersion: null, sentAt: null, closedAt: null, closeReason: null, versions: [FIRST_VERSION], updates: [], receipts: [],
  actions: ['Change', 'Submit', 'Cancel'],
};
/** The first version was refused. The second one costs less and was sent. */
export const SENT_DETAILS: Schemas['PurchaseOrderDetails'] = {
  ...DRAFT_DETAILS,
  order: { ...DRAFT, state: 'Sent', currentVersion: 2, totals: { currency: 'TRY', net: 850.5, tax: 170.1, gross: 1020.6 }, version: 11 },
  sentVersion: 2, sentAt: '2026-12-27T07:00:00Z',
  versions: [
    {
      ...FIRST_VERSION, number: 2, totals: { currency: 'TRY', net: 850.5, tax: 170.1, gross: 1020.6 }, submittedBy: 'Bora Kaya',
      submittedAt: '2026-12-26T12:00:00Z', decision: 'Approved', decidedBy: 'Cem Er', decidedAt: '2026-12-26T13:00:00Z',
      lines: FIRST_VERSION.lines.map((line) => ({ ...line, id: id('c602'), price: { ...PACK_PRICE, packPrice: 850.5 }, net: 850.5, tax: 170.1, gross: 1020.6 })),
    },
    {
      ...FIRST_VERSION, submittedBy: 'Bora Kaya', submittedAt: '2026-12-26T09:00:00Z', decision: 'Rejected', decidedBy: 'Cem Er',
      decidedAt: '2026-12-26T10:00:00Z', decisionReason: 'Too expensive.',
    },
  ],
  actions: ['Revise', 'RecordAnswer', 'Receive', 'Cancel'],
};

const RECEIPT: Schemas['PurchaseReceiptItem'] = {
  id: id('c801'), kind: 'Receipt', orderVersion: 2, sourceId: null, deliveryNote: 'LS-41', reason: null, recordedBy: 'Deniz Ak',
  recordedAt: '2026-12-28T08:00:00Z', mayReverse: true,
  lines: [{
    id: id('c901'), orderLineId: id('c602'), partId: SMALL_SEAL.id, bin: { id: SHELF.id, name: SHELF.code }, quantity: 4, returnable: 4, movementId: id('ca01'),
  }],
};
/** Four of ten have arrived. */
export const PARTLY_DETAILS: Schemas['PurchaseOrderDetails'] = {
  ...SENT_DETAILS,
  order: { ...SENT_DETAILS.order, state: 'PartlyReceived', version: 12 },
  versions: SENT_DETAILS.versions.map((version) => (version.number === 2
    ? { ...version, lines: version.lines.map((line) => ({ ...line, received: 4 })) }
    : version)),
  receipts: [RECEIPT],
  actions: ['RecordAnswer', 'Receive', 'Cancel'],
};
export const RECEIPTS = `/orgs/${NORTH.id}/purchase-receipts`;

/** Answers everything that the pages of the purchases ask for. */
export function onPurchases(api: FakeApi) {
  return onVendors(api).on({
    [`GET ${QUEUES}`]: () => page([MAINTENANCE_QUEUE, GENERAL_QUEUE]),
    [`GET ${REQUESTS}`]: () => page([WORK_REQUEST, STOCK_REQUEST], 60),
    [`GET ${COMPARISONS}`]: () => COMPARED,
    [`GET ${OFFERS}`]: () => page([PUMP_OFFER], 60),
    [`GET ${ORDERS}`]: () => page([DRAFT], 60),
    [`GET ${ORDER}`]: () => DRAFT_DETAILS,
    [`GET ${PURCHASE_NEEDS}`]: () => [SHORTAGE, BOUGHT],
  });
}
