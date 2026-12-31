import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { securityRoot, useSecuritySteps } from './desk';

type Schemas = components['schemas'];

export type RouteItem = Schemas['PatrolProgramItem'];
export type RouteDetails = Schemas['PatrolProgramDetails'];
export type RouteTerms = Schemas['InspectionProgramTerms'];
export type PatrolTerms = Schemas['PatrolTerms'];

export const PATROL_ROUTES_ADDRESS = '/security/routes';
export const NEW_PATROL_ROUTE_ADDRESS = '/security/routes/new';
export const patrolRouteAddress = (id: string) => `/security/routes/${id}`;
export const editPatrolRouteAddress = (id: string) => `/security/routes/${id}/edit`;

export function usePatrolRoutes({ site, page }: { site: string | null; page: number }) {
  const orgId = useOrgId();
  const query = { ...(site && { facilityId: site }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...securityRoot(orgId), 'routes', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/security/patrol-programs', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function usePatrolRoute(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...securityRoot(orgId), 'route', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/security/patrol-programs/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

export function usePatrolRouteSteps() {
  const { orgId, step } = useSecuritySteps();
  return {
    create: (body: Schemas['NewPatrolProgram']) => step(['new patrol route', body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/security/patrol-programs', { params: { path: { orgId } }, headers, body }))
    )),
    change: (id: string, body: Schemas['PatrolProgramChange']) => step(['patrol route', id, body], (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/security/patrol-programs/{id}', { params: { path: { orgId, id } }, headers, body }))
    )),
    start: (id: string) => step(['new patrol', id], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/security/patrol-programs/{id}/rounds', { params: { path: { orgId, id } }, headers }))
    )),
  };
}
