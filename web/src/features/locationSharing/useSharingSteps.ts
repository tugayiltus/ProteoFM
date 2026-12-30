import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import { useOrgId } from '../assets/assets';
import { PositionError } from '../fieldRules/position';
import { askDevice } from './askDevice';
import { changeHere } from './here';
import { ownSharingQuery, type SharingState } from './sharing';

type Step = (path: { params: { path: { orgId: string } } }) => Promise<SharingState>;

/** What a person can do with the own session. Every answer is the new state. */
export function useSharingSteps() {
  const orgId = useOrgId();
  const client = useQueryClient();
  const { queryKey } = ownSharingQuery(orgId);
  const path = { params: { path: { orgId } } };
  const refresh = () => client.invalidateQueries({ queryKey });
  const take = async (step: Step) => {
    const state = await step(path);
    // An older answer that is still on its way must not bring the state before this step back.
    await client.cancelQueries({ queryKey });
    client.setQueryData(queryKey, state);
    return state;
  };

  /** Steps after which this page sends. The browser is asked first, so a refusal changes nothing at the server. */
  const going = useMutation({
    mutationFn: async (step: Step) => {
      changeHere(client, orgId, { problem: null, refusal: null, isLate: false });
      await askDevice();
      const { session } = await take(step);
      changeHere(client, orgId, { sessionId: session?.id ?? null });
    },
    onError: async (error) => {
      if (error instanceof PositionError) {
        changeHere(client, orgId, { problem: error.reason });
      } else {
        await refresh();
      }
    },
  });

  /** Steps after which nobody sends. This page stops before the server knows. */
  const halting = useMutation({
    mutationFn: async (step: Step) => {
      changeHere(client, orgId, { sessionId: null, problem: null, refusal: null, isLate: false });
      await take(step);
    },
    onError: refresh,
  });

  // The error of an earlier step says nothing about the next one.
  const go = (step: Step) => {
    halting.reset();
    going.mutate(step);
  };
  const halt = (step: Step) => {
    going.reset();
    halting.mutate(step);
  };

  const start = (shiftId: string, policyNumber: number) => go(
    (at) => unwrap(api.POST('/api/v1/orgs/{orgId}/profile/location-sharing/start', { ...at, body: { shiftId, policyNumber } })),
  );
  const agree = (policyNumber: number) => go(
    (at) => unwrap(api.POST('/api/v1/orgs/{orgId}/profile/location-sharing/consent', { ...at, body: { policyNumber } })),
  );
  const resume = () => go((at) => unwrap(api.POST('/api/v1/orgs/{orgId}/profile/location-sharing/resume', at)));
  const goOn = () => go((at) => unwrap(api.GET('/api/v1/orgs/{orgId}/profile/location-sharing', at)));
  const pause = () => halt((at) => unwrap(api.POST('/api/v1/orgs/{orgId}/profile/location-sharing/pause', at)));
  const stop = () => halt((at) => unwrap(api.POST('/api/v1/orgs/{orgId}/profile/location-sharing/stop', at)));

  return {
    start, agree, resume, goOn, pause, stop, refresh,
    isGoing: going.isPending,
    isHalting: halting.isPending,
    /** A refusal of the device has its own explanation on the page. */
    error: halting.error ?? (going.error instanceof PositionError ? null : going.error),
  };
}
