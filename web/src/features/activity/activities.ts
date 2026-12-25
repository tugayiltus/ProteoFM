import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { periodQuery, type Period } from '../reports/period';

interface Filter { site: string | null; person: string | null; period: Period; page: number }

/** What people did with the work orders and assets that this person can see, the newest first. */
export function useActivities({ site, person, period, page }: Filter) {
  const orgId = useOrgId();
  const query = { ...(site && { facilityId: site }), ...(person && { actorId: person }), ...periodQuery(period), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: ['orgs', orgId, 'activities', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/activities', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}
