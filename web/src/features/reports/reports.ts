import { keepPreviousData, useMutation, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { saveFile } from '../../shell/saveFile';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import type { WorkPriority } from '../workCatalog/workCatalog';
import type { WorkMeasure, WorkOrderStatus } from '../workOrders/workOrders';
import { periodQuery, type Period } from './period';

export type Dashboard = components['schemas']['Dashboard'];
export type ExportFormat = components['schemas']['ExportFormat'];
export type WorkOrderReport = components['schemas']['WorkOrderReport'];

/** The figures count work, so they stand under the work orders and are read again with them. */
const reportRoot = (orgId: string) => ['orgs', orgId, 'work-orders', 'reports'] as const;

/** Old figures never stand under a new period, so nothing is shown until the new ones are there. */
export function useDashboard({ site, period }: { site: string | null; period: Period }) {
  const orgId = useOrgId();
  const query = { ...(site && { facilityId: site }), ...periodQuery(period) };
  return useQuery({
    queryKey: [...reportRoot(orgId), 'dashboard', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/dashboard', { params: { path: { orgId }, query }, signal })),
  });
}

export interface ReportFilter {
  site: string | null;
  team: string | null;
  person: string | null;
  type: string | null;
  status: WorkOrderStatus | null;
  priority: WorkPriority | null;
  measure: WorkMeasure | null;
  period: Period;
}

/** The page and the file ask the server the same question, so they never tell different numbers. */
const reportQuery = ({ site, team, person, type, status, priority, measure, period }: ReportFilter) => ({
  ...(site && { facilityId: site }),
  ...(team && { teamId: team }),
  ...(person && { assigneeId: person }),
  ...(type && { workTypeId: type }),
  ...(status && { status }),
  ...(priority && { priority }),
  ...(measure && { measure }),
  ...periodQuery(period),
});

export function useReport(filter: ReportFilter, page: number) {
  const orgId = useOrgId();
  const query = { ...reportQuery(filter), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...reportRoot(orgId), 'work', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/reports/work-orders', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** Reads the name that the server gives a file. */
const nameOf = (response: Response | undefined, fallback: string) =>
  /filename="?([^";]+)/.exec(response?.headers.get('Content-Disposition') ?? '')?.[1] ?? fallback;

/** Gets the report as a file in the language of the interface and hands it to the browser. */
export function useExport(filter: ReportFilter) {
  const orgId = useOrgId();
  const { i18n } = useTranslation();
  return useMutation({
    mutationFn: async (format: ExportFormat) => {
      const query = { ...reportQuery(filter), format, language: i18n.language };
      const call = api.GET('/api/v1/orgs/{orgId}/reports/work-orders/export', { params: { path: { orgId }, query }, parseAs: 'blob' });
      const file = await unwrap<Blob>(call);
      const name = nameOf((await call).response, `work-orders.${format.toLowerCase()}`);
      saveFile(file, name);
      return name;
    },
  });
}
