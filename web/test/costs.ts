import type { components } from '../src/api/schema';
import { BOOSTER } from './assets';
import type { FakeApi } from './fakeApi';
import { OTHER_SITE, SITE } from './locations';
import { BORA } from './members';
import { SMALL_SEAL } from './parts';
import { NORTH } from './people';
import { ELECTRIC } from './teams';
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
/** Sees the costs and plans the maintenance too. */
export const PLANNING_COSTS = [...MANAGING_COSTS, ...rights('ManageWorkOrders')];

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

export const RATES = `/orgs/${NORTH.id}/cost-rates`;
export const SITE_RATE: Schemas['RateItem'] = {
  id: id('d201'), membershipId: null, skillId: null, facilityId: SITE.id, name: SITE.name, hourlyRate: 300, currency: 'TRY', startsOn: '2026-12-01',
  isCurrent: true, createdAt: '2026-12-01T08:00:00Z',
};
/** What an hour cost before. Its time was counted with it. */
export const EARLIER_RATE: Schemas['RateItem'] = { ...SITE_RATE, id: id('d202'), hourlyRate: 250, startsOn: '2026-01-01', isCurrent: false };
export const PERSONAL_RATE: Schemas['RateItem'] = { ...SITE_RATE, id: id('d203'), membershipId: BORA.id, facilityId: null, name: 'Bora Kaya', hourlyRate: 420 };

export const BUDGETS = `/orgs/${NORTH.id}/budgets`;
export const ELECTRIC_BUDGET: Schemas['BudgetItem'] = {
  id: id('d301'), facilityId: SITE.id, departmentId: ELECTRIC.id, departmentName: ELECTRIC.name, startsOn: '2026-01-01', endsOn: '2026-12-31', currency: 'TRY',
  amount: 1200, actual: 1350, left: -150, hasOtherCurrencies: true, isWithoutLabour: false, version: 2,
  versions: [
    { number: 1, amount: 1000, reason: null, createdAt: '2025-12-20T08:00:00Z' },
    { number: 2, amount: 1200, reason: 'A second pump', createdAt: '2026-06-01T08:00:00Z' },
  ],
};
/** The same budget for a person who may not read every hourly rate. */
export const BUDGET_WITHOUT_LABOUR: Schemas['BudgetItem'] = { ...ELECTRIC_BUDGET, actual: 750, left: null, isWithoutLabour: true };

export const LEDGER = `/orgs/${NORTH.id}/ledger-lines`;
/** One seal that the ledger has taken. */
export const ACCEPTED_LINE: Schemas['LedgerItem'] = {
  id: id('d401'), costId: FILTER.id, workOrderId: PUMP_CHECK.id, workOrderNumber: PUMP_CHECK.number, facilityId: SITE.id, sourceSystem: 'north-erp',
  kind: 'Issue', bookedOn: '2026-12-26', quantity: 1, unit: 'Piece', amount: 500, currency: 'TRY', partName: SMALL_SEAL.name, costCentre: 'EL-10',
  state: 'Accepted', problem: null, acceptanceNumber: 'A-1001', correctsId: null, correctsNumber: null, attempts: 1, nextTryAt: null,
  createdAt: '2026-12-27T08:00:00Z', answeredAt: '2026-12-27T08:01:00Z', version: 2,
};
/** Two hours that the ledger does not take, because their month is closed. */
export const REFUSED_LINE: Schemas['LedgerItem'] = {
  ...ACCEPTED_LINE, id: id('d402'), costId: LABOUR.id, kind: 'Labour', quantity: 120, unit: 'Minute', amount: 600, partName: null, state: 'Refused',
  problem: 'PeriodClosed', acceptanceNumber: null, version: 3,
};
/** The ledger was silent, and the server tries again by itself. */
export const SILENT_LINE: Schemas['LedgerItem'] = {
  ...REFUSED_LINE, id: id('d403'), costId: CRANE.id, kind: 'OutsideService', quantity: 1, unit: 'Service', amount: 250, state: 'Failed', problem: 'NoAnswer',
  nextTryAt: '2026-12-27T09:00:00Z', answeredAt: null, version: 4,
};
/** Takes the seal back. */
export const CORRECTING_LINE: Schemas['LedgerItem'] = {
  ...ACCEPTED_LINE, id: id('d404'), costId: id('d106'), kind: 'Correction', quantity: -1, amount: -500, state: 'Waiting', acceptanceNumber: null,
  correctsId: ACCEPTED_LINE.id, correctsNumber: 'A-1001', attempts: 0, answeredAt: null, version: 1,
};
export const LEDGER_LINES = [CORRECTING_LINE, SILENT_LINE, REFUSED_LINE, ACCEPTED_LINE];

/** An open connection that books costs at the first site. */
export const LEDGER_LINK: Schemas['LedgerConnection'] = {
  id: id('d501'), name: 'Ledger of the north', sourceSystem: 'north-erp', facilityIds: [SITE.id],
};
export const LEDGER_CONNECTIONS = `${LEDGER}/connections`;

/** The costs for a person who may read the hourly rates. */
export function onCosts(api: FakeApi) {
  return api.on({
    [`GET ${RATES}`]: () => page([PERSONAL_RATE, SITE_RATE, EARLIER_RATE]),
    [`GET ${BUDGETS}`]: () => page([ELECTRIC_BUDGET]),
    [`GET ${COSTS}`]: () => ({ ...page(COST_LINES), isWithoutLabour: false }),
    [`GET ${COST_SUMMARY}`]: () => SUMMARY,
    [`GET ${LEDGER}`]: () => page(LEDGER_LINES),
    [`GET ${LEDGER_CONNECTIONS}`]: () => ({ isReady: true, items: [LEDGER_LINK] }),
  });
}
