import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';

type Schemas = components['schemas'];

export type InspectionResultPage = Schemas['InspectionResultPage'];
export type InspectionSummary = Schemas['InspectionSummary'];
export type ResultLinkItem = Schemas['ResultLinkItem'];
export type CreatedResultLink = Schemas['CreatedResultLink'];
export type SharedResult = Schemas['SharedResult'];

export const LINK_COLORS = { Active: 'success', Expired: 'neutral', Revoked: 'neutral' } as const satisfies Record<Schemas['ResultLinkStatus'], string>;

export const resultAddress = (id: string) => `/inspections/${id}/result`;

export function useInspectionResult(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: ['orgs', orgId, 'inspection-results', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/inspections/{id}/result', { params: { path: { orgId, id } }, signal })),
  });
}

const linksKey = (orgId: string) => ['orgs', orgId, 'result-links'] as const;

export function useResultLinks(inspectionId: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...linksKey(orgId), inspectionId, page],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/inspections/{id}/result-links', {
      params: { path: { orgId, id: inspectionId }, query }, signal,
    })),
    placeholderData: keepPreviousData,
  });
}

/** Every use of one link, the newest first. */
export function useLinkOpenings(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...linksKey(orgId), 'openings', id, page],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/result-links/{id}/openings', { params: { path: { orgId, id }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useRefreshResultLinks() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: linksKey(orgId) });
}

/** Reads the code after the #, the part of an address that browsers never send to a server. */
export const readResultCode = (hash: string) => new URLSearchParams(hash.slice(1)).get('code') ?? undefined;

/** The result behind a link. The server writes down every reading, so it is read once and not again when the window gets the focus. */
export const useSharedResult = (code: string) => useQuery({
  queryKey: ['guest', 'result', code],
  queryFn: ({ signal }) => unwrap(api.POST('/api/v1/guest/results/open', { body: { code }, signal })),
  staleTime: Infinity,
});
