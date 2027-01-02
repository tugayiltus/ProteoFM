import { useMutation, useQuery } from '@tanstack/react-query';
import { api, ApiError, readAll, unwrap } from '../../api/client';
import { isPassing } from '../../api/queries';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { useKept } from '../../shell/useKept';
import { clockTime } from '../../shell/zonedTime';
import { useOrgId } from '../assets/assets';
import { fileBody, pauseWhileChecked } from '../files/files';
import { todayIn } from '../maintenance/maintenance';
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

/** All unfinished work of the signed-in person. The server says which of it is late, as in the dashboard and the report. */
export function useMyJobs() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'mine'],
    queryFn: async ({ signal }) => {
      const read = (filter: { status: WorkOrderStatus } | { measure: 'Overdue' }) => (
        readAll((page) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders', {
          params: { path: { orgId }, query: { group: 'AssignedToMe', ...filter, ...page } }, signal,
        })))
      );
      const [overdue, ...lists] = await Promise.all([read({ measure: 'Overdue' }), ...UNFINISHED.map((status) => read({ status }))]);
      const late = new Set(overdue.map(({ id }) => id));
      // Work that moves on between two answers can stand in both.
      return [...new Map(lists.flat().map((item) => [item.id, { ...item, isOverdue: late.has(item.id) }])).values()].sort(byUrgency);
    },
  });
}

export type MyJob = NonNullable<ReturnType<typeof useMyJobs>['data']>[number];

/** What is running, what the server calls late, what is due today where the work is, and everything else. Each job stands once. */
export function jobGroups(jobs: readonly MyJob[]) {
  const groups = { running: [] as MyJob[], overdue: [] as MyJob[], today: [] as MyJob[], other: [] as MyJob[] };
  for (const job of jobs) {
    const isToday = job.dueAt !== null && clockTime(job.dueAt, job.timeZone).startsWith(todayIn(job.timeZone));
    groups[job.status === 'InProgress' ? 'running' : job.isOverdue ? 'overdue' : isToday ? 'today' : 'other'].push(job);
  }

  return groups;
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
    refetchInterval: ({ state }) => pauseWhileChecked(state.data?.map(({ scanState }) => scanState)),
  });
}

/** Sends a change once and reads the work again. After a failure too, because the change can have arrived. */
export function useSendWork() {
  const refresh = useRefreshWorkOrders();
  return async (...[content, send]: Parameters<typeof sendOnce>) => {
    try {
      await sendOnce(content, send);
    } catch (error) {
      void refresh();
      throw error;
    }

    await refresh();
  };
}

const REFUSED_STATUSES = [409, 422];
const IN_PROGRESS = 'idempotency.in_progress';
const WRONG_CONTENT = 'validation.failed';

/**
 * Whether the answer to a repeated request proves that the first one was not carried out. Wrong content was wrong the first time too,
 * and the server looks for the key before it refuses for another reason. It proves nothing when the server does not get that far,
 * because the session has ended, the person may not do this any more or has to wait.
 */
export const isSettled = (error: unknown) => error instanceof ApiError && error.code !== IN_PROGRESS
  && (error.code === WRONG_CONTENT || REFUSED_STATUSES.includes(error.status));

/** What somebody did in the time. Work comes first, because most time is that. */
export const ACTIVITIES = ['Work', 'Travel', 'Preparation', 'Documentation'] as const satisfies readonly TimeEntryItem['activity'][];

interface UnconfirmedTime { values: { activity: string; startedAt: string; endedAt: string; note: string } }

/** Time that was sent and whose answer is missing. It outlives its dialog, so that the same time is never entered again by mistake. */
export const useUnconfirmedTime = (id: string) => useKept<UnconfirmedTime>(useOrgId(), 'time', id);

export function useSendFile(id: string) {
  const orgId = useOrgId();
  const sendWork = useSendWork();
  return (file: File) => sendWork([orgId, id, 'file', file.name, file.type, file.size, file.lastModified], (key) => {
    const { headers, ...body } = fileBody(file);
    return unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/files', {
      params: { path: { orgId, id }, query: { name: file.name } }, ...body, headers: { ...headers, ...key },
    }));
  });
}

const STEPS = {
  view: '/api/v1/orgs/{orgId}/work-orders/{id}/view',
  start: '/api/v1/orgs/{orgId}/work-orders/{id}/start',
  resume: '/api/v1/orgs/{orgId}/work-orders/{id}/resume',
  close: '/api/v1/orgs/{orgId}/work-orders/{id}/close',
} as const;
export type Step = keyof typeof STEPS;

/** Starts a job from a list. The row moves to another group with it, so the answer belongs to the list and not to the row. */
export function useStartJob() {
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  return useMutation({
    mutationFn: ({ id, version }: Pick<MyJob, 'id' | 'version'>) => (
      sendOnce([orgId, id, { step: 'start', version }], (headers) => (
        unwrap(api.POST(STEPS.start, { params: { path: { orgId, id } }, body: { version }, headers }))
      ))
    ),
    onSettled: refresh,
  });
}

/** The steps that need nothing but a press of a button. */
export function useStep({ id, version }: Pick<WorkOrderDetails, 'id' | 'version'>) {
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const { mutate, isPending, isSuccess, error, variables, submittedAt } = useMutation({
    mutationFn: (sent: { step: Step; version: number }) => sendOnce([orgId, id, sent], (headers) => (
      unwrap(api.POST(STEPS[sent.step], { params: { path: { orgId, id } }, body: { version: sent.version }, headers }))
    )),
    onSettled: refresh,
  });
  // The work has changed since, by this request or by somebody else. The same request cannot be sent any more.
  const isOvertaken = isPassing(error) && variables?.version !== version;
  return {
    /** What follows a step waits until the work has been read again. */
    send: (step: Step, onDone?: () => void) => mutate({ step, version }, { onSuccess: onDone }),
    pending: isPending ? variables.step : null,
    isSuccess,
    error,
    isOvertaken,
    submittedAt,
  };
}
