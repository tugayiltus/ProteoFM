import { useQuery } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { isLocale } from '../../i18n';
import { useOrgId } from '../assets/assets';

export type TranslationSettings = components['schemas']['TranslationSettingsItem'];
export type Glossary = components['schemas']['Glossary'];
export type GlossaryTerm = components['schemas']['GlossaryTerm'];
export type TranslationItem = components['schemas']['TranslationItem'];

/** What the server accepts, so that nobody types more than that. */
export const LONGEST = { term: 200, address: 500, key: 500, text: 8000 } as const;
export const MOST_TERMS = 500;
/** The server lists the oldest ones up to this number. */
export const MOST_REVIEWS = 100;

export const languageName = (t: TFunction, language: string) => (isLocale(language) ? t(`language.${language}`) : language);

/** The fields of a text as a person reads them. Those that are not named here follow, and they are options. */
const FIELDS = ['name', 'title', 'label', 'text', 'solution', 'description', 'instructions', 'note'] as const;
type Field = typeof FIELDS[number];
const isField = (name: string): name is Field => (FIELDS as readonly string[]).includes(name);

/** The names of the fields that a text has, with the number of an option. */
export function fieldsOf(original: Readonly<Record<string, string>>): { name: string; field: Field | null; number: number }[] {
  const options = Object.keys(original).filter((name) => !isField(name));
  return [
    ...FIELDS.filter((name) => name in original).map((name) => ({ name, field: name, number: 0 })),
    ...options.map((name, index) => ({ name, field: null, number: index + 1 })),
  ];
}

const translationRoot = (orgId: string) => ['orgs', orgId, 'translations'] as const;
export const settingsKey = (orgId: string) => [...translationRoot(orgId), 'settings'] as const;
export const glossaryKey = (orgId: string) => [...translationRoot(orgId), 'glossary'] as const;
export const reviewKey = (orgId: string) => [...translationRoot(orgId), 'review'] as const;
/** The texts belong to the key, so a page with a changed original asks again. */
export const readingKey = (orgId: string, language: string, kind: TranslationItem['kind'], sources: readonly object[]) => (
  [...translationRoot(orgId), 'read', language, kind, sources] as const
);

export function useTranslationSettings() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: settingsKey(orgId),
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/settings/translations', { params: { path: { orgId } }, signal })),
  });
}
