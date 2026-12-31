import { useQuery } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { assetAddress, useOrgId } from '../assets/assets';
import { channelRoot } from '../channels/channelRoot';
import { reliabilityRoot } from './reliability';

type Schemas = components['schemas'];
export type Pilot = Schemas['ConditionPilotItem'];
export type PilotResult = Schemas['PilotResult'];
export type PilotScore = Schemas['PilotScore'];

export const pilotsAddress = (assetId: string) => `${assetAddress(assetId)}/condition-pilots`;
export const newPilotAddress = (assetId: string) => `${pilotsAddress(assetId)}/new`;
export const pilotAddress = (assetId: string, id: string) => `${pilotsAddress(assetId)}/${id}`;

const root = (orgId: string, assetId: string) => [...reliabilityRoot(orgId), 'condition-pilots', assetId];

export function usePilots(assetId: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId, assetId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{assetId}/condition-pilots', {
      params: { path: { orgId, assetId }, query }, signal,
    })),
    placeholderData: (previous) => previous,
  });
}

export function usePilot(assetId: string, id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId, assetId), id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{assetId}/condition-pilots/{id}', { params: { path: { orgId, assetId, id } } })),
  });
}

/**
 * The channels of an asset that have the values of a sensor. One that is out of use has them from the time before, so it stays in the list.
 * A counter only grows and readings by hand come too seldom, so the server takes neither.
 */
export function useSensors(assetId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...channelRoot(orgId), 'list', 'sensors', assetId],
    queryFn: async () => {
      const channels = await readAll((page) => unwrap(api.GET('/api/v1/orgs/{orgId}/channels', {
        params: { path: { orgId }, query: { ...page, assetId } },
      })));
      return channels.filter(({ source, meter }) => source !== 'Manual' && meter.kind !== 'Counter');
    },
  });
}
