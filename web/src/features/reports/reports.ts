import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import { periodQuery, type Period } from './period';

export type Dashboard = components['schemas']['Dashboard'];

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
