import { MutationCache, QueryCache, QueryClient } from '@tanstack/react-query';
import { ApiError } from './client';

export const accountKey = ['account'] as const;
export const profileKey = ['profile'] as const;
export const entitlementKey = ['entitlement'] as const;

const SESSION_ENDED = new Set(['auth.required', 'auth.access_revoked']);
const FIRST_SERVER_ERROR = 500;
const RETRY_DELAY_MS = 500;

export const isSessionEnd = (error: unknown) => error instanceof ApiError && SESSION_ENDED.has(error.code);

/** A failure that can be over at the next try. */
export const isPassing = (error: unknown) =>
  error instanceof ApiError && (error.code === 'network' || error.status >= FIRST_SERVER_ERROR);

/** A request that finds no session signs the person out of the whole app. */
export function createQueryClient(): QueryClient {
  const onError = (error: unknown) => {
    if (isSessionEnd(error)) {
      client.setQueryData(accountKey, null);
    }

    // The trial has ended while the app was open. The notice above the pages must say so too.
    if (error instanceof ApiError && error.code === 'trial.ended') {
      void client.invalidateQueries({ queryKey: entitlementKey });
    }
  };
  const client = new QueryClient({
    queryCache: new QueryCache({ onError }),
    mutationCache: new MutationCache({ onError }),
    defaultOptions: {
      // Without a connection a question would wait in silence too, and its page would load for ever. It is asked again later.
      queries: { networkMode: 'always', refetchOnReconnect: true, retry: (count, error) => count < 1 && isPassing(error), retryDelay: RETRY_DELAY_MS },
      // Without a connection a change would wait in silence. It must fail at once, so that nobody takes it for saved.
      mutations: { networkMode: 'always' },
    },
  });
  return client;
}

const CONFLICTS = ['version.conflict', 'work_order.wrong_status', 'maintenance.wrong_state', 'finding.wrong_state', 'vendor_job.wrong_status', 'work_permit.wrong_state',
  'environment.already_decided', 'environment.already_recorded', 'environment.already_renewed', 'environment.draft_waits', 'environment.form_changed',
  'environment.has_file', 'machine_event.nothing_to_review', 'machine_alarm.ended', 'insight.decided'];

/** Somebody else has changed the same thing since it was read. */
export const isConflict = (error: unknown) => error instanceof ApiError && CONFLICTS.includes(error.code);
