import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE, type StateFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';

export type TeamItem = components['schemas']['TeamItem'];

const root = (orgId: string) => ['orgs', orgId, 'teams'] as const;

interface Filter { search: string; site: string | null; state: StateFilter; page: number }

export function useTeams({ search, site, state, page }: Filter) {
  const orgId = useSignedIn().organization.id;
  const query = {
    ...(search.trim() && { search: search.trim() }),
    ...(site && { facilityId: site }),
    ...(state && { active: state === 'active' }),
    page,
    pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...root(orgId), query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/teams', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useRefreshTeams() {
  const orgId = useSignedIn().organization.id;
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId) });
}
