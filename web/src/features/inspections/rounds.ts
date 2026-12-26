import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';

type Schemas = components['schemas'];

export type RoundItem = Schemas['InspectionRoundItem'];
export type RoundDetails = Schemas['InspectionRoundDetails'];
export type RoundCheckpoint = Schemas['RoundCheckpointItem'];
export type RoundState = Schemas['InspectionRoundState'];
export type Settlement = Schemas['CheckpointSettlement'];

/** What the list can be narrowed to. The server gives the late rounds with those in progress too. */
export const ROUND_STATES = ['Waiting', 'InProgress', 'Late', 'Finished', 'Missed'] as const satisfies readonly RoundState[];
export const ROUND_COLORS = {
  Waiting: 'neutral', InProgress: 'info', Late: 'error', Finished: 'success', Missed: 'warning',
} as const satisfies Record<RoundState, string>;
/** How a person goes on without an inspection of a checkpoint. */
export const OUTCOMES = ['NotApplicable', 'LeftOut'] as const satisfies readonly Settlement['outcome'][];

export const ROUNDS_ADDRESS = '/inspection-rounds';
export const roundAddress = (id: string) => `/inspection-rounds/${id}`;

export const roundRoot = (orgId: string) => ['inspection-rounds', orgId] as const;

interface Filter { mine: boolean; state: RoundState | null; site: string | null; program: string | null; page: number }

export function useRounds({ mine, state, site, program, page }: Filter) {
  const orgId = useOrgId();
  const query = {
    ...(mine && { mine }), ...(state && { state }), ...(site && { facilityId: site }), ...(program && { programId: program }), page, pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...roundRoot(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/inspection-rounds', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useRound(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...roundRoot(orgId), 'one', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/inspection-rounds/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

/** The steps through one round. Each one counts once, also when it is sent again after a lost connection. */
export function useRoundSteps(id: string) {
  const orgId = useOrgId();
  const client = useQueryClient();
  const refresh = () => client.invalidateQueries({ queryKey: roundRoot(orgId) });
  return {
    refresh,
    /** Begins the inspection of a checkpoint. Without an id the first try had arrived, and the round shows its inspection. */
    open: async (checkpoint: string): Promise<string | null> => {
      let inspection: string | null = null;
      await sendOnce([orgId, 'open', id, checkpoint], async (headers) => {
        const answer = await unwrap(api.POST('/api/v1/orgs/{orgId}/inspection-rounds/{id}/checkpoints/{checkpoint}/open', {
          params: { path: { orgId, id, checkpoint } }, headers,
        }));
        inspection = answer.id;
      });
      await refresh();
      return inspection;
    },
    settle: async (checkpoint: string, body: Settlement) => {
      await sendOnce([orgId, 'settle', id, checkpoint, body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/inspection-rounds/{id}/checkpoints/{checkpoint}/settle', {
          params: { path: { orgId, id, checkpoint } }, headers, body,
        }))
      ));
      await refresh();
    },
  };
}
