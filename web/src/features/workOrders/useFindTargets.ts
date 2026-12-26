import { useMemo } from 'react';
import { api, unwrap } from '../../api/client';
import { LARGEST_ANSWER } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';

/** Finds the technicians and the teams that can get work in a site. */
export function useFindTargets(site: string) {
  const orgId = useOrgId();
  return useMemo(() => {
    const queryOf = (search: string) => ({ ...(search.trim() && { search: search.trim() }), facilityId: site, pageSize: LARGEST_ANSWER });
    const entriesOf = (items: readonly { id: string; name: string }[]): Entry[] => items.map(({ id, name }) => ({ id, label: name }));
    return {
      findPeople: async (search: string) => {
        const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/assignees', { params: { path: { orgId }, query: queryOf(search) } }));
        return entriesOf(items);
      },
      findTeams: async (search: string) => {
        const query = { ...queryOf(search), active: true };
        const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/teams', { params: { path: { orgId }, query } }));
        return entriesOf(items);
      },
    };
  }, [orgId, site]);
}
