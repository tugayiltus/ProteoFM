import type { components } from '../../api/schema';

type Schemas = components['schemas'];
export type SharingPolicy = Schemas['SharingPolicyItem'];
export type SharingTerms = Schemas['SharingTerms'];

export const AUDIENCES = ['Site', 'Organization'] as const satisfies readonly Schemas['SharingAudience'][];

export const sharingPolicyKey = (orgId: string) => ['orgs', orgId, 'location-sharing-policy'] as const;
