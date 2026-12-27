import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE, type StateFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';

export type DepartmentItem = components['schemas']['DepartmentItem'];

const root = (orgId: string) => ['orgs', orgId, 'departments'] as const;

export const fullName = (path: readonly string[], name: string) => [...path, name].join(' › ');

export function useDepartments({ search, state, page }: { search: string; state: StateFilter; page: number }) {
  const orgId = useSignedIn().organization.id;
  const query = { ...(search.trim() && { search: search.trim() }), ...(state && { active: state === 'active' }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/departments', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** Every department, also the inactive ones, for a filter or a choice of several. Whoever may not see departments asks for none. */
export function useAllDepartments(isNeeded = true) {
  const orgId = useSignedIn().organization.id;
  return useQuery({
    queryKey: [...root(orgId), 'all'],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/departments', { params: { path: { orgId }, query }, signal }))
    )),
    enabled: isNeeded,
  });
}

export function useRefreshDepartments() {
  const orgId = useSignedIn().organization.id;
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId) });
}
