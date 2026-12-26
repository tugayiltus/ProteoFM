import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { isLocale, type Locale } from '../../i18n';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { typeName } from '../workCatalog/workCatalog';
import type { BusinessSector } from './procedures';

type Schemas = components['schemas'];

export type ReadyForm = Schemas['GalleryItem'];
export type ReadyFormDetail = Schemas['GalleryDetail'];

export const READY_FORMS_ADDRESS = '/ready-forms';
export const readyFormPath = (code: string) => `${READY_FORMS_ADDRESS}/${encodeURIComponent(code)}`;
/** The page of one ready form. The language stands in the address, so that a shared link shows the same texts. */
export const readyFormAddress = (code: string, language: string) => `${readyFormPath(code)}?${new URLSearchParams({ language })}`;

/** The language of the address, or else the one of the interface. */
export const languageOf = (text: string | null, own: string): Locale => [text, own].find(isLocale) ?? 'en';

/** The largest page that the server gives. */
export const LARGEST_PAGE = 100;
/** More suggestions would push the rest of the form away. */
const SUGGESTIONS = 3;
/** The server suggests nothing for shorter words. */
const SHORTEST_WORD = 3;

export interface ReadyFormFilter {
  search: string;
  sector: BusinessSector | null;
  subSector: string | null;
  equipmentKind: string | null;
  workKind: string | null;
  language: Locale;
  page: number;
}

const readyForms = (orgId: string) => ['orgs', orgId, 'ready-forms'] as const;

interface Query {
  search?: string;
  suggestFor?: string;
  sector?: BusinessSector;
  subSector?: string;
  equipmentKind?: string;
  workKind?: string;
  language: Locale;
  page: number;
  pageSize: number;
}

function useList(query: Query, { isNeeded = true, keepsLast = true } = {}) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...readyForms(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/procedure-gallery', { params: { path: { orgId }, query }, signal })),
    ...(keepsLast && { placeholderData: keepPreviousData }),
    enabled: isNeeded,
  });
}

export const useReadyForms = ({ search, sector, subSector, equipmentKind, workKind, language, page }: ReadyFormFilter) => useList({
  ...(search.trim() && { search: search.trim() }),
  ...(sector && { sector }),
  ...(subSector && { subSector }),
  ...(equipmentKind && { equipmentKind }),
  ...(workKind && { workKind }),
  language,
  page,
  pageSize: PAGE_SIZE,
});

/** The ready forms that fit a title, the best match first. Those of the last title would be wrong under a new one. */
export function useSuggestions(title: string, language: Locale) {
  const suggestFor = title.trim();
  const isLongEnough = suggestFor.length >= SHORTEST_WORD;
  const { data, error } = useList({ suggestFor, language, page: 1, pageSize: SUGGESTIONS }, { isNeeded: isLongEnough, keepsLast: false });
  return { forms: (isLongEnough && data?.items) || [], total: data?.total ?? 0, error: isLongEnough ? error : null };
}

type Mark = 'subSector' | 'equipmentKind' | 'workKind';

/**
 * The marks that the ready forms have, as options of a filter. The server has no list of them, so they come from the forms.
 * A mark of the address that is not among them stays an option, so that the person sees it and can take it away.
 * With more forms than one page holds, the options are not complete.
 */
export function useMarks(language: Locale, t: TFunction) {
  const { data } = useList({ language, page: 1, pageSize: LARGEST_PAGE });
  const optionsOf = (mark: Mark, chosen: string | null) => {
    const names = new Map(data?.items.map((form) => (
      mark === 'workKind' ? [form.workKind, typeName(t, { key: form.workKind, name: null })] as const : [form[mark].key, form[mark].name] as const
    )));
    if (chosen && !names.has(chosen)) {
      names.set(chosen, chosen);
    }

    return [...names].map(([value, label]) => ({ value, label })).sort((one, other) => one.label.localeCompare(other.label, language));
  };
  return { optionsOf, isIncomplete: (data?.total ?? 0) > LARGEST_PAGE };
}

/** One ready form in one language. While another language is on its way, the texts of the last one stay. */
export function useReadyForm(code: string, language: Locale) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...readyForms(orgId), 'one', code, language],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/procedure-gallery/{code}', {
      params: { path: { orgId, code }, query: { language } }, signal,
    })),
    placeholderData: (last) => (last?.form.code === code ? last : undefined),
  });
}

/** Reads the ready forms again, in every language that was shown. */
export function useRefreshReadyForms() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: readyForms(orgId) });
}
