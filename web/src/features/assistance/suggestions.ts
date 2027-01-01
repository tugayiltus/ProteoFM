import type { BadgeProps } from '@astryxdesign/core/Badge';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { LOCALES } from '../../i18n';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { oneOf, useOrgId } from '../assets/assets';
import { useRefreshFindings } from '../findings/findings';
import { PRIORITIES } from '../workCatalog/workCatalog';
import { useRefreshWorkOrders, workOrderAddress } from '../workOrders/workOrders';

type Schemas = components['schemas'];

export type SuggestionItem = Schemas['SuggestionItem'];
export type SuggestionListItem = Schemas['SuggestionListItem'];
export type SuggestionKind = Schemas['SuggestionKind'];
type SuggestionState = Schemas['SuggestionState'];
type NewSuggestion = Schemas['NewSuggestion'];
export type SuggestionChange = Schemas['SuggestionChange'];
export type SuggestionPreviewItem = Schemas['SuggestionPreview'];

export const SUGGESTIONS_ADDRESS = '/suggestions';
export const suggestionAddress = (id: string) => `${SUGGESTIONS_ADDRESS}/${id}`;
export const STATES: readonly SuggestionState[] = ['Open', 'Approved', 'Rejected'];
export const STATE_TONES: Readonly<Record<SuggestionState, BadgeProps['variant']>> = { Open: 'warning', Approved: 'success', Rejected: 'neutral' };

/** The time to the next reading in milliseconds, as long as the machine still drafts. */
const DRAFTING_PAUSE = 3000;

const suggestionRoot = (orgId: string) => ['orgs', orgId, 'suggestions'] as const;

export function useSuggestions(state: SuggestionState | null, page: number) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...suggestionRoot(orgId), 'list', state, page],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/suggestions', {
      params: { path: { orgId }, query: { ...(state && { state }), page, pageSize: PAGE_SIZE } }, signal,
    })),
    placeholderData: keepPreviousData,
  });
}

export function useSuggestion(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...suggestionRoot(orgId), 'one', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/suggestions/{id}', { params: { path: { orgId, id } }, signal })),
    refetchInterval: ({ state }) => (state.data?.draft === 'Waiting' ? DRAFTING_PAUSE : false),
  });
}

/** What would probably happen after the approval. Every correction makes a new version, and a new answer. */
export function useSuggestionPreview({ id, version, draft }: SuggestionItem) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...suggestionRoot(orgId), 'preview', id, version, draft],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/suggestions/{id}/preview', { params: { path: { orgId, id } }, signal })),
  });
}

/** Approved work shows in the lists of work, and at the finding that it corrects. */
export function useRefreshSuggestions() {
  const orgId = useOrgId();
  const client = useQueryClient();
  const refreshWork = useRefreshWorkOrders();
  const refreshFindings = useRefreshFindings();
  return () => Promise.all([client.invalidateQueries({ queryKey: suggestionRoot(orgId) }), refreshWork(), refreshFindings()]);
}

/** Starts a suggestion and opens it. A source that has work already leads to that work. */
export function useStartSuggestion() {
  const orgId = useOrgId();
  const { i18n } = useTranslation();
  const navigate = useNavigate();
  const refresh = useRefreshSuggestions();
  const language = LOCALES.find((locale) => locale === i18n.language) ?? LOCALES[0];
  return async (source: Omit<NewSuggestion, 'language'>, options?: { replace: boolean }) => {
    // After a repeated try the server only says that the suggestion is there. The list shows it then.
    let address = SUGGESTIONS_ADDRESS;
    await sendOnce([orgId, 'suggestion', source], async (headers) => {
      const started = await unwrap(api.POST('/api/v1/orgs/{orgId}/suggestions', {
        params: { path: { orgId } }, headers, body: { ...source, language },
      }));
      address = 'state' in started ? suggestionAddress(started.id) : workOrderAddress(started.id);
    });
    await refresh();
    await navigate(address, options);
  };
}

/** Asks for a draft of the work that a finding or an alarm needs. */
export function useSuggestFrom(kind: 'Finding' | 'Measurement') {
  const start = useStartSuggestion();
  return useMutation({ mutationFn: (sourceId: string) => start({ kind, sourceId }) });
}

const priorityOf = (value: string | null) => oneOf(PRIORITIES, value);

/** Every field of a suggestion as the server takes it. A field that is left out would be emptied. */
export function changeOf({ version, fields, isAssetDecided }: SuggestionItem): SuggestionChange {
  const value = (name: string) => fields.find((field) => field.name === name)?.value ?? null;
  const estimate = value('estimateMinutes');
  return {
    version, title: value('title'), workTypeId: value('workTypeId'), categoryId: value('categoryId'), priority: priorityOf(value('priority')),
    summary: value('summary'), symptom: value('symptom'), steps: value('steps'), assetId: value('assetId'), locationId: value('locationId'),
    departmentId: value('departmentId'), estimateMinutes: estimate === null ? null : Number(estimate), dueAt: value('dueAt'), isAssetDecided,
  };
}

/** Sends the corrected fields. Whatever the answer is, the page reads the suggestion again. */
export function useChangeSuggestion(id: string) {
  const orgId = useOrgId();
  const refresh = useRefreshSuggestions();
  return async (change: SuggestionChange) => {
    try {
      await sendOnce([orgId, id, 'change', change], (headers) => (
        unwrap(api.PUT('/api/v1/orgs/{orgId}/suggestions/{id}', { params: { path: { orgId, id } }, headers, body: change }))
      ));
    } finally {
      await refresh();
    }
  };
}
