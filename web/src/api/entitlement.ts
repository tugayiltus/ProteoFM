import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from './client';
import { entitlementKey } from './queries';
import type { components } from './schema';

export type Entitlement = components['schemas']['Entitlement'];

const MINUTE_MS = 60_000;

/** What the trial of the organization allows now, and until when. The server also says who may change something about it. */
export const useEntitlement = (orgId: string) => useQuery({
  queryKey: [...entitlementKey, orgId],
  queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/entitlement', { params: { path: { orgId } } })),
  // A page that stays open must notice the end, also when nobody changes anything on it.
  refetchInterval: ({ state }) => (state.data?.state === 'Running' ? MINUTE_MS : false),
});

/** Whether this installation offers trials. If not, nothing about them is shown. */
export const isTrialOffered = (entitlement: Entitlement | undefined) =>
  entitlement !== undefined && entitlement.state !== 'NotOffered';

/** Whether people have to know about the trial on every page: while it runs, and when only reading is left. */
export const hasTrialNotice = (entitlement: Entitlement | undefined): entitlement is Entitlement =>
  entitlement?.state === 'Running' || (entitlement?.state === 'Ended' && !entitlement.canWrite);
