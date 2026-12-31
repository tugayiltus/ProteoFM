import type { BadgeProps } from '@astryxdesign/core/Badge';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';

type Schemas = components['schemas'];
export type ConnectorItem = Schemas['ConnectorItem'];
export type IntegrationScope = Schemas['IntegrationScope'];
export type IssuedKey = Schemas['IssuedKey'];

export const INTEGRATIONS_ADDRESS = '/integrations';
export const connectionAddress = (id: string) => `/integrations/${id}`;

/** In the order of the form: what a system reads, then what it sends. */
export const SCOPES: readonly IntegrationScope[] = ['ReadDatasets', 'ReadCosts', 'SendOrders', 'SendParts'];

/** The server takes 1 to 366 days. There is no key without an end. */
export const KEY_DAYS = [30, 90, 180, 365];
export const USUAL_KEY_DAYS = '180';

export const CONNECTION_TONES: Readonly<Record<ConnectorItem['status'], BadgeProps['variant']>> = {
  Active: 'success', Expired: 'warning', Revoked: 'neutral',
};

/** When the connection ends or ended. A closed one ended on the day of closing, whatever its key says. */
export const endOf = ({ revokedAt, validUntil }: ConnectorItem) => revokedAt ?? validUntil;

const integrationRoot = (orgId: string) => ['orgs', orgId, 'integrations'] as const;

export function useConnections(page: number) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...integrationRoot(orgId), 'connections', page],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/integrations/connectors', {
      params: { path: { orgId }, query: { page, pageSize: PAGE_SIZE } }, signal,
    })),
    placeholderData: keepPreviousData,
  });
}

export function useConnection(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...integrationRoot(orgId), 'connection', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/integrations/connectors/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

/** Closes a connection for good. Whatever the answer is, the page reads the connection again. */
export function useCloseConnection() {
  const orgId = useOrgId();
  const refresh = useRefreshIntegrations();
  return async ({ id, version }: ConnectorItem) => {
    try {
      await unwrap(api.POST('/api/v1/orgs/{orgId}/integrations/connectors/{id}/revoke', { params: { path: { orgId, id } }, body: { version } }));
    } finally {
      await refresh();
    }
  };
}

/** How many entries of a connection failed and wait for a decision. */
export function useFailedCount(connectorId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...integrationRoot(orgId), 'failed', connectorId],
    queryFn: async ({ signal }) => (await unwrap(api.GET('/api/v1/orgs/{orgId}/integrations/events', {
      params: { path: { orgId }, query: { connectorId, state: 'Failed', pageSize: 1 } }, signal,
    }))).total,
  });
}

/** Reads everything of the outside systems again. A decision on one page changes the numbers of the others. */
export function useRefreshIntegrations() {
  const client = useQueryClient();
  const orgId = useOrgId();
  return () => client.invalidateQueries({ queryKey: integrationRoot(orgId) });
}
