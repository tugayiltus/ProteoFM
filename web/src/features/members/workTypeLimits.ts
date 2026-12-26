import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';

/** `isOwn` marks the row of the signed-in person, whose limit only another administrator changes. */
export type MemberWorkTypes = components['schemas']['MemberWorkTypes'] & { isOwn?: boolean };

export const LIMITS = ['limited', 'unlimited'] as const;
interface Filter { search: string; type: string | null; limit: (typeof LIMITS)[number] | null; page: number }

const root = (orgId: string) => ['orgs', orgId, 'work-type-grants'] as const;

/** The members and the kinds of work that each of them is limited to. */
export function useWorkTypeLimits({ search, type, limit, page }: Filter) {
  const orgId = useSignedIn().organization.id;
  const query = {
    ...(search.trim() && { search: search.trim() }),
    ...(type && { workTypeId: type }),
    ...(limit && { limited: limit === 'limited' }),
    page,
    pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...root(orgId), query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-type-grants', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** A new limit is a new version of the member too, so the other lists of members are read again. */
export function useRefreshWorkTypeLimits() {
  const orgId = useSignedIn().organization.id;
  const client = useQueryClient();
  return () => Promise.all([
    client.invalidateQueries({ queryKey: root(orgId) }),
    client.invalidateQueries({ queryKey: ['orgs', orgId, 'members'] }),
  ]);
}
