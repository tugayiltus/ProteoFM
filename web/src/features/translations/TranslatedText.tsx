import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { problemText } from '../../shell/problemText';
import { isBeingMade, useReadings, WHITE_SPACE, type Source } from './reading';
import { fieldsOf, type TranslationItem } from './translations';

interface Props {
  kind: TranslationItem['kind'];
  source: Source;
  /** All sources of the list, so that the page asks only once. */
  all?: readonly Source[];
  /** What the page shows of the original here. Its title stands in the heading. */
  shown: string;
  /** The page shows only this text, so its translation stands alone too. It names a row. */
  isName?: boolean;
}

/** A text of somebody else in the language of the reader. The original can always be read. */
export function TranslatedText({ kind, source, all, shown, isName = false }: Props) {
  const { t } = useTranslation();
  const [isOriginal, setIsOriginal] = useState(false);
  const { items, retry } = useReadings(kind, all ?? [source]);
  const found = items.find(({ id }) => id === source.id);
  // A translation counts only for exactly the original that the page shows.
  const isSame = found && Object.entries(source.texts).every(([name, text]) => (found.original[name] ?? '') === text);
  const item = isSame ? found : undefined;

  const { texts } = item ?? {};
  const isTranslated = texts && !isOriginal;
  const names = isName ? [shown] : fieldsOf(texts ?? {}).map(({ name }) => name);
  const weight = isName ? 'semibold' : 'normal';
  return (
    <VStack gap={1}>
      {isTranslated
        ? names.map((name) => <Text key={name} weight={weight} style={WHITE_SPACE}><span lang={item?.language}>{texts[name]}</span></Text>)
        : <Text weight={weight} style={WHITE_SPACE}><span lang={item?.sourceLanguage}>{source.texts[shown]}</span></Text>}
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
        <Text type="supporting">{t(isBeingMade(item) ? 'translations.waiting' : 'translations.waitsForApproval')}</Text>
      )}
      {item?.state === 'Original' && item.code && <Text type="supporting">{problemText(t, item.code)}</Text>}
      {item?.state === 'Failed' && (
        <HStack gap={2} wrap="wrap" vAlign="center">
          <Text type="supporting">{t('translations.failed')}</Text>
          <Button label={t('common.retry')} variant="ghost" size="sm" isLoading={retry.isPending} onClick={() => retry.mutate([item])} />
        </HStack>
      )}
      <ProblemBanner error={retry.error} />
    </VStack>
  );
}
