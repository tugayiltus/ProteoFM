import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { costsRoot, given, useSendCost } from '../costs/costs';
import { BUDGETS_ADDRESS } from '../costs/rates';

type Schemas = components['schemas'];
export type AnnualBudget = Schemas['AnnualBudgetItem'];
export type AnnualVersion = Schemas['AnnualBudgetVersionItem'];
export type AnnualAmount = Schemas['AnnualBudgetAmount'];
export type AnnualState = Schemas['AnnualBudgetState'];
export type AnnualFigures = Schemas['AnnualBudgetFigures'];
export type BudgetFigure = Schemas['BudgetFigure'];
export type BudgetCell = Schemas['BudgetCellFigure'];
export type OpenCommitment = Schemas['OpenCommitment'];

export const STATE_COLORS = { Draft: 'info', Approved: 'success', Replaced: 'neutral' } as const satisfies Record<AnnualState, string>;
/** The months of a year, as the server counts them. */
export const MONTHS = Array.from({ length: 12 }, (_, index) => index + 1);

export const ANNUAL_PLANS_ADDRESS = `${BUDGETS_ADDRESS}?tab=annual`;
export const NEW_ANNUAL_PLAN_ADDRESS = `${BUDGETS_ADDRESS}/annual/new`;
export const annualPlanAddress = (id: string) => `${BUDGETS_ADDRESS}/annual/${id}`;

/** The version that counts now, and the one that somebody still writes. A plan can have both. */
export const approvedOf = ({ versions }: Pick<AnnualBudget, 'versions'>) => versions.find(({ state }) => state === 'Approved');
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
  };
}

/** The names of the months in the language of the interface. */
export function useMonthName() {
  const { i18n } = useTranslation();
  const format = new Intl.DateTimeFormat(i18n.language, { month: 'long', timeZone: 'UTC' });
  return (month: number) => format.format(new Date(Date.UTC(2000, month - 1)));
}
