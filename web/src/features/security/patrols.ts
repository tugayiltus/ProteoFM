import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import type { RoundState } from '../inspections/rounds';
import { securityRoot, useSecuritySteps } from './desk';

type Schemas = components['schemas'];

export type PatrolItem = Schemas['PatrolItem'];
export type PatrolDetails = Schemas['PatrolDetails'];
export type PatrolPoint = Schemas['PatrolPointItem'];

export const PATROLS_ADDRESS = '/security/patrols';
export const patrolAddress = (id: string) => `/security/patrols/${id}`;

interface Filter { mine: boolean; state: RoundState | null; site: string | null; route: string | null; page: number }

export function usePatrols({ mine, state, site, route, page }: Filter) {
  const orgId = useOrgId();
  const query = {
    ...(mine && { mine }), ...(state && { state }), ...(site && { facilityId: site }), ...(route && { programId: route }), page, pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...securityRoot(orgId), 'patrols', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/security/patrols', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function usePatrol(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...securityRoot(orgId), 'patrol', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/security/patrols/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

/** The steps along one route. */
export function usePatrolSteps(id: string) {
  const { orgId, refresh, step } = useSecuritySteps();
  return {
    refresh,
    /** The code of the label is all that is sent. The page never asks where the phone is. */
    visit: async (checkpoint: string, code: string): Promise<string | null> => {
      const inspection = await step(['visit point', id, checkpoint, code], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/security/patrols/{id}/checkpoints/{checkpoint}/visit', {
          params: { path: { orgId, id, checkpoint } }, headers, body: { code },
        }))
      ));
      return inspection?.id ?? null;
    },
    leaveOut: (checkpoint: string, reason: string) => step(['leave out point', id, checkpoint, reason], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/security/patrols/{id}/checkpoints/{checkpoint}/leave-out', {
        params: { path: { orgId, id, checkpoint } }, headers, body: { reason },
      }))
    )),
  };
}
