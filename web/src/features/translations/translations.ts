import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';

export type TranslationSettings = components['schemas']['TranslationSettingsItem'];
export type Glossary = components['schemas']['Glossary'];
export type GlossaryTerm = components['schemas']['GlossaryTerm'];
export type TranslationItem = components['schemas']['TranslationItem'];

/** What the server accepts, so that nobody types more than that. */
export const LONGEST = { term: 200, address: 500, key: 500 } as const;
export const MOST_TERMS = 500;

const translationRoot = (orgId: string) => ['orgs', orgId, 'translations'] as const;
export const settingsKey = (orgId: string) => [...translationRoot(orgId), 'settings'] as const;
export const glossaryKey = (orgId: string) => [...translationRoot(orgId), 'glossary'] as const;

export function useTranslationSettings() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: settingsKey(orgId),
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/settings/translations', { params: { path: { orgId } }, signal })),
  });
}
