import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { assetAddress, useOrgId } from '../assets/assets';
import { reliabilityRoot } from './reliability';

type Schemas = components['schemas'];
export type ProductionRecord = Schemas['ProductionRecordItem'];

export const productionAddress = (assetId: string) => `${assetAddress(assetId)}/production`;

export function useProductionRecords(assetId: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...reliabilityRoot(orgId), 'production', assetId, page],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{assetId}/production-records', { params: { path: { orgId, assetId }, query } })),
    placeholderData: keepPreviousData,
  });
}

/** The effectiveness of an asset. Without days the server takes the last thirty. */
export function useEffectiveness(assetId: string, { from, to }: { from: string | null; to: string | null }) {
  const orgId = useOrgId();
  const query = { ...(from && { from }), ...(to && { to }) };
  return useQuery({
    queryKey: [...reliabilityRoot(orgId), 'effectiveness', assetId, query],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{assetId}/effectiveness', { params: { path: { orgId, assetId }, query } })),
    placeholderData: keepPreviousData,
  });
}
