import { hashKey, useMutation, useQuery } from '@tanstack/react-query';
import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { fileNameOf } from '../../shell/fileName';
import { saveFile } from '../../shell/saveFile';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import type { WorkPriority } from '../workCatalog/workCatalog';
import type { WorkMeasure, WorkOrderStatus } from '../workOrders/workOrders';
import { periodQuery, type Period } from './period';

export type Dashboard = components['schemas']['Dashboard'];
export type ExportFormat = components['schemas']['ExportFormat'];
export type WorkOverview = components['schemas']['WorkOverview'];
export type WorkDistribution = components['schemas']['WorkDistribution'];
export type WorkShare = components['schemas']['WorkShare'];
export type WorkOrderReport = components['schemas']['WorkOrderReport'];

/** The figures count work, so they stand under the work orders and are read again with them. */
export const reportRoot = (orgId: string) => ['orgs', orgId, 'work-orders', 'reports'] as const;

/** Old figures never stand under a new period, so nothing is shown until the new ones are there. */
export function useDashboard({ site, period }: { site: string | null; period: Period }) {
  const orgId = useOrgId();
  const query = { ...(site && { facilityId: site }), ...periodQuery(period) };
  return useQuery({
    queryKey: [...reportRoot(orgId), 'dashboard', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/dashboard', { params: { path: { orgId }, query }, signal })),
  });
}

/** The daily view of the same work. Whoever sees no work has none. */
export function useWorkOverview({ site, period }: { site: string | null; period: Period }, isNeeded: boolean) {
  const orgId = useOrgId();
  const query = { ...(site && { facilityId: site }), ...periodQuery(period) };
  return useQuery({
    queryKey: [...reportRoot(orgId), 'overview', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/dashboard/overview', { params: { path: { orgId }, query }, signal })),
    enabled: isNeeded,
  });
}

export interface DistributionFilter { site: string | null; team: string | null; department: string | null; type: string | null; period: Period }

/** How the work of some days is spread over states, people and departments. One answer counts all of it, so the figures agree. */
export function useWorkDistribution({ site, team, department, type, period }: DistributionFilter, isNeeded = true) {
  const orgId = useOrgId();
  const query = {
    ...(site && { facilityId: site }), ...(team && { teamId: team }), ...(department && { departmentId: department }), ...(type && { workTypeId: type }),
    ...periodQuery(period),
  };
  return useQuery({
    queryKey: [...reportRoot(orgId), 'distribution', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/reports/work-distribution', { params: { path: { orgId }, query }, signal })),
    enabled: isNeeded,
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
  const question = reportQuery(filter);
  const query = { ...question, page, pageSize: PAGE_SIZE };
  const allPages = [...reportRoot(orgId), 'work', question];
  return useQuery({
    queryKey: [...allPages, page],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/reports/work-orders', { params: { path: { orgId }, query }, signal })),
    // Another page has the same figures. Old figures never stand under another filter.
    placeholderData: (previous, last) => (last && hashKey(last.queryKey.slice(0, -1)) === hashKey(allPages) ? previous : undefined),
  });
}

/** Gets the report as a file in the language of the interface and hands it to the browser. */
export function useExport(filter: ReportFilter) {
  const orgId = useOrgId();
  const { i18n } = useTranslation();
  const question = reportQuery(filter);
  const file = useMutation({
    mutationFn: async (format: ExportFormat) => {
      const query = { ...question, format, language: i18n.language };
      const call = api.GET('/api/v1/orgs/{orgId}/reports/work-orders/export', { params: { path: { orgId }, query }, parseAs: 'blob' });
      const file = await unwrap<Blob>(call);
      const name = fileNameOf((await call).response, `work-orders.${format.toLowerCase()}`);
      saveFile(file, name);
      return name;
    },
  });
  // What was said about a file belongs to the filter that it was made with.
  const { reset } = file;
  const asked = hashKey([question]);
  useEffect(() => reset(), [asked, reset]);
  return file;
}
