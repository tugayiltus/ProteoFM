import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import { roundRoot } from './rounds';

export type ReportRow = components['schemas']['CleaningReportRow'];

export const REPORT_ADDRESS = '/reports/cleaning';

interface Filter { from: string; to: string; site: string | null }

/** The counts between two days, or nothing while the days make no period. Each step of a round changes them. */
export function useCleaningReport({ from, to, site }: Filter) {
  const orgId = useOrgId();
  const query = { from, to, ...(site && { facilityId: site }) };
  return useQuery({
    queryKey: [...roundRoot(orgId), 'report', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/reports/cleaning', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
    enabled: from <= to,
  });
}
