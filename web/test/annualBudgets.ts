import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { OTHER_SITE, SITE } from './locations';
import { ACTIVE_PLAN } from './maintenance';
import { NORTH } from './people';

type Schemas = components['schemas'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;

export const ANNUAL_BUDGETS = `/orgs/${NORTH.id}/annual-budgets`;

export const APPROVED: Schemas['AnnualBudgetVersionItem'] = {
  number: 1, state: 'Approved', reason: null, planned: 100_000, createdAt: '2026-11-02T08:00:00Z', approvedAt: '2026-11-20T08:00:00Z', replacedAt: null,
};
export const DRAFT: Schemas['AnnualBudgetVersionItem'] = {
  number: 2, state: 'Draft', reason: 'A second pump', planned: 120_000, createdAt: '2027-02-01T08:00:00Z', approvedAt: null, replacedAt: null,
};
/** The approved plan of a year. Somebody writes a change of it. */
export const YEAR_PLAN: Schemas['AnnualBudgetItem'] = {
  id: id('d401'), year: 2027, currency: 'TRY', planned: 100_000, facilityIds: [SITE.id, OTHER_SITE.id], versions: [DRAFT, APPROVED], version: 3,
};
/** A plan that nobody has approved yet. */
export const FIRST_DRAFT: Schemas['AnnualBudgetItem'] = {
  id: id('d402'), year: 2028, currency: 'EUR', planned: null, facilityIds: [SITE.id],
  versions: [{ ...DRAFT, number: 1, reason: null, planned: 5000 }], version: 1,
};

type Figure = Schemas['BudgetFigure'];
const figure = (planned: number, actual: number | null, openCommitment: number | null, available: number | null, forecast: number | null): Figure => (
  { planned, actual, openCommitment, available, forecast }
);
const JANUARY = figure(40_000, 10_000, 0, 30_000, 10_000);
const MARCH = figure(30_000, 20_000, 20_000, -10_000, 40_000);
const DECEMBER = figure(30_000, 0, 0, 30_000, 30_000);
/** The numbers of the acceptance: planned 100,000, spent 30,000, open 20,000, available 50,000. */
export const FIGURES: Schemas['AnnualBudgetFigures'] = {
  budgetId: YEAR_PLAN.id, year: 2027, currency: 'TRY', versionNumber: 1, state: 'Approved', total: figure(100_000, 30_000, 20_000, 50_000, 80_000),
  months: [{ month: 1, figure: JANUARY }, { month: 3, figure: MARCH }, { month: 12, figure: DECEMBER }],
  kinds: [{ kind: 'Labour', figure: JANUARY }, { kind: 'Part', figure: figure(60_000, 20_000, 20_000, 20_000, 70_000) }],
  sites: [
    { facilityId: SITE.id, facilityName: SITE.name, figure: figure(70_000, 30_000, 20_000, 20_000, 50_000) },
    { facilityId: OTHER_SITE.id, facilityName: OTHER_SITE.name, figure: DECEMBER },
  ],
  cells: [
    { facilityId: SITE.id, kind: 'Labour', month: 1, figure: JANUARY },
    { facilityId: SITE.id, kind: 'Part', month: 3, figure: MARCH },
    { facilityId: OTHER_SITE.id, kind: 'Part', month: 12, figure: DECEMBER },
  ],
  otherCurrencies: [{ currency: 'EUR', actual: 700, openCommitment: 250 }], isWithoutLabour: false, isWithoutOrders: false,
};
const HIDDEN_LABOUR = figure(40_000, null, 0, null, null);
/** The same year for a person who may read neither the rates nor the orders of all sites. */
export const PARTLY_HIDDEN: Schemas['AnnualBudgetFigures'] = {
  ...FIGURES, total: figure(100_000, 20_000, null, null, null), months: [{ month: 1, figure: HIDDEN_LABOUR }, { month: 3, figure: figure(30_000, 20_000, null, null, null) }],
  cells: [
    { facilityId: SITE.id, kind: 'Labour', month: 1, figure: HIDDEN_LABOUR },
    { facilityId: SITE.id, kind: 'Part', month: 3, figure: figure(30_000, 20_000, null, null, null) },
  ],
  isWithoutLabour: true, isWithoutOrders: true,
};
export const COMMITMENTS: Schemas['OpenCommitment'][] = [
  {
    orderId: id('d411'), orderNumber: 'PO-000007', orderLineId: id('d412'), facilityId: SITE.id, partId: id('d413'), partName: 'Shaft seal 40 mm',
    isReceived: false, quantity: 4, amount: 15_000, currency: 'TRY', expectedOn: '2027-03-15',
  },
  {
    orderId: id('d411'), orderNumber: 'PO-000007', orderLineId: id('d412'), facilityId: SITE.id, partId: id('d413'), partName: 'Shaft seal 40 mm',
    isReceived: true, quantity: 2, amount: 5000, currency: 'TRY', expectedOn: '2027-03-15',
  },
];

export const YEAR = `${ANNUAL_BUDGETS}/${YEAR_PLAN.id}`;

/** 12,000 for the labour of the year, spread by the server, and one amount for the parts of March. */
export const DRAFT_LINES: Schemas['AnnualBudgetMonth'][] = [
  ...Array.from({ length: 12 }, (_, index) => ({ facilityId: SITE.id, kind: 'Labour' as const, month: index + 1, amount: 1000 })),
  { facilityId: SITE.id, kind: 'Part', month: 3, amount: 108_000 },
];
const APPROVED_LINES: Schemas['AnnualBudgetMonth'][] = [{ facilityId: SITE.id, kind: 'Part', month: 3, amount: 100_000 }];
const contentOf = (version: Schemas['AnnualBudgetVersionItem'], lines: Schemas['AnnualBudgetMonth'][]): Schemas['AnnualBudgetPlan'] => (
  { budgetId: YEAR_PLAN.id, year: 2027, currency: 'TRY', version, lines }
);

export function onAnnualBudgets(api: FakeApi) {
  return api.on({
    [`GET ${ANNUAL_BUDGETS}`]: () => ({ items: [FIRST_DRAFT, YEAR_PLAN], total: 2 }),
    [`GET ${YEAR}/versions/1`]: () => contentOf(APPROVED, APPROVED_LINES),
    [`GET ${YEAR}/versions/2`]: () => contentOf(DRAFT, DRAFT_LINES),
    [`GET ${YEAR}/figures`]: () => FIGURES,
    [`GET ${YEAR}/commitments`]: () => ({ items: COMMITMENTS, total: 2, isWithoutOrders: false }),
    [`GET ${ANNUAL_BUDGETS}/${FIRST_DRAFT.id}/figures`]: () => ({
      ...FIGURES, budgetId: FIRST_DRAFT.id, year: 2028, currency: 'EUR', state: 'Draft', total: figure(5000, 0, 0, 5000, 5000),
      months: [], kinds: [], sites: [], cells: [], otherCurrencies: [],
    }),
  });
}

export const SCENARIO = `/orgs/${NORTH.id}/budget-scenarios`;
const lira = (amount: number) => [{ currency: 'TRY', amount }];

/** Four works in three months each, 1,000 a work. With four months between them three works are left. */
export const PLAIN_SCENARIO: Schemas['BudgetScenario'] = {
  from: '2027-02-01', to: '2028-01-31', isWithoutLabour: false, comparison: null, totals: lira(4000),
  plans: [
    { planId: ACTIVE_PLAN.id, title: 'Check the pump', facilityId: SITE.id, unit: 'Month', every: 3, works: 4, basisWorks: 6, costs: lira(4000) },
    { planId: id('d420'), title: 'Clean the tank', facilityId: OTHER_SITE.id, unit: 'Month', every: 6, works: 2, basisWorks: 0, costs: [] },
  ],
  earlierUse: [
    { facilityId: SITE.id, kind: 'Part', currency: 'TRY', amount: 2500 }, { facilityId: SITE.id, kind: 'Part', currency: 'EUR', amount: 90 },
  ],
};
export const COMPARED: NonNullable<Schemas['BudgetScenario']['comparison']> = {
  planId: ACTIVE_PLAN.id, worksDifference: -1, costDifference: lira(-1000),
  current: { unit: 'Month', every: 3, works: 4, costs: lira(4000) }, alternative: { unit: 'Month', every: 4, works: 3, costs: lira(3000) },
};

/** Compares only when a plan and a distance are asked for, like the server. */
export const onScenario = (api: FakeApi) => api.on({
  [`GET ${SCENARIO}`]: (_body, _path, query) => ({ ...PLAIN_SCENARIO, comparison: query?.get('planId') && query.get('every') ? COMPARED : null }),
});
