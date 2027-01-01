import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, ApiError, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { costsRoot, given, useSendCost } from '../costs/costs';
import { BUDGETS_ADDRESS } from '../costs/rates';

type Schemas = components['schemas'];
export type AnnualBudget = Schemas['AnnualBudgetItem'];
export type AnnualVersion = Schemas['AnnualBudgetVersionItem'];
export type AnnualAmount = Schemas['AnnualBudgetAmount'];
export type AnnualMonth = Schemas['AnnualBudgetMonth'];
export type AnnualState = Schemas['AnnualBudgetState'];
export type AnnualFigures = Schemas['AnnualBudgetFigures'];
export type BudgetFigure = Schemas['BudgetFigure'];
export type BudgetCell = Schemas['BudgetCellFigure'];
export type OpenCommitment = Schemas['OpenCommitment'];

export const STATE_COLORS = { Draft: 'neutral', Approved: 'success', Replaced: 'neutral' } as const satisfies Record<AnnualState, string>;
/** The months of a year, as the server counts them. */
export const MONTHS = Array.from({ length: 12 }, (_, index) => index + 1);

export const ANNUAL_PLANS_ADDRESS = `${BUDGETS_ADDRESS}?tab=annual`;
export const NEW_ANNUAL_PLAN_ADDRESS = `${BUDGETS_ADDRESS}/annual/new`;
const NOT_FOUND = 404;
export const annualPlanAddress = (id: string) => `${BUDGETS_ADDRESS}/annual/${id}`;
export const editAnnualPlanAddress = (id: string) => `${annualPlanAddress(id)}/edit`;

/** The version that counts now, and the one that somebody still writes. A plan can have both. */
export const approvedOf = ({ versions }: Pick<AnnualBudget, 'versions'>) => versions.find(({ state }) => state === 'Approved');
/** The version that a change starts from: the draft, or what counts while there is none. */
export const newestOf = (budget: Pick<AnnualBudget, 'versions'>) => draftOf(budget) ?? approvedOf(budget);
export const draftOf = ({ versions }: Pick<AnnualBudget, 'versions'>) => versions.find(({ state }) => state === 'Draft');

export function useAnnualBudgets(filter: { year: number | null; facilityId: string | null }, page: number) {
  const orgId = useOrgId();
  const query = { ...given(filter), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...costsRoot(orgId), 'annual', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/annual-budgets', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

/** One plan with its versions. The server gives it only as a part of the list. */
export function useAnnualBudget(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...costsRoot(orgId), 'annual', id],
    queryFn: async ({ signal }) => {
      const all = await readAll((query) => unwrap(api.GET('/api/v1/orgs/{orgId}/annual-budgets', { params: { path: { orgId }, query }, signal })));
      const budget = all.find((one) => one.id === id);
      if (!budget) {
        throw new ApiError(NOT_FOUND, 'not_found');
      }
      return budget;
    },
  });
}

/** What one version holds. A version of zero stands for none yet. */
export function useAnnualVersion(id: string, number: number) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...costsRoot(orgId), 'annual', id, 'version', number],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/annual-budgets/{id}/versions/{number}', { params: { path: { orgId, id, number } }, signal }))
    ),
    enabled: number > 0,
  });
}

/** What the plan looks like beside the costs and the open orders. The server has counted all of it. */
export function useAnnualFigures(id: string, facilityId: string | null) {
  const orgId = useOrgId();
  const query = given({ facilityId });
  return useQuery({
    queryKey: [...costsRoot(orgId), 'annual', id, 'figures', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/annual-budgets/{id}/figures', { params: { path: { orgId, id }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

export function useOpenCommitments(id: string, filter: { facilityId: string | null; month: number | null }, page: number) {
  const orgId = useOrgId();
  const query = { ...given(filter), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...costsRoot(orgId), 'annual', id, 'commitments', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/annual-budgets/{id}/commitments', { params: { path: { orgId, id }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

export function useAnnualChanges() {
  const orgId = useOrgId();
  const send = useSendCost();
  return {
    /** Gives the id of the new plan. After a repeat that only confirms the first try there is none. */
    addPlan: async (body: Schemas['NewAnnualBudget']) => {
      let id: string | undefined;
      await send('add annual budget', body, async (headers) => {
        ({ id } = await unwrap(api.POST('/api/v1/orgs/{orgId}/annual-budgets', { params: { path: { orgId } }, headers, body })));
      });
      return id;
    },
    writeDraft: (id: string, body: Schemas['AnnualBudgetDraft']) => send(`write annual budget ${id}`, body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/annual-budgets/{id}/draft', { params: { path: { orgId, id } }, headers, body }))
    )),
    approve: (id: string, body: Schemas['AnnualBudgetApproval']) => send(`approve annual budget ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/annual-budgets/{id}/approve', { params: { path: { orgId, id } }, headers, body }))
    )),
  };
}

/** The names of the months in the language of the interface. */
export function useMonthName() {
  const { i18n } = useTranslation();
  const format = new Intl.DateTimeFormat(i18n.language, { month: 'long', timeZone: 'UTC' });
  return (month: number) => format.format(new Date(Date.UTC(2000, month - 1)));
}
