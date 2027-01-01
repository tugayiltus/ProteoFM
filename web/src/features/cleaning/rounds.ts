import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';

type Schemas = components['schemas'];

export type RoundItem = Schemas['CleaningRoundItem'];
export type RoundDetails = Schemas['CleaningRoundDetails'];
export type RoundPlace = Schemas['CleaningCheckpointItem'];
export type RoundState = Schemas['CleaningRoundState'];
export type Decision = Schemas['CleaningDecision'];
type StateFilter = Schemas['InspectionRoundState'];

/** What the list can be narrowed to. The server gives the late rounds with those in progress too. */
export const STATE_FILTERS = ['Waiting', 'InProgress', 'Late', 'Finished', 'Missed'] as const satisfies readonly StateFilter[];
export const ROUND_COLORS = {
  Waiting: 'neutral', InProgress: 'info', Late: 'error', Missed: 'warning', Incomplete: 'warning', AwaitingCheck: 'warning', Accepted: 'success', SentBack: 'warning',
} as const satisfies Record<RoundState, string>;
export const VERDICTS = ['Accepted', 'CleanAgain'] as const satisfies readonly Decision['verdict'][];

export const ROUNDS_ADDRESS = '/cleaning/rounds';
export const roundAddress = (id: string) => `/cleaning/rounds/${id}`;
/** The photos and answers of a place belong to its inspection. */
export const placeWorkAddress = (id: string) => `/inspections/${id}`;

/** Whether somebody cleaned the place and handed in the proof. */
export const isCleaned = ({ stop }: RoundPlace) => stop.outcome === null && stop.inspectionStatus === 'HandedIn';

export const roundRoot = (orgId: string) => ['cleaning-rounds', orgId] as const;

interface Filter { mine: boolean; state: StateFilter | null; site: string | null; program: string | null; page: number }

export function useRounds({ mine, state, site, program, page }: Filter) {
  const orgId = useOrgId();
  const query = {
    ...(mine && { mine }), ...(state && { state }), ...(site && { facilityId: site }), ...(program && { programId: program }), page, pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...roundRoot(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/cleaning/rounds', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useRound(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...roundRoot(orgId), 'one', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/cleaning/rounds/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

/** The steps through one round. Each one counts once, also when it is sent again after a lost connection. */
export function useRoundSteps(id: string) {
  const orgId = useOrgId();
  const client = useQueryClient();
  const refresh = () => client.invalidateQueries({ queryKey: roundRoot(orgId) });
  return {
    refresh,
    /** Proves with the code of its label that the person is at the place. Without an id the first try had arrived. */
    confirm: async (checkpoint: string, code: string): Promise<string | null> => {
      let work: string | null = null;
      await sendOnce([orgId, 'confirm place', id, checkpoint, code], async (headers) => {
        const answer = await unwrap(api.POST('/api/v1/orgs/{orgId}/cleaning/rounds/{id}/checkpoints/{checkpoint}/confirm', {
          params: { path: { orgId, id, checkpoint } }, headers, body: { code },
        }));
        work = answer.id;
      });
      await refresh();
      return work;
    },
    leaveOut: async (checkpoint: string, reason: string) => {
      await sendOnce([orgId, 'leave out place', id, checkpoint, reason], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/cleaning/rounds/{id}/checkpoints/{checkpoint}/leave-out', {
          params: { path: { orgId, id, checkpoint } }, headers, body: { reason },
        }))
      ));
      await refresh();
    },
    check: async (body: Decision) => {
      await sendOnce([orgId, 'check round', id, body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/cleaning/rounds/{id}/check', { params: { path: { orgId, id } }, headers, body }))
      ));
      await refresh();
    },
  };
}
