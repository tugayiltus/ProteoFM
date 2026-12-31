import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { reliabilityRoot } from './reliability';
import { RISKS_ADDRESS } from './risks';

type Schemas = components['schemas'];
export type Proposal = Schemas['IntervalProposalItem'];
export type ProposalState = Schemas['IntervalProposalState'];

export const PROPOSAL_STATES = ['Open', 'Accepted', 'Rejected'] as const satisfies readonly ProposalState[];
export const PROPOSALS_ADDRESS = `${RISKS_ADDRESS}/intervals`;
export const proposalAddress = (id: string) => `${PROPOSALS_ADDRESS}/${id}`;
export const openProposalsAddress = (planId: string) => `${PROPOSALS_ADDRESS}?plan=${planId}&state=Open`;
export const proposalsOfAssetAddress = (assetId: string) => `${PROPOSALS_ADDRESS}?asset=${assetId}`;

const root = (orgId: string) => [...reliabilityRoot(orgId), 'intervals'];

export function useProposals({ site, asset, plan, state, page }: {
  site: string | null; asset: string | null; plan: string | null; state: ProposalState | null; page: number;
}) {
  const orgId = useOrgId();
  const query = {
    ...(site && { facilityId: site }), ...(asset && { assetId: asset }), ...(plan && { planId: plan }), ...(state && { state }), page, pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...root(orgId), 'list', query],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/interval-proposals', { params: { path: { orgId }, query } })),
    placeholderData: keepPreviousData,
  });
}

export function useProposal(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/interval-proposals/{id}', { params: { path: { orgId, id } } })),
  });
}
