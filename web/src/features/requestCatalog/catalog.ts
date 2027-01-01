import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE, type StateFilter } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import type { FormDefinition } from './form';

type Schemas = components['schemas'];
export type ServiceItem = Schemas['RequestDefinitionItem'];
export type ServiceDraft = Schemas['RequestDefinitionDraft'];
export type PublishedService = Schemas['PublishedDefinition'];
export type CategoryPlacement = Schemas['CategoryPlacement'];
export type Step = 'publish' | 'archive' | 'activate';

export const CATALOG_ADDRESS = '/admin/request-catalog';
export const serviceAddress = (id: string) => `${CATALOG_ADDRESS}/${id}`;
export const draftAddress = (id: string) => `${CATALOG_ADDRESS}/${id}/draft`;
export const previewAddress = (id: string) => `${CATALOG_ADDRESS}/${id}/preview`;

const root = (orgId: string) => ['orgs', orgId, 'request-definitions'] as const;

interface Filter { search: string; state: StateFilter; category: string | null; page: number }

export function useServices({ search, state, category, page }: Filter) {
  const orgId = useOrgId();
  const query = {
    ...(search.trim() && { search: search.trim() }),
    ...(state && { active: state === 'active' }),
    ...(category && { categoryId: category }),
    page,
    pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...root(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/request-definitions', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useService(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'one', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/request-definitions/{id}', { params: { path: { orgId, id } } })),
  });
}

export function useVersions(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'versions', id, page],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/request-definitions/{id}/versions', { params: { path: { orgId, id }, query } })),
    placeholderData: keepPreviousData,
  });
}

/** One published version. It never changes, so it is read once. */
export function useVersion(id: string, number: number, isNeeded = true) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'version', id, number],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/request-definitions/{id}/versions/{number}', { params: { path: { orgId, id, number } } })),
    staleTime: Infinity,
    enabled: isNeeded,
  });
}

/** Reads the draft each time it is asked for, because an old one leads to a conflict. */
export function useReadDraft(id: string) {
  const orgId = useOrgId();
  return () => unwrap(api.GET('/api/v1/orgs/{orgId}/request-definitions/{id}/draft', { params: { path: { orgId, id } } }));
}

export function useDraft(id: string, isNeeded = true) {
  const orgId = useOrgId();
  const read = useReadDraft(id);
  return useQuery({ queryKey: [...root(orgId), 'draft', id], queryFn: read, enabled: isNeeded });
}

export function useServiceChanges(id: string) {
  const orgId = useOrgId();
  const client = useQueryClient();
  const request = (version: number) => ({ params: { path: { orgId, id } }, body: { version } });
  return {
    saveDraft: (version: number, definition: FormDefinition) => unwrap(api.PUT('/api/v1/orgs/{orgId}/request-definitions/{id}/draft', {
      params: { path: { orgId, id } }, body: { version, definition },
    })),
    publish: (version: number) => unwrap(api.POST('/api/v1/orgs/{orgId}/request-definitions/{id}/publish', request(version))),
    archive: (version: number) => unwrap(api.POST('/api/v1/orgs/{orgId}/request-definitions/{id}/archive', request(version))),
    activate: (version: number) => unwrap(api.POST('/api/v1/orgs/{orgId}/request-definitions/{id}/activate', request(version))),
    refresh: () => client.invalidateQueries({ queryKey: root(orgId) }),
  };
}

export function useRefreshServices() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId) });
}

export function usePlacement(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: ['orgs', orgId, 'request-categories', 'placement', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/request-categories/{id}/placement', { params: { path: { orgId, id } } })),
    // The dialog starts from the version of now.
    gcTime: 0,
  });
}

/** Every department in use, for the choice of who sees a service. */
export function useAllDepartments() {
  const orgId = useOrgId();
  return useQuery({
    // Not the key of the lists that also hold the inactive ones.
    queryKey: ['orgs', orgId, 'departments', 'active'],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/departments', { params: { path: { orgId }, query: { ...query, active: true } }, signal }))
    )),
  });
}
