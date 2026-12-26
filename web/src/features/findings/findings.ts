import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import type { MeasuredQuantity, MeasuredUnit } from '../fieldRules/fieldRules';
import { useRefreshWorkOrders } from '../workOrders/workOrders';

type Schemas = components['schemas'];

export type FindingItem = Schemas['FindingItem'];
export type FindingWork = Schemas['FindingWork'];
/** The measurement outside its limits that a finding comes from. The generated types take its place with the next contract. */
interface FindingMeasurement extends Pick<Schemas['FieldConditionItem'], 'least' | 'most'> {
  quantity: MeasuredQuantity;
  unit: MeasuredUnit;
  value: number;
  measuredAt: string;
  latest: { value: number; measuredAt: string; isOutside: boolean } | null;
}
export type FindingDetails = Schemas['FindingDetails'] & { measurement?: FindingMeasurement | null };
export type FindingHistoryItem = Schemas['FindingHistoryItem'];
export type FindingSeverity = Schemas['FindingSeverity'];
export type FindingState = Schemas['FindingState'];
export type AutomaticWork = Schemas['AutomaticWork'];
export type InspectionItem = Schemas['InspectionItem'];

export const SEVERITIES = ['Low', 'Medium', 'High', 'Critical'] as const satisfies readonly FindingSeverity[];
export const AUTOMATIC_WORK = ['Never', 'CriticalOnly', 'EveryFailure'] as const satisfies readonly AutomaticWork[];

/** The queues of findings, in the order in which somebody works through them. */
export const FINDING_QUEUES = [
  'Open', 'Overdue', 'AwaitingVerification', 'ClosedInTime', 'Closed',
] as const satisfies readonly Schemas['FindingListState'][];
/** The queues of forms that nobody can count as conforming yet. */
export const FORM_QUEUES = ['WaitingSignature', 'MissingEvidence'] as const;
export type FindingQueue = (typeof FINDING_QUEUES)[number];
export type FormQueue = (typeof FORM_QUEUES)[number];

export const STATE_COLORS = {
  Open: 'info', InCorrection: 'info', AwaitingVerification: 'warning', Closed: 'success', Reopened: 'error',
} as const satisfies Record<FindingState, string>;
export const SEVERITY_COLORS = {
  Low: 'neutral', Medium: 'info', High: 'warning', Critical: 'error',
} as const satisfies Record<FindingSeverity, string>;

/** The texts of the actions that the history of a finding names. */
const ACTIONS = {
  'finding.created': 'created', 'finding.assigned': 'assigned', 'finding.corrected': 'corrected', 'finding.order_created': 'orderCreated',
  'finding.verified': 'verified', 'finding.verification_failed': 'verificationFailed', 'finding.reopened': 'reopened',
  'finding.measured_inside': 'measuredInside',
} as const;
const isKnownAction = (action: string): action is keyof typeof ACTIONS => action in ACTIONS;
/** The text of an action. One that this client does not know yet reads as a change. */
export const findingAction = (action: string) => (isKnownAction(action) ? ACTIONS[action] : 'changed');

export const FINDINGS_ADDRESS = '/findings';
export const findingAddress = (id: string) => `/findings/${id}`;

const root = (orgId: string) => ['orgs', orgId, 'findings'] as const;
export const ruleKey = (orgId: string) => ['orgs', orgId, 'finding-rule'] as const;

interface Filter {
  queue: FindingQueue | null;
  severity: FindingSeverity | null;
  site: string | null;
  program: string | null;
  mine: boolean;
  page: number;
}

/** One queue of findings. Without a queue nothing is asked. */
export function useFindings({ queue, severity, site, program, mine, page }: Filter) {
  const orgId = useOrgId();
  const query = {
    ...(queue && { state: queue }),
    ...(severity && { severity }),
    ...(site && { facilityId: site }),
    ...(program && { programId: program }),
    ...(mine && { mine }),
    page,
    pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...root(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/findings', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
    enabled: queue !== null,
  });
}

/** The findings of one work order or of one inspection. */
export function useFindingsOf(source: { workOrderId: string } | { inspectionId: string }, page: number) {
  const orgId = useOrgId();
  const query = { ...source, page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/findings', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** Forms that wait for a signature or for a proof. */
export function useFormQueue(queue: FormQueue | null, { site, program, page }: Pick<Filter, 'site' | 'program' | 'page'>) {
  const orgId = useOrgId();
  const query = { ...(site && { facilityId: site }), ...(program && { programId: program }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'forms', queue, query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/inspection-queues/{queue}', {
      params: { path: { orgId, queue: queue ?? 'WaitingSignature' }, query }, signal,
    })),
    placeholderData: keepPreviousData,
    enabled: queue !== null,
  });
}

export function useFinding(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'one', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/findings/{id}', { params: { path: { orgId, id } } })),
  });
}

export function useFindingHistory(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'history', id, page],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/findings/{id}/history', { params: { path: { orgId, id }, query } })),
    placeholderData: keepPreviousData,
  });
}

export function useRefreshFindings() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId) });
}

/** Sends a change once and reads findings and work again. After a failure too, because the change can have arrived. */
export function useSendFinding() {
  const refreshFindings = useRefreshFindings();
  const refreshWork = useRefreshWorkOrders();
  const refresh = () => Promise.all([refreshFindings(), refreshWork()]);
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
