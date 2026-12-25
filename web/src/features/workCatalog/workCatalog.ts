import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE, type StateFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';

export type RequestCategoryItem = components['schemas']['RequestCategoryItem'];
export type WorkTypeItem = components['schemas']['WorkTypeItem'];
export type WorkPriority = components['schemas']['WorkPriority'];

/** From the least urgent to the most urgent. */
export const PRIORITIES = ['None', 'Low', 'Medium', 'High', 'VeryHigh'] as const satisfies readonly WorkPriority[];

const SYSTEM_TYPES = [
  'preventive', 'corrective', 'predictive', 'calibration', 'inspection', 'compliance', 'emergency', 'service_request',
] as const;

interface Filter { search: string; state: StateFilter; page: number }

const categories = (orgId: string) => ['orgs', orgId, 'request-categories'] as const;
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

export function useWorkTypes({ search, state, page }: Filter) {
  const { t, i18n } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const text = search.trim();
  const inLanguage = (value: string) => value.toLocaleLowerCase(i18n.language);
  // The server does not know the translated names, so it gets the keys of those that match.
  const key = SYSTEM_TYPES.filter((one) => inLanguage(t(`workTypes.system.${one}`)).includes(inLanguage(text)));
  const query = { ...(text && { search: text, key }), ...(state && { active: state === 'active' }), page, pageSize: PAGE_SIZE };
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

export function useRefreshWorkTypes() {
  const orgId = useSignedIn().organization.id;
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: types(orgId) });
}
