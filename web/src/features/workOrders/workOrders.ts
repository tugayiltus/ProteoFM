import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { costsRoot } from '../costs/costs';
import { periodAddress, periodQuery, type Period } from '../reports/period';
import type { WorkPriority } from '../workCatalog/workCatalog';

export type WorkOrderItem = components['schemas']['WorkOrderItem'];
export type WorkOrderDetails = components['schemas']['WorkOrderDetails'];
export type WorkOrderHistoryItem = components['schemas']['WorkOrderHistoryItem'];
export type WorkOrderStatus = components['schemas']['WorkOrderStatus'];
export type WorkMeasure = components['schemas']['WorkMeasure'];
export type TargetName = 'assigneeId' | 'teamId' | 'departmentId';

/** The states that work in the list can have. A request that waits for a decision is no work yet. */
export const WORK_STATUSES = [
  'Open', 'Assigned', 'Viewed', 'InProgress', 'OnHold', 'Postponed', 'PendingReview', 'Closed', 'Rejected', 'Cancelled',
] as const satisfies readonly WorkOrderStatus[];
export const STATUS_COLORS = {
  PendingApproval: 'warning', Open: 'info', Assigned: 'info', Viewed: 'info', InProgress: 'info', OnHold: 'warning', Postponed: 'warning',
  PendingReview: 'warning', Closed: 'success', Rejected: 'error', Cancelled: 'neutral',
} as const satisfies Record<WorkOrderStatus, string>;

/** What a figure counts. The figures overlap, so nobody adds them up. */
export const MEASURES = [
  'Open', 'Unassigned', 'Overdue', 'DueToday', 'WaitingForApproval', 'Completed', 'Cancelled',
] as const satisfies readonly WorkMeasure[];

/** Whose work the list shows. The last one is no group for the server, but a person looks for it in the same place. */
export const SHOWN = ['AssignedToMe', 'MyTeams', 'MyDepartments', 'MyRequests', 'CreatedByMe', 'Unassigned'] as const;
export type Shown = (typeof SHOWN)[number];

/** The texts of the actions that the history of work and the list of activities name. */
const ACTIONS = {
  'request.created': 'requested', 'request.approved': 'approved', 'request.rejected': 'rejected', 'request.cancelled': 'withdrawn',
  'request.photo_added': 'fileAdded',
  'request.step_approved': 'stepApproved', 'request.step_passed_on': 'stepPassedOn', 'request.step_escalated': 'stepEscalated',
  'work_order.created': 'entered', 'work_order.updated': 'updated', 'work_order.cancelled': 'cancelled',
  'work_order.assigned': 'assigned', 'work_order.claimed': 'claimed',
  'work_order.viewed': 'viewed', 'work_order.started': 'started', 'work_order.held': 'held',
  'work_order.resumed': 'resumed', 'work_order.time_added': 'timeAdded',
  'work_order.commented': 'commented', 'work_order.file_added': 'fileAdded', 'work_order.pdf_sent': 'pdfSent',
  'work_order.submitted': 'submitted',
  'work_order.postponed': 'postponed', 'work_order.postponement_ended': 'postponementEnded',
  'work_order.closed': 'closed', 'work_order.returned': 'returned', 'work_order.reopened': 'reopened',
  'sla.recalculated': 'slaRecalculated',
  'work_order.escalated': 'escalated',
  'work_order.recurrence_set': 'recurrenceSet', 'work_order.recurrence_stopped': 'recurrenceStopped',
  'work_order.recurrence_ended': 'recurrenceEnded', 'work_order.recurred': 'recurred',
  'work_order.procedure_changed': 'procedureChanged', 'work_order.template_applied': 'templateApplied',
  'work_order.dependent_added': 'dependentAdded',
  'work_order.planned': 'planned', 'work_order.metered': 'metered', 'work_order.rescheduled': 'rescheduled',
  'work_order.scheduled': 'scheduled', 'work_order.booking_moved': 'bookingMoved',
  'work_order.handed_over': 'handedOver', 'work_order.unscheduled': 'unscheduled',
  'work_order.assigned_automatically': 'assignedAutomatically',
  'work_order.call_taken': 'callTaken', 'work_order.visit_planned': 'visitPlanned',
  'work_order.visit_arrived': 'visitArrived', 'work_order.visit_finished': 'visitFinished',
  'work_order.visit_closed': 'visitClosed',
  'work_order.condition_recorded': 'conditionRecorded', 'work_order.condition_released': 'conditionReleased',
  'work_order.place_checked': 'placeChecked', 'work_order.place_reviewed': 'placeReviewed',
  'work_order.threshold_exceeded': 'thresholdExceeded', 'work_order.field_rules_changed': 'fieldRulesChanged',
  'work_order.vendor_dispatched': 'vendorDispatched', 'work_order.vendor_replied': 'vendorReplied',
  'work_order.vendor_file_added': 'vendorFileAdded', 'work_order.vendor_note_changed': 'vendorNoteChanged',
  'work_order.vendor_note_added': 'vendorNoteAdded', 'work_order.vendor_returned': 'vendorReturned',
  'work_order.vendor_completed': 'vendorCompleted', 'work_order.vendor_cancelled': 'vendorCancelled',
  'work_order.vendor_file_shared': 'vendorFileShared', 'work_order.vendor_file_hidden': 'vendorFileHidden',
  'work_order.vendor_rated': 'vendorRated',
} as const;
const isKnownAction = (action: string): action is keyof typeof ACTIONS => action in ACTIONS;
/** The text of an action. One that this client does not know yet reads as a change. */
export const workOrderAction = (action: string) => (isKnownAction(action) ? ACTIONS[action] : 'updated');

export const WORK_ORDERS_ADDRESS = '/work-orders';
export const workOrderAddress = (id: string) => `${WORK_ORDERS_ADDRESS}/${id}`;
export const editWorkOrderAddress = (id: string) => `${workOrderAddress(id)}/edit`;
/** New work at a place. */
export const newWorkOrderAtAddress = (locationId: string) => `${WORK_ORDERS_ADDRESS}/new?location=${locationId}`;
export const newWorkOrderAddress = (assetId?: string) => `${WORK_ORDERS_ADDRESS}/new${assetId ? `?asset=${assetId}` : ''}`;
/** New work from a template, at the place of the work that it follows. The server keeps no link between the two. */
export const followUpAddress = (templateId: string, { asset, locationId, facilityId }: WorkOrderDetails, canSeeAssets: boolean) => (
  `${WORK_ORDERS_ADDRESS}/new?${new URLSearchParams({ template: templateId, ...(asset && canSeeAssets ? { asset: asset.id } : { location: locationId ?? facilityId }) })}`
);

interface CountedWork { period: Period; site: string | null; measure?: WorkMeasure; type?: string; team?: string }

/** The list with the work that a figure has counted. */
export function countedWorkAddress({ period, site, measure, type, team }: CountedWork) {
  const filters = Object.entries({ measure, type, team, site, ...periodAddress(period) }).filter((entry): entry is [string, string] => Boolean(entry[1]));
  return filters.length > 0 ? `${WORK_ORDERS_ADDRESS}?${new URLSearchParams(filters)}` : WORK_ORDERS_ADDRESS;
}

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
  measure: WorkMeasure | null;
  type: string | null;
  period: Period;
  page: number;
}

export function useWorkOrders({ search, shown, status, priority, site, team, dueFrom, dueTo, measure, type, period, page }: Filter) {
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
    ...(measure && { measure }),
    ...(type && { workTypeId: type }),
    ...periodQuery(period),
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

/** Reads the work orders again, and the costs that follow the time of the work. */
export function useRefreshWorkOrders() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return async () => {
    await Promise.all([workOrderRoot(orgId), costsRoot(orgId)].map((queryKey) => client.invalidateQueries({ queryKey })));
  };
}
