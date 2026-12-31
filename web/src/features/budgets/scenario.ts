import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components, paths } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import { costsRoot, given } from '../costs/costs';

type Schemas = components['schemas'];
export type Scenario = Schemas['BudgetScenario'];
export type ScenarioPlan = Schemas['ScenarioPlan'];
export type ScenarioAmount = Schemas['ScenarioAmount'];
export type ScenarioComparison = Schemas['ScenarioComparison'];
type Query = paths['/api/v1/orgs/{orgId}/budget-scenarios']['get']['parameters']['query'];

export const SHORTEST_DISTANCE = 1;
export const LONGEST_DISTANCE = 365;

/** What the maintenance of some days needs. Asking changes no plan. */
export function useScenario({ from, to, ...more }: Pick<Query, 'from' | 'to'> & {
  facilityId: string | null; planId: string | null; every: number | null; unit: Schemas['RecurrenceUnit'] | null;
}) {
  const orgId = useOrgId();
  const query = { from, to, ...given(more) };
  return useQuery({
    queryKey: [...costsRoot(orgId), 'scenario', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/budget-scenarios', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}
