import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sampleName } from '../../shell/samples';
import { PAGE_SIZE, type StateFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { pauseWhileChecked } from '../files/files';

export type AssetItem = components['schemas']['AssetItem'];
export type AssetDetails = components['schemas']['AssetDetails'];
export type AssetInput = Omit<components['schemas']['AssetChange'], 'version'>;
export type Criticality = components['schemas']['Criticality'];
export type OperatingStatus = components['schemas']['OperatingStatus'];

export const CRITICALITIES = ['Low', 'Medium', 'High', 'Critical'] as const satisfies readonly Criticality[];
export const STATUSES = ['NotTracked', 'Running', 'Down', 'Faulty', 'InMaintenance'] as const satisfies readonly OperatingStatus[];

/** Reads a value of a list from text, for example from the address. */
export const oneOf = <T extends string>(all: readonly T[], text: string | null): T | null => all.find((value) => value === text) ?? null;

const ACTIONS = {
  'asset.created': 'created', 'asset.updated': 'updated', 'asset.status_changed': 'statusChanged', 'asset.deactivated': 'deactivated',
  'asset.file_added': 'fileAdded', 'asset.file_deleted': 'fileDeleted',
  'asset.label_created': 'labelCreated', 'asset.label_revoked': 'labelRevoked',
  'asset.work_closed': 'workClosed', 'asset.work_reopened': 'workReopened',
  'asset.center_set': 'centerSet',
  'asset.event_added': 'eventAdded', 'asset.reactivated': 'reactivated', 'asset.moved': 'moved',
} as const;
const isKnownAction = (action: string): action is keyof typeof ACTIONS => action in ACTIONS;
/** The text of an action. One that this client does not know yet reads as a change. */
export const assetAction = (action: string) => (isKnownAction(action) ? ACTIONS[action] : 'updated');

export const assetAddress = (id: string) => `/assets/${id}`;
export const editAddress = (id: string) => `/assets/${id}/edit`;
export const copyAddress = (id: string) => `/assets/new?copyOf=${id}`;
export const labelAddress = (id: string) => `/assets/${id}/label`;
export const partAddress = (id: string) => `/assets/new?parent=${id}`;

export const placeName = (path: readonly string[]) => path.join(' › ');

/** Another record that an asset names. */
export interface Entry { id: string; label: string }

export const assetEntry = (t: TFunction, { id, code, name, isSample }: { id: string; code: string; name: string; isSample?: boolean }): Entry => (
  { id, label: sampleName(t, { name: `${name} (${code})`, isSample }) }
);

/** The name of a form field for a value of the category. The server uses the same one. */
export type AttributeName = `attributes.${string}`;
export const attributeName = (id: string): AttributeName => `attributes.${id}`;

/** The start of the keys of everything that belongs to assets. */
export const assetRoot = (orgId: string) => ['orgs', orgId, 'assets'] as const;

export const useOrgId = () => useSignedIn().organization.id;

export interface AssetFilter {
  search: string;
  category: string | null;
  site: string | null;
  status: OperatingStatus | null;
  criticality: Criticality | null;
  state: StateFilter;
  page: number;
}

/** One page of the assets, or of the critical ones that are in use. */
export function useAssets({ search, category, site, status, criticality, state, page }: AssetFilter, isCritical: boolean) {
  const orgId = useOrgId();
  const shared = {
    ...(search.trim() && { search: search.trim() }),
    ...(category && { categoryId: category }),
    ...(site && { facilityId: site }),
    ...(status && { operatingStatus: status }),
  };
  const paging = { page, pageSize: PAGE_SIZE };
  const query = { ...shared, ...(criticality && { criticality }), ...(state && { active: state === 'active' }), ...paging };
  const critical = { ...shared, ...paging };
  return useQuery({
    queryKey: [...assetRoot(orgId), isCritical ? 'critical' : 'list', isCritical ? critical : query],
    queryFn: ({ signal }) => unwrap(isCritical
      ? api.GET('/api/v1/orgs/{orgId}/assets/critical', { params: { path: { orgId }, query: critical }, signal })
      : api.GET('/api/v1/orgs/{orgId}/assets', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** One page of the assets at a location and at everything below it. */
export function useAssetsAt(locationId: string, page: number) {
  const orgId = useOrgId();
  const query = { locationId, page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...assetRoot(orgId), 'at', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/assets', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** One asset. Without an id nothing is read. */
export function useAsset(id: string | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...assetRoot(orgId), 'one', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{id}', { params: { path: { orgId, id: id ?? '' } } })),
    enabled: id !== null,
  });
}

export function useParts(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...assetRoot(orgId), 'parts', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{id}/children', { params: { path: { orgId, id } } })),
  });
}

export function useAssetHistory(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...assetRoot(orgId), 'history', id, page],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{id}/history', { params: { path: { orgId, id }, query } })),
    placeholderData: keepPreviousData,
  });
}

/** A category with its fields. Without an id nothing is read. */
export function useCategory(id: string | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: ['orgs', orgId, 'asset-categories', 'one', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/asset-categories/{id}', { params: { path: { orgId, id: id ?? '' } } })),
    enabled: id !== null,
  });
}

export function useRefreshAssets() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: assetRoot(orgId) });
}

export function useAssetFiles(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...assetRoot(orgId), 'files', id, page],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{id}/files', { params: { path: { orgId, id }, query } })),
    refetchInterval: ({ state }) => pauseWhileChecked(state.data?.items.map(({ scanState }) => scanState)),
    placeholderData: keepPreviousData,
  });
}
