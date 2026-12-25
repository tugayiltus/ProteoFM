import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSearchParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useSignedIn } from '../../shell/useSignedIn';

export type MemberItem = components['schemas']['MemberItem'];
export type Grant = components['schemas']['Grant'];
export type Role = components['schemas']['Role'];
export type SiteRole = Exclude<Role, 'OrgAdmin'>;

/** The roles that are given for single sites. */
export const SITE_ROLES = ['FacilityAdmin', 'Planner', 'Technician', 'Requester'] as const satisfies readonly SiteRole[];
export const ROLES: readonly Role[] = ['OrgAdmin', ...SITE_ROLES];

export const PAGE_SIZE = 25;

export interface MemberFilter { search: string; role: Role | null; site: string | null; state: 'active' | 'inactive' | null; page: number }

const root = (orgId: string) => ['orgs', orgId, 'members'] as const;

/** The filter stands in the address, so that a person can share or reload what they see. */
export function useMemberFilter() {
  const [address, setAddress] = useSearchParams();
  const state = address.get('state');
  const page = Number(address.get('page'));
  const filter: MemberFilter = {
    search: address.get('search') ?? '',
    role: ROLES.find((role) => role === address.get('role')) ?? null,
    site: address.get('site'),
    state: state === 'active' || state === 'inactive' ? state : null,
    page: Number.isInteger(page) && page > 0 ? page : 1,
  };
  const change = (name: keyof MemberFilter, value: string | null) => setAddress((current) => {
    const next = new URLSearchParams(current);
    // Another filter gives other pages, so the person starts again at the first one.
    next.delete('page');
    next.delete(name);
    if (value) {
      next.append(name, value);
    }

    return next;
  }, { replace: true });
  return { filter, change };
}

export function useMembers({ search, role, site, state, page }: MemberFilter) {
  const orgId = useSignedIn().organization.id;
  const query = {
    ...(search.trim() && { search: search.trim() }),
    ...(role && { role }),
    ...(site && { facilityId: site }),
    ...(state && { active: state === 'active' }),
    page,
    pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...root(orgId), query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/members', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useRefreshMembers() {
  const orgId = useSignedIn().organization.id;
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId) });
}
