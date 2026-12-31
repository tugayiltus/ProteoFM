import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { useOrgId } from '../assets/assets';
import { readingKey, type TranslationItem } from './translations';

const NOT_APPROVED = 'translation.not_approved';
/** How often a page asks for a translation that is being made, in milliseconds. */
const ASK_AGAIN = 15_000;
/** The lines stay as they were written, and a long address does not widen the page. */
export const WHITE_SPACE = { whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' } as const;

export interface Source {
  id: string;
  /** The texts as the page got them, by the names that the server gives them. */
  texts: Readonly<Record<string, string>>;
}

/** The worker is making it. Otherwise a waiting translation waits for a person. */
export const isBeingMade = ({ state, code }: TranslationItem) => state === 'Waiting' && code !== NOT_APPROVED;

/** The translations of the sources, and none after an error: nobody knows whether they still hold. */
export function useReadings(kind: TranslationItem['kind'], sources: readonly Source[]) {
  const orgId = useOrgId();
  const { i18n: { language } } = useTranslation();
  const client = useQueryClient();
  const queryKey = readingKey(orgId, language, kind, sources);
  const { data, error, fetchStatus } = useQuery({
    queryKey,
    queryFn: ({ signal }) => unwrap(api.POST('/api/v1/orgs/{orgId}/translations/read', {
      params: { path: { orgId } }, body: { items: sources.map(({ id }) => ({ kind, id })), language }, signal,
    })),
    enabled: sources.length > 0,
    refetchInterval: ({ state }) => (state.data?.some(isBeingMade) ? ASK_AGAIN : false),
  });
  const retry = useMutation({
    mutationFn: async (failed: readonly TranslationItem[]) => {
      for (const { translationId, version } of failed) {
        if (!translationId || version === null) {
          throw new Error('This translation cannot be tried again.');
        }

        await sendOnce(['retry translation', orgId, translationId, version], (headers) => (
          unwrap(api.POST('/api/v1/orgs/{orgId}/translations/{translationId}/retry', {
            params: { path: { orgId, translationId } }, body: { version }, headers,
          }))
        ));
      }
    },
    onSettled: () => client.invalidateQueries({ queryKey }),
  });
  return { items: error || fetchStatus === 'paused' ? [] : data ?? [], retry };
}
