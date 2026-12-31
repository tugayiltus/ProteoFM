import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { channelRoot } from '../channels/channelRoot';
import { workOrderRoot } from '../workOrders/workOrders';

type Schemas = components['schemas'];

export type MeasurementItem = Schemas['MeasurementItem'];
export type MeasurementDetails = Schemas['MeasurementDetails'];
export type MeasurementTerms = Schemas['MeasurementTerms'];
export type MeasurementReading = Schemas['MeasurementReadingItem'];
export type MeasurementLimit = Schemas['MeasurementLimitItem'];
export type MeasurementAlarm = Schemas['MeasurementAlarmItem'];
export type MeasurementPoint = Schemas['MeasurementPoint'];
export type MeasurementSeries = Schemas['MeasurementSeries'];
type Operator = Schemas['LimitOperator'];

export const LIMIT_OPERATORS = ['Above', 'AtOrAbove', 'Below', 'AtOrBelow', 'Outside'] as const satisfies readonly Operator[];
/** Which of the two limits a comparison uses. */
export const usesLower = (operator: Operator) => operator === 'Below' || operator === 'AtOrBelow' || operator === 'Outside';
export const usesUpper = (operator: Operator) => operator === 'Above' || operator === 'AtOrAbove' || operator === 'Outside';

export const MEASUREMENTS_ADDRESS = '/measurements';
export const measurementAddress = (id: string) => `${MEASUREMENTS_ADDRESS}/${id}`;
export const editMeasurementAddress = (id: string) => `${measurementAddress(id)}/edit`;

/** Where something is measured: at an asset, or at a building, floor or area. */
export type MeasuredPlace = { asset: string } | { location: string };
export const newMeasurementAddress = (place?: MeasuredPlace) => (
  `${MEASUREMENTS_ADDRESS}/new${place ? `?${new URLSearchParams({ ...place })}` : ''}`
);

const root = (orgId: string) => ['orgs', orgId, 'measurements'] as const;

/** Reads everything again that a reading can reach: also its course and the work that it makes or ends. */
export function useRefreshMeasurements() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => Promise.all([root(orgId), channelRoot(orgId), workOrderRoot(orgId)].map((queryKey) => client.invalidateQueries({ queryKey })));
}

export interface MeasurementFilter {
  search?: string;
  site?: string | null;
  team?: string | null;
  kind?: string | null;
  asset?: string | null;
  location?: string | null;
  isOverdue?: boolean;
  hasAlarm?: boolean;
  /** Instants. The end does not belong to the time. */
  readFrom?: string | null;
  readTo?: string | null;
  page: number;
}

export function useMeasurements({
  search = '', site, team, kind, asset, location, isOverdue, hasAlarm, readFrom, readTo, page,
}: MeasurementFilter) {
  const orgId = useOrgId();
  const query = {
    ...(search.trim() && { search: search.trim() }),
    ...(site && { facilityId: site }),
    ...(team && { teamId: team }),
    ...(kind && { kind }),
    ...(asset && { assetId: asset }),
    ...(location && { locationId: location }),
    ...(isOverdue && { overdue: true }),
    ...(hasAlarm && { alarm: true }),
    ...(readFrom && { readFrom }),
    ...(readTo && { readTo }),
    page,
    pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...root(orgId), 'list', query],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/measurements', { params: { path: { orgId }, query }, signal }))
    ),
    placeholderData: (previous) => previous,
  });
}

/** What is measured in the sites that the person sees, for the filter. */
export function useMeasurementKinds() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'kinds'],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/measurements/kinds', { params: { path: { orgId } }, signal })),
  });
}

export function useMeasurement(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'measurement', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/measurements/{id}', { params: { path: { orgId, id } } })),
  });
}

/** One page of the readings, the newest first. */
export function useMeasurementReadings(id: string, page: number, isWaiting: boolean) {
  const orgId = useOrgId();
  const query = { ...(isWaiting && { waiting: true }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'readings', id, query],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/measurements/{id}/readings', { params: { path: { orgId, id }, query }, signal }))
    ),
    placeholderData: (previous) => previous,
  });
}

/** One page of the versions of the limits, the newest first. */
export function useMeasurementLimits(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'limits', id, query],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/measurements/{id}/limits', { params: { path: { orgId, id }, query }, signal }))
    ),
    placeholderData: (previous) => previous,
  });
}

/** One page of the alarms, the newest first. */
export function useMeasurementAlarms(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'alarms', id, query],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/measurements/{id}/alarms', { params: { path: { orgId, id }, query }, signal }))
    ),
    placeholderData: (previous) => previous,
  });
}

/** The values between two instants. Without them the server takes the last 90 days. */
export function useMeasurementSeries(id: string, from: string | null, to: string | null) {
  const orgId = useOrgId();
  const query = { ...(from && { from }), ...(to && { to }) };
  return useQuery({
    queryKey: [...root(orgId), 'series', id, query],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/measurements/{id}/series', { params: { path: { orgId, id }, query }, signal }))
    ),
    placeholderData: (previous) => previous,
  });
}

/** The changes of one measurement. Each one counts once, also when it is sent again after a lost connection. */
export function useMeasurementChanges(id: string) {
  const orgId = useOrgId();
  const refresh = useRefreshMeasurements();
  const path = { orgId, id };
  const send = async (what: string, body: object, request: (headers: Record<string, string>) => Promise<unknown>) => {
    await sendOnce(['measurement', orgId, id, what, body], request);
    await refresh();
  };
  return {
    change: (body: Schemas['MeasurementChange']) => send('change', body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/measurements/{id}', { params: { path }, headers, body }))
    )),
    record: (body: Schemas['NewMeasurementReading']) => send('record', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/measurements/{id}/readings', { params: { path }, headers, body }))
    )),
    review: (readingId: string, body: Schemas['MeasurementDecision']) => send(`review ${readingId}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/measurements/{id}/readings/{readingId}/review', {
        params: { path: { ...path, readingId } }, headers, body,
      }))
    )),
    addLimit: (body: Schemas['NewMeasurementLimit']) => send('limit', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/measurements/{id}/limits', { params: { path }, headers, body }))
    )),
    refresh,
  };
}
