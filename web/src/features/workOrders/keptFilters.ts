import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { useOrgId } from '../assets/assets';
import type { SavedWorkFilter } from './workFilter';

export type SavedFilterItem = components['schemas']['SavedFilterItem'];

const root = (orgId: string) => ['orgs', orgId, 'saved-filters'] as const;

/** The filters that the signed-in person keeps. Nobody else sees them. */
export function useSavedFilters() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: root(orgId),
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/saved-filters', { params: { path: { orgId }, query }, signal }))
    )),
  });
}

/** Keeps, changes and deletes filters. A second try after a lost connection counts once. */
export function useKeepFilter() {
  const orgId = useOrgId();
  const client = useQueryClient();
  const refresh = () => client.invalidateQueries({ queryKey: root(orgId) });
  return {
    refresh,
    create: async (name: string, filter: SavedWorkFilter) => {
      const body = { name, filter };
      await sendOnce(['saved-filter', orgId, body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/saved-filters', { params: { path: { orgId } }, body, headers }))
      ));
      await refresh();
      // A repeated answer says only that the filter is kept. The name leads to it, because nobody can give one name twice.
      return client.getQueryData<SavedFilterItem[]>(root(orgId))?.find((item) => item.name === name) ?? null;
    },
    change: async ({ id, version }: SavedFilterItem, name: string, filter: SavedWorkFilter) => {
      const body = { version, name, filter };
      try {
        await sendOnce(['saved-filter', orgId, id, body], (headers) => (
          unwrap(api.PUT('/api/v1/orgs/{orgId}/saved-filters/{id}', { params: { path: { orgId, id } }, body, headers }))
        ));
      } finally {
        // After a refusal too, because another window can have changed the filter.
        await refresh();
      }
    },
    remove: async ({ id, version }: SavedFilterItem) => {
      try {
        await unwrap(api.DELETE('/api/v1/orgs/{orgId}/saved-filters/{id}', { params: { path: { orgId, id }, query: { version } } }));
      } finally {
        await refresh();
      }
    },
  };
}
