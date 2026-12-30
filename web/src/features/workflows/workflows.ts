import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import { accountKey } from '../../api/queries';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import type { WorkOrderStatus } from '../workOrders/workOrders';

type Schemas = components['schemas'];
export type AutomationRule = Schemas['AutomationRuleItem'];
export type RuleDefinition = Schemas['RuleDefinition'];
export type RuleTrial = Schemas['RuleTrial'];
export type RoleProfile = Schemas['RoleProfileItem'];
export type StatusNames = Schemas['StatusNames'];

export const WORKFLOWS_ADDRESS = '/admin/workflows';
export const ruleAddress = (id: string) => `${WORKFLOWS_ADDRESS}/${id}`;

export const TRIGGERS = ['WorkCreated', 'StatusChanged'] as const satisfies readonly Schemas['RuleTrigger'][];
export const ACTIONS = ['Assign', 'Notify', 'FollowUp'] as const satisfies readonly Schemas['RuleActionKind'][];

const RULES = '/api/v1/orgs/{orgId}/automation-rules';
const PROFILES = '/api/v1/orgs/{orgId}/role-profiles';
const rules = (orgId: string) => ['orgs', orgId, 'automation-rules'] as const;
const profiles = (orgId: string) => ['orgs', orgId, 'role-profiles'] as const;

export function useRules() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...rules(orgId), 'list'],
    queryFn: ({ signal }) => unwrap(api.GET(RULES, { params: { path: { orgId } }, signal })),
  });
}

export function useRule(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...rules(orgId), id],
    queryFn: ({ signal }) => unwrap(api.GET(`${RULES}/{id}`, { params: { path: { orgId, id } }, signal })),
  });
}

/** The published versions, the newest first. */
export function useRuleVersions(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...rules(orgId), id, 'versions'],
    queryFn: ({ signal }) => unwrap(api.GET(`${RULES}/{id}/versions`, { params: { path: { orgId, id } }, signal })),
  });
}

export function useRuleRuns(id: string, page: number) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...rules(orgId), id, 'runs', page],
    queryFn: ({ signal }) => unwrap(api.GET(`${RULES}/{id}/runs`, { params: { path: { orgId, id }, query: { page, pageSize: PAGE_SIZE } }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useRuleChanges() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return {
    add: (name: string, definition: RuleDefinition) => unwrap(api.POST(RULES, { params: { path: { orgId } }, body: { name, definition } })),
    change: ({ id, version }: AutomationRule, name: string, definition: RuleDefinition) => (
      unwrap(api.PUT(`${RULES}/{id}`, { params: { path: { orgId, id } }, body: { name, definition, version } }))
    ),
    /** Writes nothing. It only asks what the rule would do now. */
    simulate: (definition: RuleDefinition) => unwrap(api.POST(`${RULES}/simulate`, { params: { path: { orgId } }, body: { definition } })),
    publish: ({ id, version }: AutomationRule) => unwrap(api.POST(`${RULES}/{id}/publish`, { params: { path: { orgId, id } }, body: { version } })),
    disable: ({ id, version }: AutomationRule) => unwrap(api.POST(`${RULES}/{id}/disable`, { params: { path: { orgId, id } }, body: { version } })),
    refresh: () => client.invalidateQueries({ queryKey: rules(orgId) }),
  };
}

/** The own roles, and the permissions from which the person may make one. */
export function useRoleProfiles() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: profiles(orgId),
    queryFn: ({ signal }) => unwrap(api.GET(PROFILES, { params: { path: { orgId } }, signal })),
  });
}

export function useRefreshRoleProfiles() {
  const orgId = useOrgId();
  const client = useQueryClient();
  // A name stands in the list of members, and the person can hold the role too.
  return () => Promise.all([
    client.invalidateQueries({ queryKey: profiles(orgId) }),
    client.invalidateQueries({ queryKey: ['orgs', orgId, 'members'] }),
    client.invalidateQueries({ queryKey: accountKey }),
  ]);
}

/** The own names come with the account, because almost every page shows a state. */
export function useStatusNameChanges() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return {
    set: (status: WorkOrderStatus, names: Record<string, string>) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/status-names/{status}', { params: { path: { orgId, status } }, body: { names } }))
    ),
    refresh: () => client.invalidateQueries({ queryKey: accountKey }),
  };
}
