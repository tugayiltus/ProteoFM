import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useOrgId } from '../assets/assets';
import { addDays, firstOfWeek } from '../maintenance/days';
import { todayIn } from '../maintenance/maintenance';
import { possibleDay } from '../reports/period';
import { securityRoot } from './desk';

export type PatrolRow = components['schemas']['PatrolReportRow'];
export type IncidentRow = components['schemas']['IncidentReportRow'];

export const PATROL_REPORT_ADDRESS = '/reports/patrols';
export const INCIDENT_REPORT_ADDRESS = '/reports/incidents';

/** Without a choice a report shows this week and the seven before it. Like in the other reports, weeks begin on Monday. */
const DAYS_BACK = 49;

export type ReportPeriod = ReturnType<typeof useReportPeriod>;

/** The days and the site of a report, as they stand in the address. */
export function useReportPeriod() {
  const account = useSignedIn();
  const address = useAddressFilter();
  const [today] = useState(() => todayIn(account.organization.timeZone));
  const to = possibleDay(address.text('to')) ?? today;
  const from = possibleDay(address.text('from')) ?? addDays(firstOfWeek(to, 'Monday'), -DAYS_BACK);
  // Both days stay as they were chosen, so that the person sees which one to correct.
  return { address, from, to, site: address.id('site'), isReversed: from > to };
}

const queryOf = ({ from, to, site }: ReportPeriod) => ({ from, to, ...(site && { facilityId: site }) });

export function usePatrolReport(period: ReportPeriod) {
  const orgId = useOrgId();
  const query = queryOf(period);
  return useQuery({
    queryKey: [...securityRoot(orgId), 'patrol report', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/reports/patrols', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
    enabled: !period.isReversed,
  });
}

export function useIncidentReport(period: ReportPeriod) {
  const orgId = useOrgId();
  const query = queryOf(period);
  return useQuery({
    queryKey: [...securityRoot(orgId), 'incident report', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/reports/incidents', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
    enabled: !period.isReversed,
  });
}
