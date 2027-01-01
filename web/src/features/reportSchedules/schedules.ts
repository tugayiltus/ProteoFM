import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import type { ReportFormat } from '../reportCatalogue/result';

type Schemas = components['schemas'];
export type ReportFrequency = Schemas['ReportFrequency'];
export type ReportRunItem = Schemas['ReportRunItem'];
export type ReportRunState = Schemas['ReportRunState'];
export type ReportScheduleItem = Schemas['ReportScheduleItem'];
export type ReportSchedulePlan = Schemas['ReportSchedulePlan'];

export const SCHEDULES_ADDRESS = '/reports/schedules';
export const DELIVERIES_TAB = 'deliveries';
export const DELIVERIES_ADDRESS = `${SCHEDULES_ADDRESS}?tab=${DELIVERIES_TAB}`;
/** The mail of a delivery leads here. */
export const runAddress = (id: string) => `/reports/runs/${id}`;
export const REPORT_FREQUENCIES = ['Daily', 'Weekly', 'Monthly'] as const satisfies readonly ReportFrequency[];
/** Names of file formats. They are the same in every language. */
export const FORMAT_NAMES: Readonly<Record<ReportFormat, string>> = { Csv: 'CSV', Xlsx: 'Excel', Pdf: 'PDF' };
/** Every month has these days. */
export const LAST_DAY_OF_MONTH = 28;
export const MOST_RECIPIENTS = 20;
/** The server writes this word when it knows no address of the recipient. Any other word is the technical name of a failure. */
export const NO_ADDRESS = 'NoAddress';

const REPEATABLE: readonly ReportRunState[] = ['Failed', 'Refused'];
const ENDED: readonly ReportRunState[] = ['Refused', 'Cancelled'];

/** What the person who planned a delivery can do with it. */
export const canRetry = ({ isOwn, state }: ReportRunItem) => isOwn && REPEATABLE.includes(state);
export const canCancel = ({ isOwn, state }: ReportRunItem) => isOwn && !ENDED.includes(state);

const scheduleRoot = (orgId: string) => ['orgs', orgId, 'report-schedules'] as const;

export function useRefreshSchedules() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: scheduleRoot(orgId) });
}

/** Sends a change so that it counts once, and reads the plans and the deliveries again. */
export function useSendSchedule() {
  const refresh = useRefreshSchedules();
  return async (content: readonly unknown[], send: (headers: Record<string, string>) => Promise<unknown>) => {
    await sendOnce(content, send);
    await refresh();
  };
}

export function useSchedules(page: number) {
  const orgId = useOrgId();
  const { i18n } = useTranslation();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...scheduleRoot(orgId), 'list', i18n.language, query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/report-schedules', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

export const readSchedule = (orgId: string, id: string) => (
  unwrap(api.GET('/api/v1/orgs/{orgId}/report-schedules/{id}', { params: { path: { orgId, id } } }))
);

/** Everybody who can open this report at the chosen site, or at one of the sites of the person without a choice. */
export function useRecipients(reportId: string, facilityId: string) {
  const orgId = useOrgId();
  const query = { reportId, ...(facilityId && { facilityId }) };
  return useQuery({
    queryKey: [...scheduleRoot(orgId), 'recipients', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/report-schedules/recipients', { params: { path: { orgId }, query }, signal })),
    enabled: reportId !== '',
  });
}

/** The deliveries that the person planned or gets, the newest first. */
export function useRuns(scheduleId: string | null, page: number) {
  const orgId = useOrgId();
  const { i18n } = useTranslation();
  const query = { ...(scheduleId && { scheduleId }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...scheduleRoot(orgId), 'runs', i18n.language, query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/report-runs', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}
