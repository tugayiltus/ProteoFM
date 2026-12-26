import { useQuery, useQueryClient } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { namedOption } from '../../shell/samples';
import { useSignedIn } from '../../shell/useSignedIn';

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
export const locationAddress = (id: string) => `/locations/${id}`;
export const newLocationAddress = (parentId: string) => `/locations/${NEW}?parent=${parentId}`;

const root = (orgId: string) => ['orgs', orgId, 'locations'] as const;

export const useOrgId = () => useSignedIn().organization.id;

export function useLocationTree() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'tree'],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/locations/tree', { params: { path: { orgId } } })),
  });
}

export function useLocationDetails(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'one', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/locations/{id}', { params: { path: { orgId, id } } })),
  });
}

export function useDeactivationImpact(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'impact', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/locations/{id}/deactivation-impact', { params: { path: { orgId, id } } })),
  });
}

/** A change to one location can also change those below it, so all of them are read again. */
export function useRefresh() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId) });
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
    .map((item) => namedOption(t, { ...item, name: wayTo(byId, item).slice(1).map(({ name }) => name).join(' / ') }));
}
