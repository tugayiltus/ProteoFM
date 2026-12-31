import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { measurementAddress } from '../measurements/measurements';
import { meterAddress } from '../meters/meters';

type Schemas = components['schemas'];

export type ChannelItem = Schemas['ChannelItem'];
export type ChannelDetails = Schemas['ChannelDetails'];
export type ChannelChange = Schemas['ChannelChange'];
export type NewChannel = Schemas['NewChannel'];
export type QuantityUnits = Schemas['QuantityUnits'];

export const SOURCES = ['Machine', 'Gateway', 'Manual'] as const satisfies readonly Schemas['ChannelSource'][];

export const CHANNELS_ADDRESS = '/channels';
export const NEW_CHANNEL_ADDRESS = `${CHANNELS_ADDRESS}/new`;
export const channelAddress = (id: string) => `${CHANNELS_ADDRESS}/${id}`;
export const editChannelAddress = (id: string) => `${channelAddress(id)}/edit`;

/** The page of the meter of a channel. A measurement has pages of its own. */
export const addressOfMeter = ({ id, isMeasurement }: Schemas['ChannelMeter']) => (isMeasurement ? measurementAddress(id) : meterAddress(id));

const root = (orgId: string) => ['orgs', orgId, 'channels'] as const;

export function useRefreshChannels() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId) });
}

export function useChannels({ site, page }: { site: string | null; page: number }) {
  const orgId = useOrgId();
  const query = { ...(site && { facilityId: site }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/channels', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

/** What can be measured, each with the signs of its units. */
export function useQuantityUnits() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'units'],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/channels/units', { params: { path: { orgId } }, signal })),
  });
}

export function useChannel(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'channel', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/channels/{id}', { params: { path: { orgId, id } } })),
  });
}

/** The changes of one channel. Each one counts once, also when it is sent again after a lost connection. */
export function useChannelChanges(id: string) {
  const orgId = useOrgId();
  const refresh = useRefreshChannels();
  const path = { orgId, id };
  const send = async (what: string, body: object, request: (headers: Record<string, string>) => Promise<unknown>) => {
    await sendOnce(['channel', orgId, id, what, body], request);
    await refresh();
  };
  return {
    change: (body: ChannelChange) => send('change', body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/channels/{id}', { params: { path }, headers, body }))
    )),
    refresh,
  };
}
