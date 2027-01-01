import { keepPreviousData, onlineManager, useQuery, useQueryClient } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { useSyncExternalStore } from 'react';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { workOrderRoot } from '../workOrders/workOrders';

type Schemas = components['schemas'];

export type PermitItem = Schemas['WorkPermitItem'];
export type PermitDetails = Schemas['WorkPermitDetails'];
export type PermitState = Schemas['WorkPermitState'];
export type PermitAction = Schemas['PermitAction'];
export type PermitTerms = Schemas['PermitTerms'];
type PermitTypeReference = Schemas['PermitTypeReference'];

export const PERMIT_STATES = [
  'Draft', 'Submitted', 'Reviewed', 'Approved', 'Active', 'Suspended', 'Expired', 'HandedBack', 'Closed', 'Refused', 'Withdrawn', 'Renewed',
] as const satisfies readonly PermitState[];
export const PERMIT_COLORS = {
  Draft: 'neutral', Submitted: 'warning', Reviewed: 'warning', Approved: 'info', Active: 'success', Suspended: 'error', Expired: 'error',
  HandedBack: 'warning', Closed: 'neutral', Refused: 'error', Withdrawn: 'neutral', Renewed: 'neutral',
} as const satisfies Record<PermitState, string>;

export const PERMITS_ADDRESS = '/work-permits';
export const permitAddress = (id: string) => `${PERMITS_ADDRESS}/${id}`;

const SYSTEM_TYPES = ['hot_work', 'work_at_height', 'confined_space'] as const;

/** The name of a type: a built-in one is translated, the others have a name of their own. */
export function permitTypeName(t: TFunction, { key, name }: Pick<PermitTypeReference, 'key' | 'name'>) {
  const known = SYSTEM_TYPES.find((one) => one === key);
  return known ? t(`permitTypes.system.${known}`) : name ?? key ?? '';
}

export const permitRoot = (orgId: string) => ['orgs', orgId, 'work-permits'] as const;

interface Filter { search: string; state: PermitState | null; type: string | null; site: string | null; page: number }

export function usePermits({ search, state, type, site, page }: Filter) {
  const orgId = useOrgId();
  const query = {
    ...(search.trim() && { search: search.trim() }), ...(state && { state }), ...(type && { permitTypeId: type }), ...(site && { facilityId: site }),
    page, pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...permitRoot(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-permits', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function usePermit(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...permitRoot(orgId), 'one', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-permits/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

/** What the work needs, and the permits that it has. It hangs under the work, so each change of the work reads it again. */
export function useWorkOrderPermits(workOrderId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'permits', workOrderId],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{workOrderId}/permits', { params: { path: { orgId, workOrderId } }, signal }))
    ),
  });
}

/** Who may work under a permit of the type. */
export function usePermitCrew(workOrderId: string, permitTypeId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...permitRoot(orgId), 'crew', workOrderId, permitTypeId],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{workOrderId}/permit-crew', {
      params: { path: { orgId, workOrderId }, query: { permitTypeId } }, signal,
    })),
    enabled: permitTypeId !== '',
  });
}

/** Every type, also the ones out of use, because an old permit can still have one. */
export function useAllPermitTypes(isNeeded = true) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...permitRoot(orgId), 'types', 'all'],
    queryFn: ({ signal }) => readAll((query) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-permit-types', { params: { path: { orgId }, query }, signal }))),
    enabled: isNeeded,
  });
}

/** Sends a change that counts once, and reads the permits and the work again. A permit can stop the work, and the work can end a permit. */
export function useSendPermit() {
  const orgId = useOrgId();
  const client = useQueryClient();
  const refresh = () => Promise.all([
    client.invalidateQueries({ queryKey: permitRoot(orgId) }),
    client.invalidateQueries({ queryKey: workOrderRoot(orgId) }),
  ]);
  const send = async <T>(content: readonly unknown[], post: (headers: Record<string, string>) => Promise<T>): Promise<T | null> => {
    let answer: T | null = null;
    await sendOnce([orgId, 'work permit', ...content], async (headers) => {
      answer = await post(headers);
    });
    await refresh();
    return answer;
  };
  return { orgId, send, refresh };
}

/** Every step of one permit. Nothing is kept to be sent later: without a connection a step is refused at once. */
export function usePermitSteps(id: string) {
  const { orgId, send, refresh } = useSendPermit();
  const params = { path: { orgId, id } };
  return {
    refresh,
    update: (body: Schemas['WorkPermitChange']) => send(['update', id, body], (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/work-permits/{id}', { params, headers, body }))
    )),
    submit: (body: Schemas['PermitStep']) => send(['submit', id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/work-permits/{id}/submit', { params, headers, body }))
    )),
    review: (body: Schemas['PermitStep']) => send(['review', id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/work-permits/{id}/review', { params, headers, body }))
    )),
    approve: (body: Schemas['PermitSignature']) => send(['approve', id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/work-permits/{id}/approve', { params, headers, body }))
    )),
    refuse: (body: Schemas['PermitStepWithReason']) => send(['refuse', id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/work-permits/{id}/refuse', { params, headers, body }))
    )),
    withdraw: (body: Schemas['PermitStep']) => send(['withdraw', id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/work-permits/{id}/withdraw', { params, headers, body }))
    )),
    start: (body: Schemas['PermitStart']) => send(['start', id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/work-permits/{id}/start', { params, headers, body }))
    )),
    suspend: (body: Schemas['PermitStepWithReason']) => send(['suspend', id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/work-permits/{id}/suspend', { params, headers, body }))
    )),
    renew: (body: Schemas['PermitRenewal']) => send(['renew', id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/work-permits/{id}/renew', { params, headers, body }))
    )),
    handBack: (body: Schemas['PermitSignature']) => send(['hand back', id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/work-permits/{id}/hand-back', { params, headers, body }))
    )),
    close: (body: Schemas['PermitStep']) => send(['close', id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/work-permits/{id}/close', { params, headers, body }))
    )),
  };
}

/** Whether the browser has a connection. A permit is decided on the server only, so the page offers no step without one. */
export const useIsOnline = () => useSyncExternalStore((onChange) => onlineManager.subscribe(onChange), () => onlineManager.isOnline());
