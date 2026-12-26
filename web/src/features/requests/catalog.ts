import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';

type Schemas = components['schemas'];
export type CatalogService = Schemas['CatalogService'];
export type CatalogCategory = Schemas['RequestCatalog']['categories'][number];

const root = (orgId: string) => ['orgs', orgId, 'request-catalog'] as const;

const ANY = 'any';

/** Whether anything is published for this person at all. Without it the simple form stands alone. */
export function useIsCatalogOn() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), ANY],
    queryFn: async ({ signal }) => {
      const { categories } = await unwrap(api.GET('/api/v1/orgs/{orgId}/request-catalog', { params: { path: { orgId }, query: { pageSize: 1 } }, signal }));
      return categories.length > 0;
    },
    // Another answer in the middle of a form would take the form away.
    staleTime: Infinity,
    gcTime: 0,
  });
}

/** Everything that the person can ask for at a facility. */
export async function readCatalog(orgId: string, facilityId: string, search = '', signal?: AbortSignal) {
  let categories: CatalogCategory[] = [];
  const services = await readAll(async (page) => {
    const query = { facilityId, ...(search.trim() && { search: search.trim() }), ...page };
    const answer = await unwrap(api.GET('/api/v1/orgs/{orgId}/request-catalog', { params: { path: { orgId }, query }, ...(signal && { signal }) }));
    ({ categories } = answer);
    return answer.services;
  });
  return { categories, services };
}

export function useCatalog(facilityId: string, search: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), facilityId, search],
    queryFn: ({ signal }) => readCatalog(orgId, facilityId, search, signal),
  });
}

export function useRefreshCatalog() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId), predicate: ({ queryKey }) => !queryKey.includes(ANY) });
}

export const readForm = (orgId: string, facilityId: string, { id, number }: Pick<CatalogService, 'id' | 'number'>) => (
  unwrap(api.GET('/api/v1/orgs/{orgId}/request-catalog/{id}/versions/{number}', { params: { path: { orgId, id, number }, query: { facilityId } } }))
);
