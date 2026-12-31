import type { BadgeProps } from '@astryxdesign/core/Badge';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';

type Schemas = components['schemas'];
export type ConnectorItem = Schemas['ConnectorItem'];

export const INTEGRATIONS_ADDRESS = '/integrations';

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

/** Reads everything of the outside systems again. A decision on one page changes the numbers of the others. */
export function useRefreshIntegrations() {
  const client = useQueryClient();
  const orgId = useOrgId();
  return () => client.invalidateQueries({ queryKey: integrationRoot(orgId) });
}
