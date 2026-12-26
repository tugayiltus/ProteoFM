import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError, api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { allFields, isOfType, type FormDefinition } from '../requestCatalog/form';

type Schemas = components['schemas'];
export type Rule = Schemas['RoutingRule'];
export type RuleAnswer = Schemas['RoutingAnswer'];
export type RoutingDraft = Schemas['RequestRoutingDraft'];
export type RoutingSample = Schemas['RoutingSample'];

export const ROUTING_ADDRESS = '/admin/request-routing';
export const ROUTING_PREVIEW_ADDRESS = `${ROUTING_ADDRESS}/preview`;
export const routingVersionAddress = (number: number) => `${ROUTING_ADDRESS}/versions/${number}`;

/** The limits of the server. */
export const MAX_RULES = 200;
export const MAX_ANSWERS = 5;
export const MAX_APPROVERS = 5;

const PATH = '/api/v1/orgs/{orgId}/request-routing';
const root = (orgId: string) => ['orgs', orgId, 'request-routing'] as const;

/** Reads the draft each time it is asked for, because an old one leads to a conflict. */
export function useReadRouting() {
  const orgId = useOrgId();
  return () => unwrap(api.GET(PATH, { params: { path: { orgId } } }));
}

export function useRouting(isNeeded = true) {
  const orgId = useOrgId();
  const read = useReadRouting();
  return useQuery({ queryKey: [...root(orgId), 'draft'], queryFn: read, enabled: isNeeded });
}

export function useRoutingChanges() {
  const orgId = useOrgId();
  const client = useQueryClient();
  const params = { path: { orgId } };
  return {
    save: (version: number, rules: Rule[]) => unwrap(api.PUT(PATH, { params, body: { version, rules } })),
    publish: (version: number) => unwrap(api.POST(`${PATH}/publish`, { params, body: { version } })),
    refresh: () => client.invalidateQueries({ queryKey: root(orgId) }),
  };
}

export function useRoutingVersions(page: number) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'versions', page],
    queryFn: () => unwrap(api.GET(`${PATH}/versions`, { params: { path: { orgId }, query: { page, pageSize: PAGE_SIZE } } })),
    placeholderData: keepPreviousData,
  });
}

/** One published version. It never changes, so it is read once. */
export function useRoutingVersion(number: number) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'version', number],
    queryFn: () => unwrap(api.GET(`${PATH}/versions/{number}`, { params: { path: { orgId, number } } })),
    staleTime: Infinity,
  });
}

/** Asks which rule a request would get. The rules can change between two questions, so no answer is kept. */
export function useRoutingPreview(sample: RoutingSample | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'preview', sample],
    queryFn: () => unwrap(api.POST(`${PATH}/preview`, { params: { path: { orgId } }, body: sample ?? { facilityId: '', categoryId: '' } })),
    enabled: sample !== null,
    gcTime: 0,
  });
}

export const newRule = (order: number): Rule => ({
  id: crypto.randomUUID(),
  name: '',
  order,
  conditions: { facilityId: null, categoryId: null, definitionId: null, assetId: null, departmentId: null, answers: [] },
  result: { target: { assigneeId: null, teamId: null, departmentId: null }, estimateMinutes: null, approvers: [] },
});

/** The rules in the order that decides between two of the same rank. */
export const inOrder = (rules: readonly Rule[]) => [...rules].sort((one, other) => one.order - other.order);

/** The content of rules, however the server leaves out what is empty. */
export const textOf = (rules: readonly Rule[]) => JSON.stringify(inOrder(rules).map(({ id, name, order, conditions, result }) => [
  id, name, order, conditions.facilityId ?? null, conditions.categoryId ?? null, conditions.definitionId ?? null, conditions.assetId ?? null,
  conditions.departmentId ?? null, (conditions.answers ?? []).map(({ fieldId, optionId, yes }) => [fieldId, optionId ?? null, yes ?? null]),
  result.target.assigneeId, result.target.teamId, result.target.departmentId, result.estimateMinutes ?? null,
  (result.approvers ?? []).map(({ approverId, allowedMinutes }) => [approverId, allowedMinutes ?? null]),
]));

/** After a move each rule has a place of its own. */
export const renumbered = (rules: readonly Rule[]) => rules.map((rule, index) => ({ ...rule, order: index + 1 }));

/** How many conditions a rule has. The rule with more of them goes first. */
export function rankOf({ conditions: { answers, ...others } }: Rule) {
  return Object.values(others).filter((value) => value !== null && value !== undefined).length + (answers ?? []).length;
}

/** The questions of a form that a rule can ask for: a choice, or yes and no. */
export const askableFields = (definition: FormDefinition) => (
  allFields(definition).filter((field) => isOfType(field, 'singleChoice', 'multipleChoice', 'yesNo', 'checkbox'))
);

/** The faults of one rule by the name of the field. */
export type RuleFaults = Readonly<Record<string, string>>;
export type Faults = Readonly<Record<string, RuleFaults>>;

const RULE_FIELD = /^rules\.([^.]+)(?:\.(.+))?$/;
const CONTRADICTION = 'request_routing.contradiction';

/** What the server has found, at the rule and the field where it belongs. */
export function faultsOf(error: unknown): Faults {
  const found: Record<string, Record<string, string>> = {};
  for (const [name, codes] of Object.entries(error instanceof ApiError ? error.fields : {})) {
    const [, rule, field] = RULE_FIELD.exec(name) ?? [];
    if (rule && field) {
      found[rule] = { ...found[rule], [field]: codes[0] ?? '' };
    }
  }

  return found;
}

/** The two rules that contradict each other. */
export const contradictionOf = (error: unknown) => (
  error instanceof ApiError && error.code === CONTRADICTION
    ? Object.keys(error.fields).flatMap((name) => RULE_FIELD.exec(name)?.[1] ?? [])
    : []
);
