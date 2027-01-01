import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { sampleName } from '../../shell/samples';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { measurementAddress } from '../measurements/measurements';
import { meterAddress } from '../meters/meters';
import { channelRoot } from './channelRoot';

type Schemas = components['schemas'];

export type ChannelItem = Schemas['ChannelItem'];
export type ChannelDetails = Schemas['ChannelDetails'];
export type ChannelChange = Schemas['ChannelChange'];
export type NewChannel = Schemas['NewChannel'];
export type QuantityUnits = Schemas['QuantityUnits'];
export type ChannelSample = Schemas['ChannelSample'];
export type NewSample = Schemas['NewSample'];
export type SampleResult = Schemas['SampleResult'];
export type ConnectionEvent = Schemas['ConnectionEvent'];
export type SensorPlacement = Schemas['SensorPlacement'];
export type ConnectionState = Schemas['ChannelConnection']['state'];
export type Quality = ChannelSample['quality'];

export type Series = Schemas['Series'];
export type SeriesPart = Schemas['SeriesPart'];
export type EnergyReport = Schemas['EnergyReport'];

export const STEPS = ['Hour', 'Day'] as const satisfies readonly Series['step'][];
export const QUALITIES = ['Good', 'Uncertain', 'Bad'] as const satisfies readonly Quality[];

export const SOURCES = ['Machine', 'Gateway', 'Manual'] as const satisfies readonly Schemas['ChannelSource'][];

export const CHANNELS_ADDRESS = '/channels';
export const NEW_CHANNEL_ADDRESS = `${CHANNELS_ADDRESS}/new`;
export const channelAddress = (id: string) => `${CHANNELS_ADDRESS}/${id}`;
export const editChannelAddress = (id: string) => `${channelAddress(id)}/edit`;

/** The page of the meter of a channel. A measurement has pages of its own. */
export const addressOfMeter = ({ id, isMeasurement }: Schemas['ChannelMeter']) => (isMeasurement ? measurementAddress(id) : meterAddress(id));

/** When the sensor of a channel left its place. Empty while it is there, and for readings by hand. */
export const removalOf = ({ channel, placements }: ChannelDetails) => (
  placements.find(({ channelId }) => channelId === channel.id)?.removedAt ?? null
);

/** Where the sensor of a removed channel gets its next one. */
export const moveAddress = (id: string) => `${NEW_CHANNEL_ADDRESS}?from=${id}`;

/** The name of the asset or the place of a meter, for a sentence. */
export function usePlaceName() {
  const { t } = useTranslation();
  return ({ asset, location, name }: Schemas['ChannelMeter']) => (asset ? sampleName(t, asset) : location?.name ?? name);
}

export function useRefreshChannels() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: channelRoot(orgId) });
}

export function useChannels({ site, page }: { site: string | null; page: number }) {
  const orgId = useOrgId();
  const query = { ...(site && { facilityId: site }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...channelRoot(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/channels', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

/** The channels of one meter. Only their number is needed, so one row is enough. */
export function useChannelsOf(meterId: string) {
  const orgId = useOrgId();
  const query = { meterId, page: 1, pageSize: 1 };
  return useQuery({
    queryKey: [...channelRoot(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/channels', { params: { path: { orgId }, query }, signal })),
  });
}

/** The values of a meter for each hour or day. The days begin in the time zone of its site, and the last day counts. */
export function useSeries(meterId: string, query: { from: string; to: string; step: Series['step'] }) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...channelRoot(orgId), 'series', meterId, query],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/meters/{id}/series', { params: { path: { orgId, id: meterId }, query }, signal }))
    ),
    placeholderData: (previous) => previous,
  });
}

/** The energy of the sites and assets that a person may see. The last day counts. */
export function useEnergy({ from, to, site }: { from: string; to: string; site: string | null }) {
  const orgId = useOrgId();
  const query = { from, to, facilityId: site ?? undefined };
  return useQuery({
    queryKey: [...channelRoot(orgId), 'energy', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/energy', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

/** What can be measured, each with the signs of its units. */
export function useQuantityUnits() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...channelRoot(orgId), 'units'],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/channels/units', { params: { path: { orgId } }, signal })),
  });
}

export function useChannel(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...channelRoot(orgId), 'channel', id],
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
    count: (body: Schemas['ChannelCount']) => send('count', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/channels/{id}/count', { params: { path }, headers, body }))
    )),
    remove: (body: Schemas['SensorRemoval']) => send('remove', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/channels/{id}/remove', { params: { path }, headers, body }))
    )),
    /** Says what would happen with these values. Nothing is stored, so nothing is read again either. */
    check: (samples: NewSample[]) => unwrap(api.POST('/api/v1/orgs/{orgId}/channels/{id}/samples/check', { params: { path }, body: { samples } })),
    refresh,
  };
}

export function useChannelSamples(id: string, quality: Quality | null, page: number) {
  const orgId = useOrgId();
  const query = { ...(quality && { quality }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...channelRoot(orgId), 'channel', id, 'samples', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/channels/{id}/samples', { params: { path: { orgId, id }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

/** When the values of a channel stayed away. One that still lasts comes first. */
export function useConnectionEvents(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...channelRoot(orgId), 'channel', id, 'events', query],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/channels/{id}/connection-events', { params: { path: { orgId, id }, query }, signal }))
    ),
    placeholderData: (previous) => previous,
  });
}

/** The state of the connection. It is asked only when a person tests it. */
export function useConnectionTest(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...channelRoot(orgId), 'channel', id, 'connection'],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/channels/{id}/connection', { params: { path: { orgId, id } } })),
    enabled: false,
  });
}
