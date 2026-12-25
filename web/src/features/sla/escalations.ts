import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useSignedIn } from '../../shell/useSignedIn';

export type EscalationRuleSetItem = components['schemas']['EscalationRuleSetItem'];
export type EscalationRecipient = components['schemas']['EscalationRecipient'];

export const RECIPIENTS = ['Assignee', 'Planner', 'FacilityAdmin', 'OrgAdmin'] as const satisfies readonly EscalationRecipient[];

const MOST_PERCENT = 1000;

const ruleSets = (orgId: string) => ['escalationRuleSets', orgId];

/** The rules of the whole organization first, then those of single sites. */
export function useRuleSets() {
  const orgId = useSignedIn().organization.id;
  return useQuery({
    queryKey: ruleSets(orgId),
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/escalation-rule-sets', { params: { path: { orgId }, query }, signal }))
    )),
  });
}

export function useRefreshRuleSets() {
  const queries = useQueryClient();
  const orgId = useSignedIn().organization.id;
  return () => queries.invalidateQueries({ queryKey: ruleSets(orgId) });
}

/** Undefined for a text that is no whole percentage in the allowed range. */
export function readPercent(text: string): number | undefined {
  const percent = /^\d+$/.test(text.trim()) ? Number(text.trim()) : 0;
  return percent > 0 && percent <= MOST_PERCENT ? percent : undefined;
}
