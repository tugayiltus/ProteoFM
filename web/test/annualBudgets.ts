import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { OTHER_SITE, SITE } from './locations';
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

export function onAnnualBudgets(api: FakeApi) {
  return api.on({
    [`GET ${ANNUAL_BUDGETS}`]: () => ({ items: [FIRST_DRAFT, YEAR_PLAN], total: 2 }),
  });
}
