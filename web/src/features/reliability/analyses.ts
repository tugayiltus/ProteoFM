import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE, type StateFilter } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { reliabilityRoot } from './reliability';
import { RISKS_ADDRESS } from './risks';

type Schemas = components['schemas'];
export type Analysis = Schemas['FailureAnalysisItem'];
export type Rating = Schemas['FailureRating'];

export const ANALYSES_ADDRESS = `${RISKS_ADDRESS}/analyses`;

const root = (orgId: string) => [...reliabilityRoot(orgId), 'analyses'];

export function useAnalyses({ site, asset, category, state, page }: {
  site: string | null; asset: string | null; category: string | null; state: StateFilter; page: number;
}) {
  const orgId = useOrgId();
  const query = {
    ...(site && { facilityId: site }), ...(asset && { assetId: asset }), ...(category && { categoryId: category }),
    ...(state && { isActive: state === 'active' }), page, pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...root(orgId), 'list', query],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/failure-analyses', { params: { path: { orgId }, query } })),
    placeholderData: keepPreviousData,
  });
}

/** What an analysis said before each of its changes, the newest change first. */
export function useAnalysisHistory(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), id, 'history'],
    queryFn: ({ signal }) => readAll((page) => unwrap(api.GET('/api/v1/orgs/{orgId}/failure-analyses/{id}/history', {
      params: { path: { orgId, id }, query: page }, signal,
    }))),
  });
}
