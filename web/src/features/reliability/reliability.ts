import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE, type StateFilter } from '../../shell/useAddressFilter';
import { assetAddress, useOrgId } from '../assets/assets';
import { periodQuery, type Period } from '../reports/period';

export type DowntimeItem = components['schemas']['DowntimeItem'];
export type DowntimeValues = components['schemas']['DowntimeValues'];
export type AssetReliability = components['schemas']['AssetReliability'];
export type CriticalAssetReliability = components['schemas']['CriticalAssetReliability'];
export type FailureModeItem = components['schemas']['FailureModeItem'];

export const downtimeAddress = (assetId: string) => `${assetAddress(assetId)}/downtime`;
export const CRITICAL_RELIABILITY_ADDRESS = '/reports/critical-assets';

export const reliabilityRoot = (orgId: string) => ['orgs', orgId, 'reliability'] as const;
const failureModes = (orgId: string) => ['orgs', orgId, 'failure-modes'] as const;

export function useDowntimes(assetId: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...reliabilityRoot(orgId), 'downtimes', assetId, page],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{assetId}/downtimes', {
      params: { path: { orgId, assetId }, query }, signal,
    })),
    placeholderData: keepPreviousData,
  });
}

/** One downtime with the values that it had before each correction. */
export function useDowntime({ id, assetId }: DowntimeItem) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...reliabilityRoot(orgId), 'downtime', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{assetId}/downtimes/{id}', {
      params: { path: { orgId, assetId, id } }, signal,
    })),
  });
}

export function useAssetReliability(assetId: string, period: Period) {
  const orgId = useOrgId();
  const query = periodQuery(period);
  return useQuery({
    queryKey: [...reliabilityRoot(orgId), 'asset', assetId, query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{assetId}/reliability', {
      params: { path: { orgId, assetId }, query }, signal,
    })),
    placeholderData: keepPreviousData,
  });
}

export function useCriticalReliability({ site, period, page }: { site: string | null; period: Period; page: number }) {
  const orgId = useOrgId();
  const query = { ...(site && { facilityId: site }), ...periodQuery(period), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...reliabilityRoot(orgId), 'critical', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/reports/critical-assets', {
      params: { path: { orgId }, query }, signal,
    })),
    placeholderData: keepPreviousData,
  });
}

/** Sends a change once and reads the downtimes and the figures again. After a failure too, because the change can have arrived. */
export function useSendReliability() {
  const orgId = useOrgId();
  const client = useQueryClient();
  const refresh = () => client.invalidateQueries({ queryKey: reliabilityRoot(orgId) });
  return {
    refresh,
    send: async (...[content, request]: Parameters<typeof sendOnce>) => {
      try {
        await sendOnce(content, request);
      } catch (error) {
        void refresh();
        throw error;
      }

      await refresh();
    },
  };
}

export function useFailureModes({ search, state, page }: { search: string; state: StateFilter; page: number }) {
  const orgId = useOrgId();
  const query = { ...(search.trim() && { search: search.trim() }), ...(state && { active: state === 'active' }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...failureModes(orgId), query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/failure-modes', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** Every failure mode that a downtime can get. */
export function useActiveFailureModes() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...failureModes(orgId), 'active'],
    queryFn: ({ signal }) => readAll((page) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/failure-modes', { params: { path: { orgId }, query: { active: true, ...page } }, signal }))
    )),
  });
}

export function useRefreshFailureModes() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: failureModes(orgId) });
}
