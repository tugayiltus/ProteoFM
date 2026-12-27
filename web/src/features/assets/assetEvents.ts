import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { assetRoot, useOrgId, useRefreshAssets } from './assets';

type Schemas = components['schemas'];
export type AssetEventItem = Schemas['AssetEventItem'];
export type AssetEventKind = Schemas['AssetEventKind'];
export type DepreciationScenario = Schemas['DepreciationScenario'];

/** What a person writes into the history. A move, a retirement and putting back into use have their own actions. */
export const ENTERED_EVENTS = [
  'Purchase', 'Installation', 'StartOfUse', 'Contract', 'Warranty', 'Insurance', 'Renewal',
] as const satisfies readonly AssetEventKind[];
/** An agreement with somebody outside has a last day. */
export const AGREEMENTS = ['Contract', 'Warranty', 'Insurance', 'Renewal'] as const satisfies readonly AssetEventKind[];

export const DEPRECIATION_METHODS = ['StraightLine', 'DecliningBalance'] as const satisfies readonly Schemas['DepreciationMethod'][];
export const DEPRECIATION_PERIODS = ['Year', 'Month'] as const satisfies readonly Schemas['DepreciationPeriod'][];

export interface DepreciationQuestion {
  method: Schemas['DepreciationMethod']; period: Schemas['DepreciationPeriod'];
  cost: number; residual: number; currency: string; months: number; startsOn: string;
  renewsOn?: string; renewalPrice?: number;
}

export function useAssetEvents(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...assetRoot(orgId), 'events', id, query],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{id}/events', { params: { path: { orgId, id }, query }, signal }))
    ),
    placeholderData: (previous) => previous,
  });
}

/** Sends a change that counts once, also when it is sent again after a lost connection, and reads the assets again. */
export function useSendAsset() {
  const orgId = useOrgId();
  const refresh = useRefreshAssets();
  return async (what: string, body: object, request: (headers: Record<string, string>) => Promise<unknown>) => {
    try {
      await sendOnce(['assets', orgId, what, body], request);
    } catch (error) {
      void refresh();
      throw error;
    }

    await refresh();
  };
}

/** The changes of the life of one asset. */
export function useAssetLife(id: string) {
  const orgId = useOrgId();
  const send = useSendAsset();
  const path = { orgId, id };
  return {
    addEvent: (body: Schemas['NewAssetEvent']) => send(`add event ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/assets/{id}/events', { params: { path }, headers, body }))
    )),
    putBack: (body: Schemas['AssetReturn']) => send(`put back ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/assets/{id}/reactivate', { params: { path }, headers, body }))
    )),
    /** Asks for a calculation. The server stores nothing of it. */
    calculate: (query: DepreciationQuestion) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{id}/depreciation', { params: { path, query } }))
    ),
  };
}
