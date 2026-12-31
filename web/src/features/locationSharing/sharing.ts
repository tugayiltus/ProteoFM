import { keepPreviousData, queryOptions, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';

type Schemas = components['schemas'];
export type SharingPolicy = Schemas['SharingPolicyItem'];
export type SharingTerms = Schemas['SharingTerms'];
export type SharingState = Schemas['SharingState'];
export type OwnSharing = Schemas['OwnSharing'];
export type SharingSessionRow = Schemas['SharingSessionItem'];
export type SharingPoint = Schemas['SharingPointItem'];
export type SharingLook = Schemas['SharingLookItem'];

export const AUDIENCES = ['Site', 'Organization'] as const satisfies readonly Schemas['SharingAudience'][];

export const sharingPolicyKey = (orgId: string) => ['orgs', orgId, 'location-sharing-policy'] as const;
export const ownSharingKey = (orgId: string) => ['orgs', orgId, 'location-sharing'] as const;

/** The own session, the rules that count and the shifts that run now. It never carries a position. */
export const ownSharingQuery = (orgId: string) => queryOptions({
  queryKey: [...ownSharingKey(orgId), 'state'],
  queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/profile/location-sharing', { params: { path: { orgId } }, signal })),
});

export function useOwnSessions(page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...ownSharingKey(orgId), 'sessions', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/profile/location-sharing/sessions', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useOwnLooks(page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...ownSharingKey(orgId), 'looks', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/profile/location-sharing/looks', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** The positions are gone from the memory of the browser as soon as the person closes them. */
export function useOwnTrack(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...ownSharingKey(orgId), 'track', id, query],
    queryFn: ({ signal }) => unwrap(api.GET(
      '/api/v1/orgs/{orgId}/profile/location-sharing/sessions/{id}/points', { params: { path: { orgId, id }, query }, signal },
    )),
    placeholderData: keepPreviousData,
    gcTime: 0,
  });
}
