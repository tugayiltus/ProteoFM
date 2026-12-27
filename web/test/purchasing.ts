import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { SITE } from './locations';
import { ADA } from './members';
import { LARGE_SEAL, MAIN_STORE, SMALL_SEAL } from './parts';
import { NORTH } from './people';
import { PUMP_CARE } from './vendors';
import { HEATING, WATER } from './workCatalog';
import { PUMP_CHECK } from './workOrders';

type Schemas = components['schemas'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;
const page = <T>(items: T[], total = items.length) => ({ items, total });

export const REQUESTS = `/orgs/${NORTH.id}/purchase-requests`;
export const QUEUES = `/orgs/${NORTH.id}/purchase-queues`;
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

/** Answers everything that the pages of the purchases ask for. */
export function onPurchases(api: FakeApi) {
  return api.on({
    [`GET ${QUEUES}`]: () => page([MAINTENANCE_QUEUE, GENERAL_QUEUE]),
    [`GET ${REQUESTS}`]: () => page([WORK_REQUEST, STOCK_REQUEST], 60),
    [`GET ${PURCHASE_NEEDS}`]: () => [SHORTAGE, BOUGHT],
  });
}
