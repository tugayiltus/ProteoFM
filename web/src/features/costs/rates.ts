import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { COSTS_ADDRESS, costsRoot, given, useSendCost } from './costs';

type Schemas = components['schemas'];
export type RateItem = Schemas['RateItem'];
export type BudgetItem = Schemas['BudgetItem'];

export const RATES_ADDRESS = `${COSTS_ADDRESS}/rates`;
export const BUDGETS_ADDRESS = '/budgets';
export const SCENARIO_ADDRESS = `${BUDGETS_ADDRESS}/scenario`;

/** Whose hour a rate prices. A rate of a person comes before one of a skill, and that before the one of the site. */
export const RATE_OWNERS = ['facility', 'person', 'skill'] as const;

export interface BudgetFilter { facilityId?: string | null; departmentId?: string | null; on?: string | null }

export function useRates(page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...costsRoot(orgId), 'rates', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/cost-rates', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

export function useBudgets(filter: BudgetFilter, page: number) {
  const orgId = useOrgId();
  const query = { ...given(filter), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...costsRoot(orgId), 'budgets', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/budgets', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

/** The changes of rates and budgets. A rate also counts time that waited for it, so the costs are read again as well. */
export function usePlanChanges() {
  const orgId = useOrgId();
  const send = useSendCost();
  const path = { orgId };
  return {
    addRate: (body: Schemas['NewRate']) => send('add rate', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/cost-rates', { params: { path }, headers, body }))
    )),
    addBudget: (body: Schemas['NewBudget']) => send('add budget', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/budgets', { params: { path }, headers, body }))
    )),
    changeBudget: (id: string, body: Schemas['BudgetChange']) => send(`change budget ${id}`, body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/budgets/{id}', { params: { path: { ...path, id } }, headers, body }))
    )),
  };
}
