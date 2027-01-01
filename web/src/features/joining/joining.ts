import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';

export type JoinRequestItem = components['schemas']['JoinRequestItem'];
export type JoinLinkItem = components['schemas']['JoinLinkItem'];
export type CreatedJoinLink = components['schemas']['CreatedJoinLink'];
type JoinRequestStatus = components['schemas']['JoinRequestStatus'];

export const REQUEST_STATUSES = ['Pending', 'Approved', 'Rejected', 'Withdrawn'] as const satisfies readonly JoinRequestStatus[];

export const REQUEST_COLORS = {
  Pending: 'warning', Approved: 'success', Rejected: 'error', Withdrawn: 'neutral',
} as const satisfies Record<JoinRequestStatus, string>;
export const LINK_COLORS = {
  Active: 'success', Full: 'neutral', Expired: 'neutral', Revoked: 'neutral',
} as const satisfies Record<components['schemas']['JoinLinkStatus'], string>;
/** The roles that a link can give. */
export const LINK_ROLES = ['Requester', 'Technician'] as const;

const root = (orgId: string) => ['orgs', orgId, 'joining'] as const;

interface Filter { search: string; status: JoinRequestStatus | null; page: number }

/** Where a code leads. The server only reads, although the code travels in the body. */
export function useJoinPreview(code: string) {
  return useQuery({
    queryKey: ['join', code],
    queryFn: ({ signal }) => unwrap(api.POST('/api/v1/join/preview', { body: { code }, signal })),
    // Asking to join can use up the code. A second look would then replace the result with a refusal.
    staleTime: Infinity,
  });
}

export function useJoinRequests({ search, status, page }: Filter) {
  const orgId = useSignedIn().organization.id;
  const query = { ...(search.trim() && { search: search.trim() }), ...(status && { status }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'requests', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/join-requests', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useJoinLinks(page: number) {
  const orgId = useSignedIn().organization.id;
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'links', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/join-links', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** Whether the links send no messages now, because the organization is new and has used up what it may send. */
export function useJoinMailLimit() {
  const orgId = useSignedIn().organization.id;
  return useQuery({
    queryKey: [...root(orgId), 'mail-limit'],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/join-links/mail-limit', { params: { path: { orgId } } })),
  });
}

export function useRefreshJoining() {
  const orgId = useSignedIn().organization.id;
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId) });
}
