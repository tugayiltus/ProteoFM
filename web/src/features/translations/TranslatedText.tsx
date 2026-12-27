import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { problemText } from '../../shell/problemText';
import { useOrgId } from '../assets/assets';
import { fieldsOf, readingKey, type TranslationItem } from './translations';

const NOT_APPROVED = 'translation.not_approved';
/** How often a page asks for a translation that is being made, in milliseconds. */
const ASK_AGAIN = 15_000;
/** The lines stay as they were written, and a long address does not widen the page. */
const WHITE_SPACE = { whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' } as const;

export interface Source {
  id: string;
  /** The texts as the page got them, by the names that the server gives them. */
  texts: Readonly<Record<string, string>>;
}

interface Props {
  kind: TranslationItem['kind'];
  source: Source;
  /** All sources of the list, so that the page asks only once. */
  all?: readonly Source[];
  /** What the page shows of the original here. Its title stands in the heading. */
  shown: string;
}

const isWaiting = ({ state, code }: TranslationItem) => state === 'Waiting' && code !== NOT_APPROVED;

/** A translation counts only for exactly the original that the page shows. After an error nobody knows whether it still holds. */
function useReading(kind: Props['kind'], source: Source, all: readonly Source[]) {
  const orgId = useOrgId();
  const { i18n: { language } } = useTranslation();
  const queryKey = readingKey(orgId, language, kind, all);
  const { data, error, fetchStatus } = useQuery({
    queryKey,
    queryFn: ({ signal }) => unwrap(api.POST('/api/v1/orgs/{orgId}/translations/read', {
      params: { path: { orgId } }, body: { items: all.map(({ id }) => ({ kind, id })), language }, signal,
    })),
    refetchInterval: ({ state }) => (state.data?.some(isWaiting) ? ASK_AGAIN : false),
  });
  const found = error || fetchStatus === 'paused' ? undefined : data?.find(({ id }) => id === source.id);
  const isSame = found && Object.entries(source.texts).every(([name, text]) => (found.original[name] ?? '') === text);
  return { orgId, queryKey, item: isSame ? found : undefined };
}

/** A text of somebody else in the language of the reader. The original can always be read. */
export function TranslatedText({ kind, source, all, shown }: Props) {
  const { t } = useTranslation();
  const client = useQueryClient();
  const [isOriginal, setIsOriginal] = useState(false);
  const { orgId, queryKey, item } = useReading(kind, source, all ?? [source]);
  const refresh = () => client.invalidateQueries({ queryKey });
  const retry = useMutation({
    mutationFn: async ({ translationId, version }: TranslationItem) => {
      if (!translationId || version === null) {
        throw new Error('This translation cannot be tried again.');
      }

      await sendOnce(['retry translation', orgId, translationId, version], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/translations/{translationId}/retry', {
          params: { path: { orgId, translationId } }, body: { version }, headers,
        }))
      ));
    },
    onSettled: refresh,
  });

  const { texts } = item ?? {};
  const isTranslated = texts && !isOriginal;
  return (
    <VStack gap={1}>
      {isTranslated
        ? fieldsOf(texts).map(({ name }) => <Text key={name} style={WHITE_SPACE}><span lang={item?.language}>{texts[name]}</span></Text>)
        : <Text style={WHITE_SPACE}><span lang={item?.sourceLanguage}>{source.texts[shown]}</span></Text>}
      {item && texts && (
        <HStack gap={2} wrap="wrap" vAlign="center">
          {isTranslated && <Text type="supporting">{t(item.state === 'Reviewed' ? 'translations.reviewed' : 'translations.machine')}</Text>}
          <Button
            label={t(isOriginal ? 'translations.showTranslation' : 'translations.showOriginal')} variant="ghost" size="sm"
            onClick={() => setIsOriginal(!isOriginal)}
          />
        </HStack>
      )}
      {item?.state === 'Waiting' && (
        <Text type="supporting">{t(isWaiting(item) ? 'translations.waiting' : 'translations.waitsForApproval')}</Text>
      )}
      {item?.state === 'Original' && item.code && <Text type="supporting">{problemText(t, item.code)}</Text>}
      {item?.state === 'Failed' && (
        <HStack gap={2} wrap="wrap" vAlign="center">
          <Text type="supporting">{t('translations.failed')}</Text>
          <Button label={t('common.retry')} variant="ghost" size="sm" isLoading={retry.isPending} onClick={() => retry.mutate(item)} />
        </HStack>
      )}
      <ProblemBanner error={retry.error} />
    </VStack>
  );
}
