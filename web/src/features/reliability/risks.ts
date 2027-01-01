import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { reliabilityRoot } from './reliability';

type Schemas = components['schemas'];
export type Risk = Schemas['RiskItem'];
export type RiskFactor = Schemas['RiskFactor'];
export type RiskKind = Schemas['RiskKind'];
export type RiskReason = Schemas['RiskReason'];
export type RiskConfidence = Schemas['RiskConfidence'];

export const RISK_KINDS = ['ChannelAnomaly', 'FailureTrend'] as const satisfies readonly RiskKind[];
/** From nothing to say up to the most that a comparison can rest on. The words are all that a person sees: there is no number behind them. */
export const CONFIDENCES = ['Insufficient', 'Low', 'Medium', 'High'] as const satisfies readonly RiskConfidence[];
export const RISK_STATES = ['open', 'ended'] as const;
export type RiskState = (typeof RISK_STATES)[number];

export const RISKS_ADDRESS = '/reliability';
export const riskAddress = (id: string) => `${RISKS_ADDRESS}/risks/${id}`;

export function useRisks({ site, asset, kind, confidence, state, page }: {
  site: string | null; asset: string | null; kind: RiskKind | null; confidence: RiskConfidence | null; state: RiskState | null; page: number;
}) {
  const orgId = useOrgId();
  const query = {
    ...(site && { facilityId: site }),
    ...(asset && { assetId: asset }),
    ...(kind && { kind }),
    ...(confidence && { confidence }),
    ...(state && { isOpen: state === 'open' }),
    page,
    pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...reliabilityRoot(orgId), 'risks', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/risks', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useRisk(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...reliabilityRoot(orgId), 'risk', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/risks/{id}', { params: { path: { orgId, id } }, signal })),
  });
}
