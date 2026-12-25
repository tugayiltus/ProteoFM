import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';

export type InvitationItem = components['schemas']['InvitationItem'];
export type InvitationStatus = components['schemas']['InvitationStatus'];

export const STATUSES = ['Pending', 'Accepted', 'Revoked', 'Expired'] as const satisfies readonly InvitationStatus[];

const root = (orgId: string) => ['orgs', orgId, 'invitations'] as const;

interface Filter { search: string; status: InvitationStatus | null; page: number }

export function useInvitations({ search, status, page }: Filter) {
  const orgId = useSignedIn().organization.id;
  const query = { ...(search.trim() && { search: search.trim() }), ...(status && { status }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/invitations', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useRefreshInvitations() {
  const orgId = useSignedIn().organization.id;
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId) });
}
