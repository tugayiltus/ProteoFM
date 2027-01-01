import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { fileBody, pauseWhileChecked } from '../files/files';
import { securityRoot, useSecuritySteps } from './desk';

type Schemas = components['schemas'];

export type IncidentItem = Schemas['IncidentItem'];
export type IncidentDetails = Schemas['IncidentDetails'];
export type IncidentSeverity = Schemas['IncidentSeverity'];
export type IncidentState = Schemas['IncidentState'];

export const INCIDENT_STATES = ['Open', 'Resolved', 'Closed'] as const satisfies readonly IncidentState[];
export const INCIDENT_COLORS = { Open: 'error', Resolved: 'warning', Closed: 'success' } as const satisfies Record<IncidentState, string>;

export const INCIDENTS_ADDRESS = '/security/incidents';
export const incidentAddress = (id: string) => `/security/incidents/${id}`;

interface Filter { site: string | null; state: IncidentState | null; severity: IncidentSeverity | null; page: number }

/** The incidents that are not closed, or those in one state. */
export function useIncidents({ site, state, severity, page }: Filter) {
  const orgId = useOrgId();
  const query = { ...(site && { facilityId: site }), ...(state && { state }), ...(severity && { severity }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...securityRoot(orgId), 'incidents', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/security/incidents', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useIncident(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...securityRoot(orgId), 'incident', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/security/incidents/{id}', { params: { path: { orgId, id } }, signal })),
    refetchInterval: ({ state }) => pauseWhileChecked(state.data?.files.map(({ file }) => file?.scanState ?? null)),
  });
}

export function useIncidentSteps() {
  const { orgId, refresh, step } = useSecuritySteps();
  const pathOf = (id: string) => ({ path: { orgId, id } });
  return {
    refresh,
    create: (body: Schemas['NewIncident']) => step(['new incident', body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/security/incidents', { params: { path: { orgId } }, headers, body }))
    )),
    respond: (id: string, text: string) => step(['respond to incident', id, text], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/security/incidents/{id}/respond', { params: pathOf(id), headers, body: { text } }))
    )),
    resolve: (id: string, text: string) => step(['resolve incident', id, text], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/security/incidents/{id}/resolve', { params: pathOf(id), headers, body: { text } }))
    )),
    review: (id: string, body: Schemas['IncidentReview']) => step(['review incident', id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/security/incidents/{id}/review', { params: pathOf(id), headers, body }))
    )),
    addFile: (id: string, file: File) => step(['incident file', id, file.name, file.type, file.size, file.lastModified], (key) => {
      const { headers, ...body } = fileBody(file);
      return unwrap(api.POST('/api/v1/orgs/{orgId}/security/incidents/{id}/files', {
        params: { ...pathOf(id), query: { name: file.name } }, ...body, headers: { ...headers, ...key },
      }));
    }),
  };
}
