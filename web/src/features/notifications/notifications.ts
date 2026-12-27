import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { roundAddress } from '../cleaning/rounds';
import { certificateAddress, controlAddress } from '../controls/controls';
import { obligationAddress } from '../environment/environment';
import { findingAddress } from '../findings/findings';
import { requestAddress } from '../requests/requests';
import { incidentAddress } from '../security/incidents';
import { patrolAddress } from '../security/patrols';

export type NotificationItem = components['schemas']['NotificationItem'];
export type NotificationPreferences = components['schemas']['NotificationPreferences'];

const notificationRoot = (orgId: string) => ['orgs', orgId, 'notifications'] as const;
const preferencesKey = (orgId: string) => ['orgs', orgId, 'notification-preferences'] as const;

/** Where a notification leads. A person who asked for the work reads it in the portal. */
export function notificationAddress({
  kind, workOrderId, findingId, controlPlanId, certificateId, cleaningRoundId, patrolRoundId, incidentId, environmentObligationId,
}: NotificationItem): string | null {
  if (cleaningRoundId) {
    return roundAddress(cleaningRoundId);
  }

  if (patrolRoundId) {
    return patrolAddress(patrolRoundId);
  }

  if (incidentId) {
    return incidentAddress(incidentId);
  }

  if (findingId) {
    return findingAddress(findingId);
  }

  if (controlPlanId) {
    return controlAddress(controlPlanId);
  }

  if (certificateId) {
    return certificateAddress(certificateId);
  }

  if (environmentObligationId) {
    return obligationAddress(environmentObligationId);
  }

  if (!workOrderId) {
    return null;
  }

  return kind === 'RequestApproved' || kind === 'RequestRejected' ? requestAddress(workOrderId) : `/work-orders/${workOrderId}`;
}

/** One page of the notifications of the signed-in person, the newest first. */
export function useNotifications(page: number, unreadOnly: boolean) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE, unreadOnly };
  return useQuery({
    queryKey: [...notificationRoot(orgId), query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/notifications', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** Marks one notification as read, or all of them without an id. */
export function useMarkRead() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return useMutation({
    mutationFn: (id: string | null) => unwrap(id
      ? api.POST('/api/v1/orgs/{orgId}/notifications/{id}/read', { params: { path: { orgId, id } } })
      : api.POST('/api/v1/orgs/{orgId}/notifications/read-all', { params: { path: { orgId } } })),
    onSuccess: () => client.invalidateQueries({ queryKey: notificationRoot(orgId) }),
  });
}

export function usePreferences() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: preferencesKey(orgId),
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/notification-preferences', { params: { path: { orgId } } })),
  });
}

export function useSavePreferences() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return useMutation({
    mutationFn: (body: NotificationPreferences) =>
      unwrap(api.PUT('/api/v1/orgs/{orgId}/notification-preferences', { params: { path: { orgId } }, body })),
    onSuccess: (saved) => client.setQueryData(preferencesKey(orgId), saved),
  });
}
