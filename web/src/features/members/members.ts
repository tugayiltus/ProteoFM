import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { isAllowed } from '../../api/session';
import { PAGE_SIZE, useAddressFilter, type StateFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';

export type MemberItem = components['schemas']['MemberItem'];
export type Grant = components['schemas']['Grant'];
export type OwnRole = components['schemas']['OwnRoleGrant'];
export type Role = components['schemas']['Role'];
export type SiteRole = Exclude<Role, 'OrgAdmin'>;

/** The roles that are given for single sites. */
export const SITE_ROLES = [
  'FacilityAdmin', 'Planner', 'Technician', 'SecurityGuard', 'StoreKeeper', 'Purchaser', 'Requester',
] as const satisfies readonly SiteRole[];
export const ROLES: readonly Role[] = ['OrgAdmin', ...SITE_ROLES];
/** The roles that may buy. */
const PURCHASER_ROLES: readonly Role[] = ['OrgAdmin', 'FacilityAdmin', 'Purchaser'];

export interface MemberFilter { search: string; role: Role | null; site: string | null; state: StateFilter; page: number }

const root = (orgId: string) => ['orgs', orgId, 'members'] as const;

export function useMemberFilter() {
  const address = useAddressFilter();
  const filter: MemberFilter = {
    search: address.search,
    role: ROLES.find((role) => role === address.text('role')) ?? null,
    site: address.text('site'),
    state: address.state,
    page: address.page,
  };
  return { address, filter };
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

/** How many people the search for a person shows at once. */
export const PEOPLE_PAGE_SIZE = 10;

/** Active members to choose from. With a site only those who may work there. */
export function usePeople(search: string, page: number, worksIn?: string) {
  const orgId = useSignedIn().organization.id;
  const query = {
    ...(search.trim() && { search: search.trim() }), ...(worksIn && { worksIn }), active: true, page, pageSize: PEOPLE_PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...root(orgId), query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/members', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** So many members does the server give at most in one answer. */
const LARGEST_PAGE = 100;

/**
 * The name of a member, where only the id is known. The server cannot look up a member by the id, so only the first members
 * are searched. Undefined means that the name is not known here.
 */
export function useMemberName(id: string | null): string | undefined {
  const account = useSignedIn();
  const orgId = account.organization.id;
  const { data } = useQuery({
    queryKey: [...root(orgId), 'names'],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/members', {
      params: { path: { orgId }, query: { active: true, page: 1, pageSize: LARGEST_PAGE } }, signal,
    })),
    enabled: id !== null && isAllowed(account, 'ViewMembers'),
  });
  return data?.items.find((member) => member.id === id)?.displayName;
}

/** The people who may buy for this site, out of all active members. */
export function usePurchasers(site: string) {
  const orgId = useSignedIn().organization.id;
  return useQuery({
    queryKey: [...root(orgId), 'purchasers', site],
    enabled: site !== '',
    queryFn: async ({ signal }) => {
      const members = await readAll((query) => (
        unwrap(api.GET('/api/v1/orgs/{orgId}/members', { params: { path: { orgId }, query: { ...query, active: true } }, signal }))
      ));
      return members.filter(({ grants }) => grants.some(({ role, facilityId }) => (
        PURCHASER_ROLES.includes(role) && (facilityId === null || facilityId === site)
      )));
    },
  });
}

export function useRefreshMembers() {
  const orgId = useSignedIn().organization.id;
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId) });
}
