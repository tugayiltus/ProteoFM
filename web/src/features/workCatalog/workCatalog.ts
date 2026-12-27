import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { useCallback } from 'react';
import { useTranslation } from 'react-i18next';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE, type StateFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';

export type RequestCategoryItem = components['schemas']['RequestCategoryItem'];
export type ClosureCodeItem = components['schemas']['ClosureCodeItem'];
export type WorkTypeItem = components['schemas']['WorkTypeItem'];
export type WorkPriority = components['schemas']['WorkPriority'];

/** From the least urgent to the most urgent. */
export const PRIORITIES = ['None', 'Low', 'Medium', 'High', 'VeryHigh'] as const satisfies readonly WorkPriority[];

const SYSTEM_TYPES = [
  'preventive', 'corrective', 'predictive', 'calibration', 'inspection', 'compliance', 'emergency', 'service_request',
  'project_task', 'order_task', 'general', 'downtime', 'condition_monitoring', 'safety_incident', 'periodic',
] as const;

interface Filter { search: string; state: StateFilter; page: number }

const categories = (orgId: string) => ['orgs', orgId, 'request-categories'] as const;
const closureCodes = (orgId: string) => ['orgs', orgId, 'closure-codes'] as const;
const types = (orgId: string) => ['orgs', orgId, 'work-types'] as const;

/** The name of a type: a built-in one is translated, the others have a name of their own. */
export function typeName(t: TFunction, { key, name }: Pick<WorkTypeItem, 'key' | 'name'>) {
  const known = SYSTEM_TYPES.find((one) => one === key);
  return known ? t(`workTypes.system.${known}`) : name ?? key ?? '';
}

export function useRequestCategories({ search, state, page }: Filter) {
  const orgId = useSignedIn().organization.id;
  const query = { ...(search.trim() && { search: search.trim() }), ...(state && { active: state === 'active' }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...categories(orgId), query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/request-categories', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useClosureCodes({ search, state, page }: Filter) {
  const orgId = useSignedIn().organization.id;
  const query = { ...(search.trim() && { search: search.trim() }), ...(state && { active: state === 'active' }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...closureCodes(orgId), query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/closure-codes', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** Every closure code that finished work can get. */
export function useActiveClosureCodes() {
  const orgId = useSignedIn().organization.id;
  return useQuery({
    queryKey: [...closureCodes(orgId), 'active'],
    queryFn: ({ signal }) => readAll((page) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/closure-codes', { params: { path: { orgId }, query: { active: true, ...page } }, signal }))
    )),
  });
}

/** Every category, also the inactive ones, for a filter. The address of the page holds only the id, so the choice needs them all. */
export function useAllRequestCategories(isNeeded = true) {
  const orgId = useSignedIn().organization.id;
  return useQuery({
    queryKey: [...categories(orgId), 'all'],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/request-categories', { params: { path: { orgId }, query }, signal }))
    )),
    enabled: isNeeded,
  });
}

/**
 * The types whose published field rules do not fit any more. It belongs to the categories, because a change of a category can bring a
 * contradiction and take it away.
 */
export function useFieldRuleConflicts() {
  const orgId = useSignedIn().organization.id;
  return useQuery({
    queryKey: [...categories(orgId), 'field-rule-conflicts'],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/field-rules/conflicts', { params: { path: { orgId } }, signal })),
  });
}

/** Turns a search text into the question for work types. The server does not know the translated names, so it gets the keys of those that match. */
export function useTypeSearch() {
  const { t, i18n } = useTranslation();
  return useCallback((search: string) => {
    const text = search.trim();
    const inLanguage = (value: string) => value.toLocaleLowerCase(i18n.language);
    const key = SYSTEM_TYPES.filter((one) => inLanguage(t(`workTypes.system.${one}`)).includes(inLanguage(text)));
    return text ? { search: text, key } : {};
  }, [t, i18n.language]);
}

/** Every type, also the ones out of use, because older work still has them. */
export function useAllWorkTypes(isNeeded: boolean) {
  const orgId = useSignedIn().organization.id;
  return useQuery({
    queryKey: [...types(orgId), 'all'],
    queryFn: ({ signal }) => readAll((query) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-types', { params: { path: { orgId }, query }, signal }))),
    enabled: isNeeded,
  });
}

export function useWorkTypes({ search, state, page }: Filter) {
  const searchTypes = useTypeSearch();
  const orgId = useSignedIn().organization.id;
  const query = { ...searchTypes(search), ...(state && { active: state === 'active' }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...types(orgId), query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-types', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useRefreshRequestCategories() {
  const orgId = useSignedIn().organization.id;
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: categories(orgId) });
}

export function useRefreshClosureCodes() {
  const orgId = useSignedIn().organization.id;
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: closureCodes(orgId) });
}

export function useRefreshWorkTypes() {
  const orgId = useSignedIn().organization.id;
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: types(orgId) });
}
