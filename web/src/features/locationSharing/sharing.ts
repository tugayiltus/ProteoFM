import { queryOptions } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';

type Schemas = components['schemas'];
export type SharingPolicy = Schemas['SharingPolicyItem'];
export type SharingTerms = Schemas['SharingTerms'];
export type SharingState = Schemas['SharingState'];
export type OwnSharing = Schemas['OwnSharing'];

export const AUDIENCES = ['Site', 'Organization'] as const satisfies readonly Schemas['SharingAudience'][];

export const sharingPolicyKey = (orgId: string) => ['orgs', orgId, 'location-sharing-policy'] as const;
export const ownSharingKey = (orgId: string) => ['orgs', orgId, 'location-sharing'] as const;

/** The own session, the rules that count and the shifts that run now. It never carries a position. */
export const ownSharingQuery = (orgId: string) => queryOptions({
  queryKey: [...ownSharingKey(orgId), 'state'],
  queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/profile/location-sharing', { params: { path: { orgId } }, signal })),
});
