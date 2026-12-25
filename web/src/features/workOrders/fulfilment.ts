import { useMutation, useQuery } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import { isPassing } from '../../api/queries';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { useOrgId } from '../assets/assets';
import { fileBody } from '../files/files';
import { PRIORITIES } from '../workCatalog/workCatalog';
import { useRefreshWorkOrders, workOrderRoot, type WorkOrderDetails, type WorkOrderItem, type WorkOrderStatus } from './workOrders';

export type TimeEntryItem = components['schemas']['TimeEntryItem'];

export const MY_JOBS_ADDRESS = '/field/my-jobs';
export const myJobAddress = (id: string) => `${MY_JOBS_ADDRESS}/${id}`;

/** The states of work that has not ended. The server takes one of them for each question. */
const UNFINISHED = ['Assigned', 'Viewed', 'InProgress', 'OnHold', 'Postponed', 'PendingReview'] as const satisfies readonly WorkOrderStatus[];
const TIME_STATUSES: readonly WorkOrderStatus[] = ['InProgress', 'OnHold'];
const FILE_STATUSES: readonly WorkOrderStatus[] = ['Assigned', 'Viewed', 'InProgress', 'OnHold', 'Postponed'];

export const canAddTime = ({ canWork, status }: WorkOrderDetails) => canWork && TIME_STATUSES.includes(status);
export const canAddFile = ({ canWork, status }: WorkOrderDetails) => canWork && FILE_STATUSES.includes(status);

/** The most urgent work first, then what is due first. Work without a due date comes last. */
function byUrgency(one: WorkOrderItem, other: WorkOrderItem) {
  const due = (item: WorkOrderItem) => (item.dueAt ? Date.parse(item.dueAt) : Number.MAX_SAFE_INTEGER);
  return PRIORITIES.indexOf(other.priority) - PRIORITIES.indexOf(one.priority) || due(one) - due(other) || one.number.localeCompare(other.number);
}

/** All unfinished work of the signed-in person. */
export function useMyJobs() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'mine'],
    queryFn: async ({ signal }) => {
      const lists = await Promise.all(UNFINISHED.map((status) => readAll((page) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders', {
        params: { path: { orgId }, query: { group: 'AssignedToMe', status, ...page } }, signal,
      })))));
      // Work that moves on between two answers can stand in both.
      return [...new Map(lists.flat().map((item) => [item.id, item])).values()].sort(byUrgency);
    },
  });
}

/** Every recorded time, the latest first. */
export function useTimeEntries(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'times', id],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/time-entries', { params: { path: { orgId, id }, query }, signal }))
    )),
  });
}

export const minutesOf = (entries: readonly TimeEntryItem[]) => entries.reduce((sum, { minutes }) => sum + (minutes ?? 0), 0);

/** The files that belong to the doing of the work. Photos of a request stand in the work order itself. */
export function useWorkFiles(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'files', id],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/files', { params: { path: { orgId, id }, query }, signal }))
    )),
  });
}

export function useSendFile(id: string) {
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  return (file: File) => sendOnce([orgId, id, 'file', file.name, file.type, file.size, file.lastModified], (key) => {
    const { headers, ...body } = fileBody(file);
    return unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/files', {
      params: { path: { orgId, id }, query: { name: file.name } }, ...body, headers: { ...headers, ...key },
    }));
  }).finally(refresh);
}

const STEPS = {
  view: '/api/v1/orgs/{orgId}/work-orders/{id}/view',
  start: '/api/v1/orgs/{orgId}/work-orders/{id}/start',
  resume: '/api/v1/orgs/{orgId}/work-orders/{id}/resume',
  close: '/api/v1/orgs/{orgId}/work-orders/{id}/close',
} as const;
export type Step = keyof typeof STEPS;

/** The steps that need nothing but a press of a button. */
export function useStep({ id, version }: WorkOrderDetails) {
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const { mutate, isPending, isSuccess, error, variables } = useMutation({
    mutationFn: (sent: { step: Step; version: number }) => sendOnce([orgId, id, sent], (headers) => (
      unwrap(api.POST(STEPS[sent.step], { params: { path: { orgId, id } }, body: { version: sent.version }, headers }))
    )),
    onSettled: refresh,
  });
  // The work has changed since, so the page shows what became of the lost request.
  const isAnswered = isPassing(error) && variables?.version !== version;
  return {
    send: (step: Step) => mutate({ step, version }),
    pending: isPending ? variables.step : null,
    isSuccess,
    error: isAnswered ? null : error,
  };
}
