import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';

export type InvitationItem = components['schemas']['InvitationItem'];
export type InvitationStatus = components['schemas']['InvitationStatus'];

export const STATUSES = ['Pending', 'Accepted', 'Revoked', 'Expired'] as const satisfies readonly InvitationStatus[];

export const STATUS_COLORS = {
  Pending: 'info', Accepted: 'success', Revoked: 'neutral', Expired: 'neutral',
} as const satisfies Record<InvitationStatus, string>;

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

/** What an invitation is known by. One by phone has no address until the person names it. */
export const receiverOf = ({ email, phone }: Pick<InvitationItem, 'email' | 'phone'>) => phone ?? email;

/** Whether the form offers text messages. While that is not known, the invitation by email works as always. */
export function useInvitationByPhone() {
  const orgId = useSignedIn().organization.id;
  const { data } = useQuery({
    queryKey: [...root(orgId), 'options'],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/invitations/options', { params: { path: { orgId } }, signal })),
  });
  return data?.byPhone ?? false;
}

export function useRefreshInvitations() {
  const orgId = useSignedIn().organization.id;
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId) });
}
