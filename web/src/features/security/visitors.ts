import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { securityRoot, useSecuritySteps } from './desk';

type Schemas = components['schemas'];

export type VisitorItem = Schemas['VisitorItem'];

export const VISITORS_ADDRESS = '/security/visitors';

/** Without a choice the list has everybody who has not been deleted yet. */
export function useVisitors({ site, present, page }: { site: string | null; present: boolean | null; page: number }) {
  const orgId = useOrgId();
  const query = { ...(site && { facilityId: site }), ...(present !== null && { present }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...securityRoot(orgId), 'visitors', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/security/visitors', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useVisitorSteps() {
  const { orgId, refresh, step } = useSecuritySteps();
  return {
    refresh,
    signIn: (body: Schemas['NewVisitor']) => step(['new visitor', body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/security/visitors', { params: { path: { orgId } }, headers, body }))
    )),
    signOut: (id: string) => step(['visitor leaves', id], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/security/visitors/{id}/leave', { params: { path: { orgId, id } }, headers }))
    )),
    remove: (id: string) => unwrap(api.DELETE('/api/v1/orgs/{orgId}/security/visitors/{id}', { params: { path: { orgId, id } } })).finally(refresh),
  };
}
