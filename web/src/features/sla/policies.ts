import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useSignedIn } from '../../shell/useSignedIn';

export type PolicyItem = components['schemas']['PolicyItem'];
type HoldReason = components['schemas']['HoldReason'];

export const HOLD_REASONS = ['Parts', 'Access', 'Vendor', 'Approval', 'Other'] as const satisfies readonly HoldReason[];

const MINUTES_OF_HOUR = 60;
const DURATION = /^(\d{1,4}):([0-5]\d)$/;

const policies = (orgId: string) => ['policies', orgId];

/** Every version of every policy, those of the whole organization first, the newest before the older ones. */
export function usePolicies() {
  const orgId = useSignedIn().organization.id;
  return useQuery({
    queryKey: policies(orgId),
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/sla/policies', { params: { path: { orgId }, query }, signal }))
    )),
  });
}

export function useRefreshPolicies() {
  const queries = useQueryClient();
  const orgId = useSignedIn().organization.id;
  return () => queries.invalidateQueries({ queryKey: policies(orgId) });
}

/** Hours and minutes, such as 4:30. A day of work has no fixed length, so days are not used. */
export function writeDuration(minutes: number | null): string {
  return minutes === null ? '' : `${Math.floor(minutes / MINUTES_OF_HOUR)}:${String(minutes % MINUTES_OF_HOUR).padStart(2, '0')}`;
}

/** Null for an empty text, undefined for a text that is no duration. */
export function readDuration(text: string): number | null | undefined {
  if (text.trim() === '') {
    return null;
  }

  const [, hours, minutes] = DURATION.exec(text.trim()) ?? [];
  const total = Number(hours) * MINUTES_OF_HOUR + Number(minutes);
  return total > 0 ? total : undefined;
}
