import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { isAllowedIn } from '../../api/session';
import { PAGE_SIZE, type StateFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useOrgId } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { workOrderRoot } from '../workOrders/workOrders';

type Schemas = components['schemas'];
export type WorkforcePerson = Schemas['WorkforcePerson'];
export type SkillItem = Schemas['SkillItem'];
export type ShiftItem = Schemas['ShiftItem'];
export type AssignmentMode = Schemas['AssignmentMode'];
export type AssignmentPolicyItem = Schemas['AssignmentPolicyItem'];

export const ASSIGNMENT_MODES = ['Off', 'Proposal', 'Automatic'] as const satisfies readonly AssignmentMode[];
export const WORKFORCE_ADDRESS = '/workforce';
export const SCHEDULE_ADDRESS = '/work-schedule';

export const workforceRoot = (orgId: string) => ['orgs', orgId, 'workforce'] as const;

/** Reads everything again that a change of a shift, a person or a time can reach: also the work itself. */
export function useRefreshWorkforce() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => Promise.all([workforceRoot(orgId), workOrderRoot(orgId)].map((queryKey) => client.invalidateQueries({ queryKey })));
}

/** Sends a change once and reads everything again. After a refusal too, because it means that somebody else was first. */
export function useSendWorkforce() {
  const refresh = useRefreshWorkforce();
  return async (...[content, send]: Parameters<typeof sendOnce>) => {
    try {
      await sendOnce(content, send);
    } finally {
      await refresh();
    }
  };
}

/** The sites whose work the person plans. */
export function usePlannedSites() {
  const account = useSignedIn();
  const { data, error } = useLocationTree();
  const sites = data?.filter(({ id, kind, isActive }) => kind === 'Facility' && isActive && isAllowedIn(account, 'ManageWorkOrders', id));
  return { sites, error };
}

export type PlannedSite = NonNullable<ReturnType<typeof usePlannedSites>['sites']>[number];

export function usePeopleOfSite(site: string, search: string, page: number, pageSize = PAGE_SIZE) {
  const orgId = useOrgId();
  const query = { facilityId: site, ...(search.trim() && { search: search.trim() }), page, pageSize };
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'people', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/workforce', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** Everybody who can do work in the site, for a choice. */
export function useAllPeopleOfSite(site: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'people', 'all', site],
    queryFn: ({ signal }) => readAll((page) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/workforce', { params: { path: { orgId }, query: { facilityId: site, ...page } }, signal }))
    )),
  });
}

const activeOf = (state: StateFilter) => (state ? { isActive: state === 'active' } : {});

export function useSkills(state: StateFilter, page: number) {
  const orgId = useOrgId();
  const query = { ...activeOf(state), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'skills', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/skills', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** Every skill, also the ones out of use, because a person can still have them. */
export function useAllSkills() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'skills', 'all'],
    queryFn: ({ signal }) => readAll((query) => unwrap(api.GET('/api/v1/orgs/{orgId}/skills', { params: { path: { orgId }, query }, signal }))),
  });
}

export function useShifts(site: string, state: StateFilter, page: number) {
  const orgId = useOrgId();
  const query = { facilityId: site, ...activeOf(state), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'shifts', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/shifts', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** How far the site lets the assistant assign work. */
export function useAssignmentPolicy(site: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'policy', site],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/assignment-policies/{facilityId}', { params: { path: { orgId, facilityId: site } }, signal }))
    ),
  });
}
