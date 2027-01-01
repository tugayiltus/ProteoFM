import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { assetAddress, useOrgId } from '../assets/assets';
import { periodQuery, type Period } from '../reports/period';
import { reliabilityRoot } from './reliability';

type Schemas = components['schemas'];
export type HealthBasis = Schemas['HealthBasis'];
export type AssetHealthState = Schemas['AssetHealthState'];
export type RiskReviewResult = Schemas['RiskReviewResult'];

export const healthAddress = (assetId: string) => `${assetAddress(assetId)}/health`;

export function useAssetHealth(assetId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...reliabilityRoot(orgId), 'health', assetId],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{assetId}/health', { params: { path: { orgId, assetId } } })),
  });
}

/** What the method would have said in the past, against what really happened. */
export function useRiskReview(assetId: string, days: Period) {
  const orgId = useOrgId();
  const query = periodQuery(days);
  return useQuery({
    queryKey: [...reliabilityRoot(orgId), 'riskReview', assetId, query],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{assetId}/risk-review', { params: { path: { orgId, assetId }, query } })),
  });
}
