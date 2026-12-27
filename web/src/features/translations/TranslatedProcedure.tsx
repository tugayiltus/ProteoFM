import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { problemText } from '../../shell/problemText';
import { ProcedureReading, type ReadPart } from '../procedures/ProcedureReading';
import { isBeingMade, useReadings, WHITE_SPACE } from './reading';

interface Props {
  version: components['schemas']['PublishedProcedureDetail'];
}

/**
 * A published procedure in the language of the reader. It counts as a safety instruction, so only what a person approved takes
 * the place of the original.
 */
export function TranslatedProcedure({ version: { versionId, title, description, definition } }: Props) {
  const { t } = useTranslation();
  const [isOriginal, setIsOriginal] = useState(false);
  const { items, retry } = useReadings('Instruction', [{ id: versionId, texts: { title, description } }]);
  const approved = new Map(items.filter(({ state, texts }) => state === 'Reviewed' && texts).map((item) => [item.partId, item]));
  const read: ReadPart = (partId, name, original) => {
    const item = isOriginal ? undefined : approved.get(partId);
    const text = item?.original[name] === original ? item.texts?.[name] : undefined;
    return text === undefined ? { text: original, lang: items[0]?.sourceLanguage } : { text, lang: item?.language };
  };
  const failed = items.filter(({ state }) => state === 'Failed');
  const isAnyOpen = items.some(({ state }) => state === 'Waiting' || state === 'Machine' || state === 'Failed');
  const reasons = new Set(items.flatMap(({ state, code }) => (state === 'Original' && code ? [code] : [])));
  const heading = read(versionId, 'title', title);
  const about = read(versionId, 'description', description);
  return (
    <VStack gap={4}>
      {isAnyOpen && <Banner status="info" container="card" title={t('translations.safety')} />}
      {items.some(isBeingMade) && <Text type="supporting">{t('translations.someWaiting')}</Text>}
      {[...reasons].map((code) => <Text key={code} type="supporting">{problemText(t, code)}</Text>)}
      {failed.length > 0 && (
        <HStack gap={2} wrap="wrap" vAlign="center">
          <Text type="supporting">{t('translations.someFailed')}</Text>
          <Button label={t('common.retry')} variant="ghost" size="sm" isLoading={retry.isPending} onClick={() => retry.mutate(failed)} />
        </HStack>
      )}
      <ProblemBanner error={retry.error} />
      {approved.size > 0 && (
        <HStack gap={2} wrap="wrap" vAlign="center">
          {!isOriginal && <Text type="supporting">{t('translations.reviewed')}</Text>}
          <Button
            label={t(isOriginal ? 'translations.showTranslation' : 'translations.showOriginal')} variant="ghost" size="sm"
            onClick={() => setIsOriginal(!isOriginal)}
          />
        </HStack>
      )}
      {/* The original title stands above with the version. */}
      {heading.text !== title && <Text type="label"><span lang={heading.lang}>{heading.text}</span></Text>}
      {description && <Text style={WHITE_SPACE}><span lang={about.lang}>{about.text}</span></Text>}
      <ProcedureReading definition={definition} read={read} />
    </VStack>
  );
}
