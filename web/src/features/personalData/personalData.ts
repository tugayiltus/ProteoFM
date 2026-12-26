import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';

export type OwnDataRequest = components['schemas']['OwnPersonalDataRequest'];
export type DataRequest = components['schemas']['PersonalDataRequestItem'];
export type DataFieldState = OwnDataRequest['fields'][number];
type Status = components['schemas']['PersonalDataRequestStatus'];

export const DATA_STATUSES = ['Open', 'Approved', 'Rejected'] as const satisfies readonly Status[];
/** The longest text that the server takes. */
export const MAX_TEXT = 1000;

const ownKey = ['profile', 'data-requests'] as const;
const root = (orgId: string) => ['orgs', orgId, 'personal-data-requests'] as const;

/** The requests of this person, with what became of them. */
export function useOwnDataRequests(page: number) {
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...ownKey, query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/profile/data-requests', { params: { query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useRefreshOwnDataRequests() {
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: ownKey });
}

/** The requests that the organization has to decide or has decided. */
export function useDataRequests({ status, page }: { status: Status | null; page: number }) {
  const orgId = useSignedIn().organization.id;
  const query = { ...(status && { status }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/personal-data-requests', {
      params: { path: { orgId }, query }, signal,
    })),
    placeholderData: keepPreviousData,
  });
}

export function useRefreshDataRequests() {
  const orgId = useSignedIn().organization.id;
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId) });
}
