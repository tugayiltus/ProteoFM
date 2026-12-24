import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useSignedIn } from '../../shell/useSignedIn';

export type Connection = components['schemas']['ProviderView'];
export type Kind = components['schemas']['AuthProviderKind'];
export type Settings = components['schemas']['ProviderSettings'];

const root = (orgId: string) => ['orgs', orgId, 'authentication'] as const;

export const NEW = 'new';
export const connectionAddress = (id: string) => `/admin/authentication?connection=${id}`;

export const useOrgId = () => useSignedIn().organization.id;

export function useConnections() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'connections'],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/auth-providers', { params: { path: { orgId } } })),
  });
}

export function useLinkRequests() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'requests'],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/link-requests', { params: { path: { orgId } } })),
  });
}

export function useConnectedPeople(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'people', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/auth-providers/{id}/identities', { params: { path: { orgId, id } } })),
  });
}

export function useHistory(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'history', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/auth-providers/{id}/events', { params: { path: { orgId, id } } })),
  });
}

/** Everything about the connections is read again: a change also writes history, and can end a test or a session. */
export function useRefresh() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId) });
}

/** A change that belongs to the connections. Its result counts only after everything has been read again. */
export function useChange<Input = void, Output = unknown>(change: (input: Input) => Promise<Output>) {
  const refresh = useRefresh();
  return useMutation({ mutationFn: change, onSettled: refresh });
}
