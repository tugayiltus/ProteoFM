import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import type { WorkPriority } from '../workCatalog/workCatalog';

export type WorkOrderItem = components['schemas']['WorkOrderItem'];
export type WorkOrderDetails = components['schemas']['WorkOrderDetails'];
export type WorkOrderHistoryItem = components['schemas']['WorkOrderHistoryItem'];
export type WorkOrderStatus = components['schemas']['WorkOrderStatus'];
export type TargetName = 'assigneeId' | 'teamId' | 'departmentId';

/** The states that work in the list can have. A request that waits for a decision is no work yet. */
export const WORK_STATUSES = [
  'Open', 'Assigned', 'Viewed', 'InProgress', 'OnHold', 'Postponed', 'PendingReview', 'Closed', 'Rejected', 'Cancelled',
] as const satisfies readonly WorkOrderStatus[];
export const STATUS_COLORS = {
  PendingApproval: 'warning', Open: 'info', Assigned: 'info', Viewed: 'info', InProgress: 'info', OnHold: 'warning', Postponed: 'warning',
  PendingReview: 'warning', Closed: 'success', Rejected: 'error', Cancelled: 'neutral',
} as const satisfies Record<WorkOrderStatus, string>;

/** Whose work the list shows. The last one is no group for the server, but a person looks for it in the same place. */
export const SHOWN = ['AssignedToMe', 'MyTeams', 'MyDepartments', 'MyRequests', 'CreatedByMe', 'Unassigned'] as const;
export type Shown = (typeof SHOWN)[number];

export const WORK_ORDERS_ADDRESS = '/work-orders';
export const workOrderAddress = (id: string) => `${WORK_ORDERS_ADDRESS}/${id}`;
export const editWorkOrderAddress = (id: string) => `${workOrderAddress(id)}/edit`;
export const newWorkOrderAddress = (assetId?: string) => `${WORK_ORDERS_ADDRESS}/new${assetId ? `?asset=${assetId}` : ''}`;

export const workOrderRoot = (orgId: string) => ['orgs', orgId, 'work-orders'] as const;

interface Filter {
  search: string;
  shown: Shown | null;
  status: WorkOrderStatus | null;
  priority: WorkPriority | null;
  site: string | null;
  team: string | null;
  dueFrom: string | null;
  dueTo: string | null;
  page: number;
}

export function useWorkOrders({ search, shown, status, priority, site, team, dueFrom, dueTo, page }: Filter) {
  const orgId = useOrgId();
  const query = {
    ...(search.trim() && { search: search.trim() }),
    ...(shown && (shown === 'Unassigned' ? { unassigned: true } : { group: shown })),
    ...(status && { status }),
    ...(priority && { priority }),
    ...(site && { facilityId: site }),
    ...(team && { teamId: team }),
    ...(dueFrom && { dueFrom }),
    ...(dueTo && { dueTo }),
    page,
    pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useWorkOrder(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'one', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}', { params: { path: { orgId, id } } })),
  });
}

export function useWorkOrderHistory(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'history', id, page],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/history', { params: { path: { orgId, id }, query } })),
    placeholderData: keepPreviousData,
  });
}

export function useRefreshWorkOrders() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: workOrderRoot(orgId) });
}
