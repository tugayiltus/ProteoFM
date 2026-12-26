import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { pauseWhileChecked } from '../files/files';

export type PortalRequest = components['schemas']['PortalRequest'];
export type PortalRequestItem = components['schemas']['PortalRequestItem'];
export type PortalStatus = components['schemas']['PortalStatus'];
export type RequestAsset = components['schemas']['RequestAsset'];
export type RequestLocation = components['schemas']['RequestLocation'];

export const REQUESTS_ADDRESS = '/portal/requests';
export const requestAddress = (id: string) => `${REQUESTS_ADDRESS}/${id}`;
/** A new request about a place. */
export const newRequestAtAddress = (locationId: string) => `${REQUESTS_ADDRESS}/new?location=${locationId}`;
export const newRequestAddress = (assetId?: string) => `${REQUESTS_ADDRESS}/new${assetId ? `?asset=${assetId}` : ''}`;

export const STATUS_COLORS = {
  Waiting: 'warning', Accepted: 'info', InProgress: 'info', Done: 'success', Rejected: 'error', Cancelled: 'neutral',
} as const satisfies Record<PortalStatus, string>;

const requestRoot = (orgId: string) => ['orgs', orgId, 'requests'] as const;

/** One page of what the signed-in person asked for. */
export function useMyRequests(page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...requestRoot(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/requests/mine', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useMyRequest(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...requestRoot(orgId), 'one', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/requests/mine/{id}', { params: { path: { orgId, id } } })),
    refetchInterval: ({ state }) => pauseWhileChecked(state.data?.files.map(({ scanState }) => scanState)),
  });
}

/** The asset of a scanned label. Without an id nothing is read. */
export function useRequestAsset(id: string | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...requestRoot(orgId), 'asset', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/requests/assets/{id}', { params: { path: { orgId, id: id ?? '' } } })),
    enabled: id !== null,
  });
}

/** The place of a scanned label. Nothing is found when it takes no new requests. Without an id nothing is read. */
export function useRequestLocation(id: string | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...requestRoot(orgId), 'location', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/requests/locations/{id}', { params: { path: { orgId, id: id ?? '' } } })),
    enabled: id !== null,
  });
}

export function useRefreshRequests() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: requestRoot(orgId) });
}
