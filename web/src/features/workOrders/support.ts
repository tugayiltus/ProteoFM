import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import { workOrderRoot, type WorkOrderDetails, type WorkOrderStatus } from './workOrders';

export type SupportRequestItem = components['schemas']['SupportRequestItem'];
export type SupportKind = components['schemas']['SupportKind'];
export type SupportState = components['schemas']['SupportState'];

export const SUPPORT_KINDS = ['Support', 'Handover'] as const satisfies readonly SupportKind[];
export const SUPPORT_COLORS = { Waiting: 'warning', Approved: 'success', Refused: 'error', Lapsed: 'neutral' } as const satisfies Record<SupportState, string>;

const IN_HAND: readonly WorkOrderStatus[] = ['Assigned', 'Viewed', 'InProgress', 'OnHold'];
/** Only the person who has the work asks, and only until it is handed in. */
export const canAskForSupport = ({ canWork, status }: WorkOrderDetails) => canWork && IN_HAND.includes(status);

/** What was asked for one piece of work, the latest first. */
export function useSupportRequests(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'support', id],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/support-requests', { params: { path: { orgId, id } }, signal }))
    ),
  });
}

/** What waits for a planner in a site, the oldest first. */
export function useWaitingSupport(site: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'waiting-support', site],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/support-requests', { params: { path: { orgId }, query: { facilityId: site } }, signal }))
    ),
  });
}
