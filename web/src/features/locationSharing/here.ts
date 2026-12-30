import { skipToken, useQuery, type QueryClient } from '@tanstack/react-query';
import type { PositionProblem } from '../fieldRules/position';
import { ownSharingQuery } from './sharing';

/**
 * What this open page does. It lives in memory only and never holds a position. After a new start of the app nothing is sent until the
 * person says so again.
 */
export interface Here {
  /** The session for which the person pressed a button on this page. */
  sessionId: string | null;
  /** Why the device gives no position. */
  problem: PositionProblem | null;
  /** The code with which the server refused the last position. */
  refusal: string | null;
  /** Whether the last position did not arrive. It is gone, and the next one is a new one. */
  isLate: boolean;
}

const NOTHING: Here = { sessionId: null, problem: null, refusal: null, isLate: false };

const hereKey = (orgId: string) => ['sharing-here', orgId] as const;

export const changeHere = (client: QueryClient, orgId: string, change: Partial<Here>) =>
  client.setQueryData<Here>(hereKey(orgId), (here) => ({ ...(here ?? NOTHING), ...change }));

/** What this page does, and whether it sends positions at the moment. The server has the last word on the session. */
export function useSharingHere(orgId: string) {
  const { data: here = NOTHING } = useQuery<Here>({ queryKey: hereKey(orgId), queryFn: skipToken, gcTime: Infinity });
  // The page of the person reads this. Whoever never opens it causes no request.
  const { data: state } = useQuery({ ...ownSharingQuery(orgId), enabled: false });
  const session = state?.session ?? null;
  const terms = state?.policy.terms ?? null;
  const isSending = session !== null && terms !== null && session.id === here.sessionId
    && session.isThisDevice && !session.isPaused && !session.needsConsent;
  return { here, session, terms, isSending };
}
