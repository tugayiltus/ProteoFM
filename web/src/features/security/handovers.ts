import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { securityRoot, useSecuritySteps } from './desk';

type Schemas = components['schemas'];

export type HandoverItem = Schemas['HandoverItem'];
export type HandoverDetails = Schemas['HandoverDetails'];

export const HANDOVER_COLORS = { Waiting: 'warning', Accepted: 'success', Withdrawn: 'neutral' } as const satisfies Record<Schemas['HandoverState'], string>;

export const HANDOVERS_ADDRESS = '/security/handovers';
export const handoverAddress = (id: string) => `/security/handovers/${id}`;

export function useHandovers({ site, page }: { site: string | null; page: number }) {
  const orgId = useOrgId();
  const query = { ...(site && { facilityId: site }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...securityRoot(orgId), 'handovers', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/security/handovers', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useHandover(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...securityRoot(orgId), 'handover', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/security/handovers/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

export function useHandoverSteps() {
  const { orgId, refresh, step } = useSecuritySteps();
  return {
    refresh,
    offer: (body: Schemas['NewHandover']) => step(['new handover', body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/security/handovers', { params: { path: { orgId } }, headers, body }))
    )),
    /** Names every incident that the person saw. The server refuses when another one is open by then. */
    accept: (id: string, incidentIds: string[]) => step(['accept handover', id, incidentIds], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/security/handovers/{id}/accept', { params: { path: { orgId, id } }, headers, body: { incidentIds } }))
    )),
    withdraw: (id: string) => step(['withdraw handover', id], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/security/handovers/{id}/withdraw', { params: { path: { orgId, id } }, headers }))
    )),
  };
}
