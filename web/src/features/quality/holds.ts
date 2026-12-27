import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';

type Schemas = components['schemas'];

export type QualityHoldItem = Schemas['QualityHoldItem'];
export type QualityHoldDetails = Schemas['QualityHoldDetails'];
export type QualityHoldState = Schemas['QualityHoldState'];
export type HoldRule = Schemas['HoldRuleItem'];

export const HOLD_STATES = ['Open', 'Released', 'Rejected'] as const satisfies readonly QualityHoldState[];
export const HOLD_COLORS = { Open: 'warning', Released: 'success', Rejected: 'error' } as const satisfies Record<QualityHoldState, string>;

export const HOLDS_ADDRESS = '/quality-holds';
export const holdAddress = (id: string) => `/quality-holds/${id}`;
export const holdRuleAddress = (procedureId: string) => `/procedures/${procedureId}/hold-rule`;

const root = (orgId: string) => ['orgs', orgId, 'quality-holds'] as const;

export function useHolds({ state, site, page }: { state: QualityHoldState; site: string | null; page: number }) {
  const orgId = useOrgId();
  const query = { state, ...(site && { facilityId: site }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/quality-holds', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useHold(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'one', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/quality-holds/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

export function useRefreshHolds() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId) });
}

/** Sends a change once and reads the holds again. After a failure too, because the change can have arrived. */
export function useSendHold() {
  const refresh = useRefreshHolds();
  return async (...[content, send]: Parameters<typeof sendOnce>) => {
    try {
      await sendOnce(content, send);
    } catch (error) {
      void refresh();
      throw error;
    }

    await refresh();
  };
}

export const holdRuleKey = (orgId: string, procedureId: string) => ['orgs', orgId, 'hold-rule', procedureId] as const;

export function useHoldRule(procedureId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: holdRuleKey(orgId, procedureId),
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/procedures/{id}/hold-rule', { params: { path: { orgId, id: procedureId } }, signal })),
  });
}
