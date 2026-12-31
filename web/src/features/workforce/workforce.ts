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
export type QualificationItem = Schemas['QualificationItem'];
export type ServiceZoneItem = Schemas['ServiceZoneItem'];
export type ZonePlace = ServiceZoneItem['places'][number];
export type LeaveItem = Schemas['LeaveItem'];
export type LeaveImpact = Schemas['LeaveImpact'];
export type LeaveConflict = LeaveImpact['conflicts'][number];
export type LeaveStatus = Schemas['LeaveStatus'];
export type AffectedWork = Schemas['AffectedWork'];
export type OutsideConflict = Schemas['OutsideConflictItem'];
export type ConflictReview = Exclude<Schemas['OutsideReview'], 'None'>;

export const ASSIGNMENT_MODES = ['Off', 'Proposal', 'Automatic'] as const satisfies readonly AssignmentMode[];
export const LEAVE_STATUSES = ['Waiting', 'Approved', 'Rejected', 'Cancelled'] as const satisfies readonly LeaveStatus[];
export const CONFLICT_REVIEWS = ['Open', 'Accepted', 'Ignored'] as const satisfies readonly ConflictReview[];
export const WORKFORCE_ADDRESS = '/workforce';
/** The emails of the server lead to these two addresses as well. */
export const LEAVE_ADDRESS = `${WORKFORCE_ADDRESS}?tab=leave`;
export const OWN_ADDRESS = `${WORKFORCE_ADDRESS}?tab=own`;
export const SCHEDULE_ADDRESS = '/work-schedule';
export const CONFLICTS_ADDRESS = '/outside-people/conflicts';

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

/** Every shift of a site, also the ones out of use, because work of the past can belong to them. */
export function useAllShifts(site: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'shifts', 'all', site],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/shifts', { params: { path: { orgId }, query: { ...query, facilityId: site } }, signal }))
    )),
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

/** What a person has proof of, the newest first. */
export function useQualifications(person: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'qualifications', person],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/workforce/{id}/qualifications', { params: { path: { orgId, id: person } }, signal }))
    ),
  });
}

/** The proof of the signed-in person. It needs no right to plan. */
export function useOwnQualifications() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'qualifications', 'mine'],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/workforce/mine/qualifications', { params: { path: { orgId } }, signal })),
  });
}

export function useZones(site: string, state: StateFilter, page: number) {
  const orgId = useOrgId();
  const query = { facilityId: site, ...activeOf(state), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'zones', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/service-zones', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** The leave of everybody who works in the site. */
export function useLeaveRequests(site: string, status: LeaveStatus | null, page: number) {
  const orgId = useOrgId();
  const query = { facilityId: site, ...(status && { status }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'leave', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/leave-requests', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** Every request of the site that waits for a decision. */
export function useWaitingLeave(site: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'leave', 'waiting', site],
    queryFn: ({ signal }) => readAll((page) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/leave-requests', { params: { path: { orgId }, query: { ...page, facilityId: site, status: 'Waiting' } }, signal }))
    )),
  });
}

/** What outside systems sent about the people of a site and what does not fit our plan. */
export function useOutsideConflicts(site: string, review: ConflictReview, page: number) {
  const orgId = useOrgId();
  const query = { facilityId: site, review, page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'conflicts', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/outside-people/conflicts', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** Says whether an entry from outside counts. It goes with the version that the person saw. */
export function useDecideConflict() {
  const orgId = useOrgId();
  const send = useSendWorkforce();
  return ({ entry: { id, version }, isAccepted }: { entry: OutsideConflict; isAccepted: boolean }) => {
    const body = { version, isAccepted };
    return send(['outside conflict', orgId, id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/outside-people/conflicts/{id}/decide', { params: { path: { orgId, id } }, headers, body }))
    ));
  };
}

export function useOwnLeave(page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'leave', 'mine', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/leave-requests/mine', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** What is planned for the person on the days of a leave, and who else could do it. */
export function useLeaveImpact(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'leave', 'impact', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/leave-requests/{id}/impact', { params: { path: { orgId, id } }, signal })),
  });
}

/** Work whose person cannot do it any more as it is planned. */
export function useAffectedWork(site: string, page: number) {
  const orgId = useOrgId();
  const query = { facilityId: site, page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'affected', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/workforce/affected', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}
