import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { useOrgId } from '../assets/assets';

export type SecurityPerson = components['schemas']['SecurityPerson'];

/** Text that a person wrote keeps its lines and never makes the page wider. */
export const WRITTEN = { whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' } as const;

/** Patrols, incidents, handovers and visitors hang together: a handover shows incidents, and a report counts them all. */
export const securityRoot = (orgId: string) => ['security', orgId] as const;

/** Changes something. Each step counts once, also when it is sent again after a lost connection. */
export function useSecuritySteps() {
  const orgId = useOrgId();
  const client = useQueryClient();
  const refresh = () => client.invalidateQueries({ queryKey: securityRoot(orgId) });
  /** Without an answer the first try had arrived, and the lists show what it did. */
  const step = async <T>(content: readonly unknown[], post: (headers: Record<string, string>) => Promise<T>): Promise<T | null> => {
    let answer: T | null = null;
    await sendOnce([orgId, ...content], async (headers) => {
      answer = await post(headers);
    });
    await refresh();
    return answer;
  };
  return { orgId, refresh, step };
}

/** The members of a site who can take over a shift or receive a visitor. */
export function useSecurityPeople(site: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...securityRoot(orgId), 'people', site],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/security/people', { params: { path: { orgId }, query: { facilityId: site } }, signal })),
    enabled: site !== '',
  });
}
