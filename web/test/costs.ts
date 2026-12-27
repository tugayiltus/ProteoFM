import type { components } from '../src/api/schema';
import { BOOSTER } from './assets';
import type { FakeApi } from './fakeApi';
import { OTHER_SITE, SITE } from './locations';
import { SMALL_SEAL } from './parts';
import { NORTH } from './people';
import { PUMP_CARE } from './vendors';
import { PUMP_CHECK } from './workOrders';

type Schemas = components['schemas'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;
const page = <T>(items: T[], total = items.length) => ({ items, total });

export const COSTS = `/orgs/${NORTH.id}/costs`;
export const COST_SUMMARY = `${COSTS}/summary`;

const rights = (...permissions: Schemas['Permission'][]) => permissions.map((permission) => ({ permission, facilityIds: null }));
/** Reads what things cost, but not what an hour of a person costs. */
export const READING_COSTS: Schemas['Account']['permissions'] = rights('ViewLocations', 'ViewAssets', 'ViewWorkOrders', 'ViewStockCosts');
/** Writes costs, rates and budgets in the whole organization. */
export const MANAGING_COSTS: Schemas['Account']['permissions'] = [
  ...READING_COSTS, ...rights('ManageCosts', 'ViewVendors', 'ViewTeams', 'ViewMembers', 'ManageAssets'),
];

/** Two hours at 300. */
export const LABOUR: Schemas['CostItem'] = {
  id: id('d101'), facilityId: SITE.id, assetId: BOOSTER.id, assetName: BOOSTER.name, workOrderId: PUMP_CHECK.id, workOrderNumber: PUMP_CHECK.number,
  departmentId: null, departmentName: null, kind: 'Labour', costOn: '2026-12-26', amount: 600, currency: 'TRY', minutes: 120, quantity: null,
  unitPrice: 300, partId: null, partName: null, vendorId: null, vendorName: null, vendorJobId: null, description: null, reversesId: null,
  isReversed: false, createdAt: '2026-12-26T12:00:00Z',
};
/** One filter of 500 is left of two. */
export const FILTER: Schemas['CostItem'] = {
  ...LABOUR, id: id('d102'), kind: 'Part', amount: 500, minutes: null, quantity: 1, unitPrice: 500, partId: SMALL_SEAL.id, partName: SMALL_SEAL.name,
};
export const CRANE: Schemas['CostItem'] = {
  ...LABOUR, id: id('d103'), kind: 'OutsideService', amount: 250, minutes: null, unitPrice: null, vendorId: PUMP_CARE.id, vendorName: PUMP_CARE.name,
  description: 'Crane for one day',
};
export const TAKEN_BACK: Schemas['CostItem'] = {
  ...CRANE, id: id('d104'), kind: 'Other', facilityId: OTHER_SITE.id, assetId: null, assetName: null, workOrderId: null, workOrderNumber: null, amount: 40,
  currency: 'EUR', vendorId: null, vendorName: null, description: 'Parking', isReversed: true,
};
export const REVERSAL: Schemas['CostItem'] = {
  ...TAKEN_BACK, id: id('d105'), amount: -40, description: 'Paid twice', reversesId: TAKEN_BACK.id, isReversed: false,
};
export const COST_LINES = [LABOUR, FILTER, CRANE, TAKEN_BACK, REVERSAL];

export const SUMMARY: Schemas['CostSummary'] = {
  totals: [
    { currency: 'TRY', labour: 600, parts: 500, outsideService: 250, other: 0, total: 1350 },
    { currency: 'EUR', labour: 0, parts: 0, outsideService: 0, other: 0, total: 0 },
  ],
  uncountedMinutes: 0, unpricedMovements: 0, isWithoutLabour: false,
};
/** What the same costs look like without the right to the hourly rates. */
export const SUMMARY_WITHOUT_LABOUR: Schemas['CostSummary'] = {
  ...SUMMARY, totals: [{ currency: 'TRY', labour: null, parts: 500, outsideService: 250, other: 0, total: 750 }], isWithoutLabour: true,
};

/** The costs for a person who may read the hourly rates. */
export function onCosts(api: FakeApi) {
  return api.on({
    [`GET ${COSTS}`]: () => ({ ...page(COST_LINES), isWithoutLabour: false }),
    [`GET ${COST_SUMMARY}`]: () => SUMMARY,
  });
}
