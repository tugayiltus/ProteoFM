import { hashKey, keepPreviousData, useMutation, useQuery } from '@tanstack/react-query';
import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { fileNameOf } from '../../shell/fileName';
import { saveFile } from '../../shell/saveFile';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { periodQuery, type Period } from '../reports/period';
import type { ExportFormat } from '../reports/reports';
import type { WorkPriority } from '../workCatalog/workCatalog';
import { workOrderRoot, type WorkMeasure, type WorkOrderStatus } from '../workOrders/workOrders';

type Schemas = components['schemas'];
export type ServiceCallItem = Schemas['ServiceCallItem'];
export type ServiceCallDetails = Schemas['ServiceCallDetails'];
export type CallSource = Schemas['CallSource'];
export type CallChannel = Schemas['CallChannel'];
export type VisitItem = Schemas['VisitItem'];
export type VisitView = Schemas['VisitView'];
export type VisitStep = NonNullable<Schemas['VisitStep']>;
export type VisitState = Schemas['VisitState'];
export type VisitCandidate = Schemas['VisitCandidate'];
export type FieldPerson = Schemas['FieldPerson'];
export type MapPoint = Schemas['MapPoint'];

export const CALL_SOURCES = ['Phone', 'Email', 'InPerson', 'Department', 'Portal'] as const satisfies readonly CallSource[];
export const CALL_CHANNELS = ['Phone', 'Email', 'InPerson', 'Department'] as const satisfies readonly CallChannel[];
export const VISIT_VIEWS = ['Open', 'Past'] as const satisfies readonly VisitView[];

export const FIELD_SERVICE_ADDRESS = '/field-service';
export const NEW_CALL_ADDRESS = '/field-service/calls/new';
export const callAddress = (id: string) => `/field-service/calls/${id}`;
export const visitAddress = (id: string) => `/field-service/visits/${id}`;

/** Calls and visits are about work, so they stand under the work orders and are read again with them. */
const callRoot = (orgId: string) => [...workOrderRoot(orgId), 'calls'] as const;
const visitRoot = (orgId: string) => [...workOrderRoot(orgId), 'visits'] as const;

export interface CallFilter {
  search: string;
  site: string | null;
  source: CallSource | null;
  status: WorkOrderStatus | null;
  priority: WorkPriority | null;
  team: string | null;
  callerDepartment: string | null;
  type: string | null;
  measure: WorkMeasure | null;
  period: Period;
}

/** The list and the file ask the server the same question, so they never show different calls. */
const callQuery = ({ search, site, source, status, priority, team, callerDepartment, type, measure, period }: CallFilter) => ({
  ...(search.trim() && { search: search.trim() }),
  ...(site && { facilityId: site }),
  ...(source && { source }),
  ...(status && { status }),
  ...(priority && { priority }),
  ...(team && { teamId: team }),
  ...(callerDepartment && { callerDepartmentId: callerDepartment }),
  ...(type && { workTypeId: type }),
  ...(measure && { measure }),
  ...periodQuery(period),
});

export function useCalls(filter: CallFilter, page: number) {
  const orgId = useOrgId();
  const query = { ...callQuery(filter), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...callRoot(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/service-calls', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** Gets the calls as a file in the language of the interface and hands it to the browser. */
export function useCallExport(filter: CallFilter) {
  const orgId = useOrgId();
  const { i18n } = useTranslation();
  const question = callQuery(filter);
  const file = useMutation({
    mutationFn: async (format: ExportFormat) => {
      const query = { ...question, format, language: i18n.language };
      const call = api.GET('/api/v1/orgs/{orgId}/service-calls/export', { params: { path: { orgId }, query }, parseAs: 'blob' });
      const content = await unwrap<Blob>(call);
      const name = fileNameOf((await call).response, `service-calls.${format.toLowerCase()}`);
      saveFile(content, name);
      return name;
    },
  });
  // What was said about a file belongs to the filter that it was made with.
  const { reset } = file;
  const asked = hashKey([question]);
  useEffect(() => reset(), [asked, reset]);
  return file;
}

/** One call with its telephone number. The number stands nowhere else, so nothing keeps it after the page is left. */
export function useCall(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...callRoot(orgId), 'one', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/service-calls/{id}', { params: { path: { orgId, id } }, signal })),
    gcTime: 0,
  });
}

/** The visits for one piece of work, the latest first. */
export function useVisitsOf(workOrderId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...visitRoot(orgId), 'work', workOrderId],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/visits', { params: { path: { orgId, id: workOrderId } }, signal }))
    ),
  });
}

/** One visit. Its own person sees it also after the work was taken from their eyes. */
export function useVisit(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...visitRoot(orgId), 'one', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/visits/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

/** Who can go, the nearest and earliest first. Without a length the estimate of the work counts. */
export function useCandidates(workOrderId: string, minutes: number | null) {
  const orgId = useOrgId();
  const query = minutes === null ? {} : { minutes };
  return useQuery({
    queryKey: [...visitRoot(orgId), 'candidates', workOrderId, query],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/visit-candidates', { params: { path: { orgId, id: workOrderId }, query }, signal }))
    ),
    gcTime: 0,
  });
}

export interface DayFilter { site: string; team: string | null; department: string | null }

/** The people of a site on one day, and their visits. */
export function useFieldDay({ site, team, department }: DayFilter, search: string, on: string, page: number) {
  const orgId = useOrgId();
  const query = {
    facilityId: site, ...(team && { teamId: team }), ...(department && { departmentId: department }),
    ...(search.trim() && { search: search.trim() }), on, page, pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...visitRoot(orgId), 'day', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/field-day', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useMyVisits(view: VisitView, page: number) {
  const orgId = useOrgId();
  const query = { view, page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...visitRoot(orgId), 'mine', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/visits/mine', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}
