import type { components } from '../src/api/schema';
import { BOOSTER } from './assets';
import type { FakeApi } from './fakeApi';
import { FILES } from './files';
import { SITE } from './locations';
import { NORTH } from './people';
import { DRIP, PUMP_CHECK } from './workOrders';

type Schemas = components['schemas'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;

export const PARTS = `/orgs/${NORTH.id}/parts`;
export const WAREHOUSES = `/orgs/${NORTH.id}/warehouses`;
export const QUICK_PARTS = `/orgs/${NORTH.id}/quick-parts`;
export const STOCK = `/orgs/${NORTH.id}/stock`;
export const NEEDS = `/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}/parts`;

/** The rights that the pages of the stock ask for, in every site. */
export const STOCK_RIGHTS: Schemas['Account']['permissions'] = ([
  'ViewStock', 'ViewStockCosts', 'ReceiveStock', 'IssueStock', 'TransferStock', 'CountStock', 'ManageParts',
] as const).map((permission) => ({ permission, facilityIds: null }));

/** Two parts with the same name. Only the SKU and the size tell them apart. */
export const SMALL_SEAL: Schemas['PartItem'] = {
  id: id('b101'), sku: 'SEAL-25', name: 'Shaft seal', unit: 'Piece', category: 'Seals', barcode: '8690000000251',
  properties: [{ name: 'Diameter', value: '25 mm' }], supplierCode: 'NK-25', supplierName: 'Nordic Seals', leadTimeDays: 7,
  minimumStock: 2, maximumStock: 10, reorderPoint: 3, unitCost: 12.5, currency: 'EUR', allowsFractions: false, isActive: true,
  onHand: 4, reserved: 3, photoId: null, version: 2,
};
export const LARGE_SEAL: Schemas['PartItem'] = {
  ...SMALL_SEAL, id: id('b102'), sku: 'SEAL-40', barcode: null, properties: [{ name: 'Diameter', value: '40 mm' }], supplierCode: 'NK-40',
  onHand: 9, reserved: 0, unitCost: 19, version: 1,
};
export const GREASE: Schemas['PartItem'] = {
  ...SMALL_SEAL, id: id('b103'), sku: 'GREASE', name: 'Bearing grease', unit: 'Kilogram', category: null, barcode: null, properties: [],
  supplierCode: null, supplierName: null, leadTimeDays: null, minimumStock: null, maximumStock: null, reorderPoint: null, unitCost: null, currency: null,
  allowsFractions: true, onHand: 1.5, reserved: 0, isActive: false, version: 1,
};
export const CATALOG = [SMALL_SEAL, LARGE_SEAL, GREASE];

export const MAIN_STORE: Schemas['WarehouseItem'] = {
  id: id('b201'), facilityId: SITE.id, facilityName: SITE.name, code: 'MAIN', name: 'Main store', isActive: true, version: 3,
};
export const VAN: Schemas['WarehouseItem'] = { ...MAIN_STORE, id: id('b202'), code: 'VAN', name: 'Service van', version: 1 };
export const SHELF: Schemas['BinItem'] = { id: id('b301'), warehouseId: MAIN_STORE.id, code: 'A-01', isActive: true, version: 1 };
export const DRAWER: Schemas['BinItem'] = { ...SHELF, id: id('b302'), code: 'A-02' };
export const OLD_SHELF: Schemas['BinItem'] = { ...SHELF, id: id('b303'), code: 'A-03', isActive: false };
export const VAN_BOX: Schemas['BinItem'] = { ...SHELF, id: id('b304'), warehouseId: VAN.id, code: 'BOX' };

/** What an outside system offers for the store: a fresh figure, an old one and none. */
export const QUICK_SEAL: Schemas['QuickPartItem'] = {
  id: id('b801'), sourceSystem: 'purchasing.test', facilityId: SITE.id, warehouseId: MAIN_STORE.id, warehouseName: MAIN_STORE.name, partId: SMALL_SEAL.id,
  sku: SMALL_SEAL.sku, partName: SMALL_SEAL.name, unit: SMALL_SEAL.unit, outsideCode: 'HS-2500', makerCode: 'NW-25', variant: 'Rubber', stockQuantity: 12,
  stockAt: '2027-01-15T06:00:00Z', stockState: 'Fresh', catalogAt: '2027-01-14T05:00:00Z',
  assets: [{ id: BOOSTER.id, code: BOOSTER.code, name: BOOSTER.name }],
};
export const OLD_QUICK_SEAL: Schemas['QuickPartItem'] = {
  ...QUICK_SEAL, id: id('b802'), partId: LARGE_SEAL.id, sku: LARGE_SEAL.sku, partName: LARGE_SEAL.name, outsideCode: 'HS-4000', makerCode: null, variant: null,
  stockQuantity: 5, stockAt: '2026-11-02T06:00:00Z', stockState: 'Old', assets: [],
};
export const UNKNOWN_QUICK_GREASE: Schemas['QuickPartItem'] = {
  ...OLD_QUICK_SEAL, id: id('b803'), partId: GREASE.id, sku: GREASE.sku, partName: GREASE.name, unit: GREASE.unit, outsideCode: 'HS-7000',
  stockQuantity: null, stockAt: null, stockState: 'Unknown',
};

/** Four seals lie on the shelf, and work holds three of them. */
export const ON_SHELF: Schemas['StockItem'] = {
  partId: SMALL_SEAL.id, sku: SMALL_SEAL.sku, partName: SMALL_SEAL.name, unit: SMALL_SEAL.unit, binId: SHELF.id, binCode: SHELF.code,
  warehouseId: MAIN_STORE.id, warehouseName: MAIN_STORE.name, facilityId: SITE.id, onHand: 4, reserved: 3, unitCost: 12.5, currency: 'EUR',
};
export const LARGE_ON_SHELF: Schemas['StockItem'] = {
  ...ON_SHELF, partId: LARGE_SEAL.id, sku: LARGE_SEAL.sku, partName: LARGE_SEAL.name, onHand: 9, reserved: 0, unitCost: 19,
};

export const HELD: Schemas['ReservationItem'] = {
  id: id('b401'), workOrderId: PUMP_CHECK.id, workOrderNumber: PUMP_CHECK.number, partId: SMALL_SEAL.id, sku: SMALL_SEAL.sku,
  partName: SMALL_SEAL.name, unit: SMALL_SEAL.unit, binId: SHELF.id, binCode: SHELF.code, warehouseId: MAIN_STORE.id,
  warehouseName: MAIN_STORE.name, facilityId: SITE.id, quantity: 3, remaining: 3, createdBy: 'Bora Kaya', createdAt: '2026-12-24T09:00:00Z', closedAt: null,
};

/** Two seals were handed out for work, and one came back. */
export const ISSUED: Schemas['StockMovementItem'] = {
  id: id('b501'), kind: 'Issue', partId: SMALL_SEAL.id, sku: SMALL_SEAL.sku, partName: SMALL_SEAL.name, unit: SMALL_SEAL.unit,
  binId: SHELF.id, binCode: SHELF.code, warehouseId: MAIN_STORE.id, warehouseName: MAIN_STORE.name, facilityId: SITE.id,
  quantity: -2, onHandAfter: 3, returned: 1, reason: null, transferId: null, returnsId: null, workOrderId: PUMP_CHECK.id,
  workOrderNumber: PUMP_CHECK.number, unitCost: 12.5, currency: 'EUR', movedBy: 'Ece Arslan', movedAt: '2026-12-25T09:00:00Z',
};
/** One of the two seals has a number and is still with the work. */
export const SERIAL_OUT: Schemas['SerialUseItem'] = {
  id: id('b601'), partId: SMALL_SEAL.id, sku: SMALL_SEAL.sku, partName: SMALL_SEAL.name, serial: 'SN-1001',
  workOrderId: PUMP_CHECK.id, workOrderNumber: PUMP_CHECK.number, issueId: ISSUED.id, issuedAt: ISSUED.movedAt, returnedAt: null,
};
/** Its work is hidden from the person, so the server does not name it. */
export const HIDDEN_ISSUE: Schemas['StockMovementItem'] = {
  ...ISSUED, id: id('b502'), quantity: -1, onHandAfter: 5, returned: 1, workOrderId: null, workOrderNumber: null, movedAt: '2026-12-24T12:00:00Z',
};
export const COUNTED: Schemas['StockMovementItem'] = {
  ...HIDDEN_ISSUE, id: id('b503'), kind: 'Count', quantity: 1, onHandAfter: 6, returned: 0, reason: 'One had fallen behind the shelf.',
  movedAt: '2026-12-23T09:00:00Z',
};
export const LEDGER = [ISSUED, HIDDEN_ISSUE, COUNTED];

export const PROPOSAL: Schemas['ProposalItem'] = {
  id: id('b601'), state: 'Open', partId: SMALL_SEAL.id, sku: SMALL_SEAL.sku, partName: SMALL_SEAL.name, unit: SMALL_SEAL.unit,
  warehouseId: MAIN_STORE.id, warehouseName: MAIN_STORE.name, facilityId: SITE.id, quantity: 9, onHand: 4, reserved: 3, openOrders: 0, target: 10,
  createdAt: '2026-12-26T03:00:00Z', decidedBy: null, decidedAt: null, reason: null, mayDecide: true, version: 1,
};
export const DISMISSED: Schemas['ProposalItem'] = {
  ...PROPOSAL, id: id('b602'), state: 'Dismissed', partId: LARGE_SEAL.id, sku: LARGE_SEAL.sku, decidedBy: 'Bora Kaya',
  decidedAt: '2026-12-26T09:00:00Z', reason: 'The pump is replaced soon.', version: 2,
};

export const NEEDED: Schemas['WorkPartItem'] = {
  partId: SMALL_SEAL.id, sku: SMALL_SEAL.sku, name: SMALL_SEAL.name, unit: SMALL_SEAL.unit, needed: 5, reserved: 3, used: 1, available: 1,
  unitCost: 12.5, currency: 'EUR', version: 4,
};
export const WORK_PARTS: Schemas['WorkParts'] = { parts: [NEEDED], reservations: [HELD], canPlan: true };

export const SOURCES = `/orgs/${NORTH.id}/stock-sources`;
/** Another system keeps what lies in the main store. */
export const STORE_SOURCE: Schemas['StockSourceItem'] = {
  id: id('b801'), warehouse: { id: MAIN_STORE.id, name: MAIN_STORE.name }, part: null, facilityId: SITE.id, name: 'Ledger one',
  lastReconciledAt: '2026-12-20T09:00:00Z', version: 5,
};
/** The six free seals of the van. */
export const IN_VAN: Schemas['StockItem'] = {
  ...ON_SHELF, binId: VAN_BOX.id, binCode: VAN_BOX.code, warehouseId: VAN.id, warehouseName: VAN.name, onHand: 6, reserved: 0,
};
export const SUPPLY: Schemas['PartSupplyDetails'] = {
  partId: SMALL_SEAL.id, unit: SMALL_SEAL.unit, seesPurchases: true, need: null,
  stores: [
    {
      warehouseId: MAIN_STORE.id, name: MAIN_STORE.name, facilityId: SITE.id, isActive: true, onHand: 4, reserved: 3, available: 1,
      source: null, lastReconciledAt: null,
    },
    {
      warehouseId: VAN.id, name: VAN.name, facilityId: SITE.id, isActive: true, onHand: 6, reserved: 0, available: 6, source: null, lastReconciledAt: null,
    },
  ],
  vendors: [{ id: id('b701'), name: 'Seal trade' }],
  lastPurchase: {
    orderId: id('b702'), orderNumber: 'PO-000031', vendor: { id: id('b701'), name: 'Seal trade' }, facilityId: SITE.id,
    receivedAt: '2026-12-10T09:00:00Z', quantity: 5, unitPrice: 12.5, currency: 'EUR',
  },
  movements: [ISSUED],
};
/** Ten are needed in the main store, and one is free there. The van has six of the nine that are missing. */
export const NEED: Schemas['SupplyNeed'] = {
  warehouseId: MAIN_STORE.id, quantity: 10, available: 1, missing: 9,
  options: [
    { way: 'Transfer', warehouseId: VAN.id, warehouseName: VAN.name, facilityId: SITE.id, quantity: 6, isAllowed: true },
    { way: 'Purchase', warehouseId: null, warehouseName: null, facilityId: null, quantity: 3, isAllowed: true },
  ],
};

const page = <T>(items: T[], total = items.length) => ({ items, total });

/** Answers everything that the pages of the parts, the stores and the stock ask for. */
export function onParts(api: FakeApi) {
  api.on({
    [`GET ${PARTS}`]: () => page(CATALOG, 60),
    [`GET ${PARTS}/groups`]: (_body, _path, query) => (query?.get('by') === 'Warehouse'
      ? page([{ id: MAIN_STORE.id, name: MAIN_STORE.name, parts: 2 }])
      : page([{ id: null, name: 'Seals', parts: 2 }, { id: null, name: null, parts: 1 }])),
    [`GET ${SOURCES}`]: () => page([]),
    [`GET ${WAREHOUSES}`]: () => page([MAIN_STORE, VAN]),
    [`GET ${WAREHOUSES}/${MAIN_STORE.id}/bins`]: () => page([SHELF, DRAWER, OLD_SHELF]),
    [`GET ${WAREHOUSES}/${VAN.id}/bins`]: () => page([VAN_BOX]),
    [`GET ${STOCK}`]: (_body, _path, query) => page(
      query?.get('warehouseId') === VAN.id && query.get('partId') === SMALL_SEAL.id ? [IN_VAN] : [ON_SHELF, LARGE_ON_SHELF],
    ),
    [`GET ${STOCK}/movements`]: (_body, _path, query) => page(LEDGER.filter(({ kind }) => !query?.has('kind') || query.get('kind') === kind)),
    [`GET ${STOCK}/reservations`]: () => page([HELD]),
    [`GET ${STOCK}/window-needs`]: () => [WINDOW_NEED],
    [`GET ${QUICK_PARTS}`]: () => page([QUICK_SEAL, OLD_QUICK_SEAL, UNKNOWN_QUICK_GREASE]),
    [`GET ${STOCK}/slow`]: () => page([
      { ...LARGE_ON_SHELF, lastIssuedAt: null }, { ...ON_SHELF, lastIssuedAt: '2026-03-02T09:00:00Z' },
    ]),
    [`GET ${STOCK}/proposals`]: () => page([PROPOSAL, DISMISSED]),
    [`GET ${NEEDS}`]: () => WORK_PARTS,
  });
  for (const part of CATALOG) {
    api.on({
      [`GET ${PARTS}/${part.id}`]: () => ({
        part,
        equivalents: part === SMALL_SEAL
          ? [{ id: LARGE_SEAL.id, sku: LARGE_SEAL.sku, name: LARGE_SEAL.name, reason: 'With the adapter ring only.', available: 9 }]
          : [],
        assets: part === SMALL_SEAL ? [{ id: BOOSTER.id, code: BOOSTER.code, name: BOOSTER.name }] : [],
      }),
      [`GET ${PARTS}/${part.id}/supply`]: (_body, _path, query) => ({
        ...SUPPLY, partId: part.id, need: query?.has('warehouseId') ? NEED : null,
      }),
      [`GET ${PARTS}/${part.id}/files`]: () => page(FILES),
    });
  }
  for (const proposal of [PROPOSAL, DISMISSED]) {
    api.on({ [`GET ${STOCK}/proposals/${proposal.id}`]: () => proposal });
  }

  return api;
}

/** Two works need four and six seals while seven are free. One delivery is on its way and another one is late. */
export const WINDOW_NEED: Schemas['WindowNeed'] = {
  partId: SMALL_SEAL.id, sku: SMALL_SEAL.sku, name: SMALL_SEAL.name, unit: SMALL_SEAL.unit, needed: 10, reserved: 0, used: 0, available: 7, missing: 3,
  works: [{ id: PUMP_CHECK.id, number: PUMP_CHECK.number, needed: 4 }, { id: DRIP.id, number: DRIP.number, needed: 6 }],
  stores: [{ warehouseId: MAIN_STORE.id, name: MAIN_STORE.name, reserved: 0, available: 7, onOrder: 5, expectedOn: '2027-01-08', overdue: 2 }],
};
