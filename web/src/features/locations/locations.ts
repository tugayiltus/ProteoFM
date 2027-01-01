import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { namedOption } from '../../shell/samples';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { pauseWhileChecked } from '../files/files';

export type LocationItem = components['schemas']['LocationItem'];
export type LocationDetails = components['schemas']['LocationDetails'];
export type LocationKind = components['schemas']['LocationKind'];

/** The kinds that fit below each kind. The server has the same rule and decides. */
export const KINDS_BELOW: Record<LocationKind, readonly LocationKind[]> = {
  Facility: ['Building', 'Floor', 'Area'],
  Building: ['Floor', 'Area'],
  Floor: ['Area'],
  Area: ['Area'],
};

export const NEW = 'new';
export const LOCATIONS_ADDRESS = '/locations';
export const locationAddress = (id: string) => `${LOCATIONS_ADDRESS}/${id}`;
export const newLocationAddress = (parentId: string) => `/locations/${NEW}?parent=${parentId}`;

const ACTIONS = {
  'location.copied': 'locations.copied',
  'location.created': 'locations.created', 'location.updated': 'locations.changed',
  'location.deactivated': 'locations.deactivated', 'location.activated': 'locations.activated',
  'location.file_added': 'assets.fileAdded', 'location.file_deleted': 'assets.fileDeleted',
  'location.label_created': 'assets.labelCreated', 'location.label_revoked': 'assets.labelRevoked',
  'location.center_set': 'locations.centerSet',
} as const;
const isKnownAction = (action: string): action is keyof typeof ACTIONS => action in ACTIONS;
/** The text of an action. One that this client does not know yet reads as a change. */
export const locationAction = (action: string) => (isKnownAction(action) ? ACTIONS[action] : 'locations.changed');

export const locationLabelAddress = (id: string) => `${locationAddress(id)}/label`;

export const locationRoot = (orgId: string) => ['orgs', orgId, 'locations'] as const;

export const useOrgId = () => useSignedIn().organization.id;

export function useLocationTree() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...locationRoot(orgId), 'tree'],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/locations/tree', { params: { path: { orgId } } })),
  });
}

export function useLocationDetails(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...locationRoot(orgId), 'one', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/locations/{id}', { params: { path: { orgId, id } } })),
  });
}

export function useDeactivationImpact(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...locationRoot(orgId), 'impact', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/locations/{id}/deactivation-impact', { params: { path: { orgId, id } } })),
  });
}

/** One page of what is still to do at a location and below it, or of what has ended there. */
export function useLocationWork(id: string, isOpen: boolean, page: number) {
  const orgId = useOrgId();
  const query = { open: isOpen, page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...locationRoot(orgId), 'work', id, query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/locations/{id}/work', { params: { path: { orgId, id }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useLocationHistory(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...locationRoot(orgId), 'history', id, page],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/locations/{id}/history', { params: { path: { orgId, id }, query } })),
    placeholderData: keepPreviousData,
  });
}

export function useLocationFiles(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...locationRoot(orgId), 'files', id, page],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/locations/{id}/files', { params: { path: { orgId, id }, query } })),
    refetchInterval: ({ state }) => pauseWhileChecked(state.data?.items.map(({ scanState }) => scanState)),
    placeholderData: keepPreviousData,
  });
}

/** A change to one location can also change those below it, so all of them are read again. */
export function useRefresh() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: locationRoot(orgId) });
}

/** Copies a location with everything below it. A second try after a lost connection makes no second copy. */
export function useCopy({ id, kind }: LocationDetails) {
  const orgId = useOrgId();
  const client = useQueryClient();
  const refresh = useRefresh();
  return async (body: components['schemas']['LocationCopy']) => {
    await sendOnce(['location-copy', orgId, id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/locations/{id}/copy', { params: { path: { orgId, id } }, body, headers }))
    ));
    await refresh();
    // A repeated answer says only that the copy is there. Its code leads to it, because no other place in the site has it.
    const items = client.getQueryData<LocationItem[]>([...locationRoot(orgId), 'tree']) ?? [];
    const site = items.find((item) => item.id === body.parentId)?.facilityId;
    const isCopy = (item: LocationItem) => (kind === 'Facility' ? item.kind === kind : item.kind !== 'Facility' && item.facilityId === site);
    return items.find((item) => item.code === body.code && isCopy(item))?.id;
  };
}

/** The location itself and everything above it, from the site down. */
export function wayTo(byId: ReadonlyMap<string, LocationItem>, item: LocationItem): LocationItem[] {
  const parent = item.parentId === null ? undefined : byId.get(item.parentId);
  return parent ? [...wayTo(byId, parent), item] : [item];
}

/** The places in a site that can be chosen. The present one stays, also when it is inactive. */
export function placesIn(t: TFunction, tree: LocationItem[], site: string, present: string | null) {
  const byId = new Map(tree.map((item) => [item.id, item]));
  return tree
    .filter((item) => item.facilityId === site && item.kind !== 'Facility' && (item.isActive || item.id === present))
    .map((item) => namedOption(t, { ...item, name: wayTo(byId, item).slice(1).map(({ name }) => name).join(' › ') }));
}

/** How many locations are below the given one, the inactive ones as well. */
export function countBelow(items: LocationItem[], id: string) {
  const byId = new Map(items.map((item) => [item.id, item]));
  return items.filter((item) => item.id !== id && wayTo(byId, item).some((step) => step.id === id)).length;
}

/** The active places that can hold a copy of the given kind, in every site that the person manages. */
export function placesForCopy(items: LocationItem[], kind: LocationKind, isManaged: (site: string) => boolean) {
  const byId = new Map(items.map((item) => [item.id, item]));
  return items
    .filter((item) => item.isActive && KINDS_BELOW[item.kind].includes(kind) && isManaged(item.facilityId))
    .map((item) => ({ value: item.id, label: wayTo(byId, item).map(({ name }) => name).join(' › ') }));
}
