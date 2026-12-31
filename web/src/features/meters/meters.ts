import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { assetRoot, useOrgId } from '../assets/assets';
import { channelRoot } from '../channels/channelRoot';
import { workOrderRoot } from '../workOrders/workOrders';

type Schemas = components['schemas'];
export type MeterItem = Schemas['MeterItem'];
export type MeterDetails = Schemas['MeterDetails'];
export type MeterTerms = Schemas['MeterTerms'];
export type MeterRule = Schemas['MeterRuleDetails'];
export type MeterLine = Schemas['MeterHistoryItem'];
export type MeterWork = Schemas['MeterWork'];

export const METER_KINDS = ['Counter', 'Gauge'] as const satisfies readonly Schemas['MeterKind'][];
export const METER_CONDITIONS = ['EveryUse', 'Above', 'Below', 'Equal'] as const satisfies readonly Schemas['MeterCondition'][];
/** A gauge rises and falls, so it has no use that could be counted. */
export const conditionsOf = (kind: Schemas['MeterKind']) => METER_CONDITIONS.filter((one) => kind === 'Counter' || one !== 'EveryUse');

/** The open work of a meter: the one that asks for a reading, and the ones that its rules made. */
export const openWorkOf = ({ readingWork, rules }: MeterDetails): MeterWork[] => (
  [readingWork, ...rules.map(({ openWork }) => openWork)].filter((work) => work !== null)
);

export const METERS_ADDRESS = '/meters';
export const meterAddress = (id: string) => `${METERS_ADDRESS}/${id}`;
export const editMeterAddress = (id: string) => `${meterAddress(id)}/edit`;
export const metersOfAssetAddress = (assetId: string) => `${METERS_ADDRESS}?asset=${assetId}`;
export const newMeterAddress = (assetId?: string) => `${METERS_ADDRESS}/new${assetId ? `?asset=${assetId}` : ''}`;

const root = (orgId: string) => ['orgs', orgId, 'meters'] as const;

/** Reads everything again that a reading can reach: also the course of the meter, the work that it makes and the page of the asset. */
export function useRefreshMeters() {
  const orgId = useOrgId();
  const client = useQueryClient();
  const roots = [root(orgId), channelRoot(orgId), workOrderRoot(orgId), assetRoot(orgId)];
  return () => Promise.all(roots.map((queryKey) => client.invalidateQueries({ queryKey })));
}

export function useMeters({ search, site, asset, isOverdue, page }: {
  search: string; site: string | null; asset: string | null; isOverdue: boolean; page: number;
}) {
  const orgId = useOrgId();
  const query = {
    ...(search.trim() && { search: search.trim() }),
    ...(site && { facilityId: site }),
    ...(asset && { assetId: asset }),
    ...(isOverdue && { overdue: true }),
    page,
    pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...root(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/meters', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

export function useMeter(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'meter', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/meters/{id}', { params: { path: { orgId, id } } })),
  });
}

/** One page of the history, the newest reading first. */
export function useMeterHistory(id: string, page: number, pageSize = PAGE_SIZE) {
  const orgId = useOrgId();
  const query = { page, pageSize };
  return useQuery({
    queryKey: [...root(orgId), 'history', id, query],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/meters/{id}/history', { params: { path: { orgId, id }, query }, signal }))
    ),
    placeholderData: (previous) => previous,
  });
}

/** The changes of one meter. Each one counts once, also when it is sent again after a lost connection. */
export function useMeterChanges(id: string) {
  const orgId = useOrgId();
  const refresh = useRefreshMeters();
  const path = { orgId, id };
  const send = async (what: string, body: object, request: (headers: Record<string, string>) => Promise<unknown>) => {
    await sendOnce(['meter', orgId, id, what, body], request);
    await refresh();
  };
  return {
    change: (body: Schemas['MeterChange']) => send('change', body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/meters/{id}', { params: { path }, headers, body }))
    )),
    record: (body: Schemas['NewMeterReading']) => send('record', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/meters/{id}/readings', { params: { path }, headers, body }))
    )),
    correct: (readingId: string, body: Schemas['MeterCorrection']) => send(`correct ${readingId}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/meters/{id}/readings/{readingId}/correct', {
        params: { path: { ...path, readingId } }, headers, body,
      }))
    )),
    reset: (body: Schemas['MeterReset']) => send('reset', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/meters/{id}/reset', { params: { path }, headers, body }))
    )),
    addRule: (body: Schemas['NewMeterRule']) => send('rule', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/meters/{id}/rules', { params: { path }, headers, body }))
    )),
    changeRule: (ruleId: string, body: Schemas['MeterRuleChange']) => send(`rule ${ruleId}`, body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/meters/{id}/rules/{ruleId}', { params: { path: { ...path, ruleId } }, headers, body }))
    )),
    refresh,
  };
}
