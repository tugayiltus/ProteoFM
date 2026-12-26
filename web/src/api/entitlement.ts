import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect } from 'react';
import { api, unwrap } from './client';
import { entitlementKey } from './queries';
import type { components } from './schema';

export type Entitlement = components['schemas']['Entitlement'];

/** The clock of the server may be a little behind this one. */
const AFTER_THE_END_MS = 5000;
/** A browser fires a timer with a longer time at once. */
const LONGEST_TIMER_MS = 2 ** 31 - 1;

/** What the trial of the organization allows now, and until when. The server also says who may change something about it. */
export const useEntitlement = (orgId: string) => useQuery({
  queryKey: [...entitlementKey, orgId],
  queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/entitlement', { params: { path: { orgId } } })),
});

/**
 * A page that stays open must notice the end of the trial, also when nobody changes anything on it. The state is read again
 * one time, shortly after the known end. Every request keeps the session alive, so there is none by the clock before that.
 * TanStack Query reads the state too when somebody comes back to the window.
 */
export function useReadAtTrialEnd(orgId: string, entitlement: Entitlement | undefined) {
  const client = useQueryClient();
  const endsAt = entitlement?.state === 'Running' ? entitlement.endsAt : null;
  useEffect(() => {
    if (!endsAt) {
      return undefined;
    }

    const readAt = Date.parse(endsAt) + AFTER_THE_END_MS;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const wait = () => {
      const left = readAt - Date.now();
      if (left > 0) {
        timer = setTimeout(wait, Math.min(left, LONGEST_TIMER_MS));
      } else {
        void client.invalidateQueries({ queryKey: [...entitlementKey, orgId] });
      }
    };
    wait();
    return () => clearTimeout(timer);
  }, [client, endsAt, orgId]);
}

/** Whether this installation offers trials. If not, nothing about them is shown. */
export const isTrialOffered = (entitlement: Entitlement | undefined) =>
  entitlement !== undefined && entitlement.state !== 'NotOffered';

/** Whether people have to know about the trial on every page: while it runs, and when only reading is left. */
export const hasTrialNotice = (entitlement: Entitlement | undefined): entitlement is Entitlement =>
  entitlement?.state === 'Running' || (entitlement?.state === 'Ended' && !entitlement.canWrite);
