import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ApiError, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { assetAddress, useOrgId } from '../assets/assets';

type Schemas = components['schemas'];

export type MachineCodeItem = Schemas['MachineCodeItem'];
export type MachineDeviceItem = Schemas['MachineDeviceItem'];
export type MachineEventItem = Schemas['MachineEventItem'];
export type MachineAlarmItem = Schemas['MachineAlarmItem'];
export type SignalChannel = Schemas['SignalChannel'];
/** What a submeter counted in the last 7 days. The use is null when nothing is known. */
export interface SubmeterUse {
  id: string; name: string; unit: string; use: number | null; useInGaps: number; gapSeconds: number; isComplete: boolean;
}
export type AssetSignals = Schemas['AssetSignals'] & { submeters: SubmeterUse[] };
export type MachineCodeTerms = Schemas['MachineCodeTerms'];


export const signalsAddress = (assetId: string) => `${assetAddress(assetId)}/signals`;

const root = (orgId: string) => ['orgs', orgId, 'machines'] as const;

/** Reads everything again that tells about machines, and the downtimes, because an alarm belongs to one of them. */
function useRefreshMachines() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => Promise.all([
    client.invalidateQueries({ queryKey: root(orgId) }),
    client.invalidateQueries({ queryKey: ['orgs', orgId, 'reliability'] }),
  ]);
}

/** Sends a change that counts once, also when it is sent again after a lost connection, and then reads the pages about machines again. */
function useSendMachine() {
  const orgId = useOrgId();
  const refresh = useRefreshMachines();
  const send = async (what: string, body: object, request: (headers: Record<string, string>) => Promise<unknown>) => {
    await sendOnce(['machines', orgId, what, body], request);
    await refresh();
  };
  return { orgId, refresh, send };
}

/** Puts a refusal without a field at the field that it is about. */
export async function refusedAt<T>(field: string, code: string, action: () => Promise<T>): Promise<T> {
  try {
    return await action();
  } catch (error) {
    if (error instanceof ApiError && error.code === code) {
      throw new ApiError(error.status, error.code, { [field]: [code] }, error.retryAfter, { cause: error });
    }

    throw error;
  }
}

export function useMachineCodes({ isNamed, page }: { isNamed: boolean | null; page: number }) {
  const orgId = useOrgId();
  const query = { ...(isNamed !== null && { isNamed }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'codes', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/machine-codes', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

export function useCodeChanges() {
  const { orgId, refresh, send } = useSendMachine();
  return {
    add: (body: Schemas['NewMachineCode']) => refusedAt('code', 'machine_code.exists', () => send('newCode', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/machine-codes', { params: { path: { orgId } }, headers, body }))
    ))),
    change: (id: string, body: Schemas['MachineCodeChange']) => send(`code ${id}`, body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/machine-codes/{id}', { params: { path: { orgId, id } }, headers, body }))
    )),
    refresh,
  };
}

export function useMachineDevices({ facilityId, page }: { facilityId: string | null; page: number }) {
  const orgId = useOrgId();
  const query = { ...(facilityId && { facilityId }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'devices', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/machine-devices', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

export function useDeviceChanges() {
  const { orgId, refresh, send } = useSendMachine();
  return {
    connect: (body: Schemas['NewMachineDevice']) => refusedAt('key', 'machine_device.exists', () => send('newDevice', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/machine-devices', { params: { path: { orgId } }, headers, body }))
    ))),
    change: (id: string, body: Schemas['MachineDeviceChange']) => send(`device ${id}`, body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/machine-devices/{id}', { params: { path: { orgId, id } }, headers, body }))
    )),
    refresh,
  };
}

export function useMachineEvents({ facilityId, needsReview, page }: { facilityId: string | null; needsReview: boolean; page: number }) {
  const orgId = useOrgId();
  const query = { ...(facilityId && { facilityId }), ...(needsReview && { needsReview }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'events', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/machine-events', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

export function useReviewEvent(id: string) {
  const { orgId, refresh, send } = useSendMachine();
  return {
    review: (body: Schemas['MachineEventReview']) => send(`review ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/machine-events/{id}/review', { params: { path: { orgId, id } }, headers, body }))
    )),
    refresh,
  };
}

export function useSignals(assetId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'signals', assetId],
    queryFn: async ({ signal }) => (
      await unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{id}/signals', { params: { path: { orgId, id: assetId } }, signal })) as AssetSignals
    ),
  });
}

export function useEndAlarm(id: string) {
  const { orgId, refresh, send } = useSendMachine();
  return {
    end: (body: Schemas['MachineAlarmEnd']) => send(`end ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/machine-alarms/{id}/end', { params: { path: { orgId, id } }, headers, body }))
    )),
    refresh,
  };
}
