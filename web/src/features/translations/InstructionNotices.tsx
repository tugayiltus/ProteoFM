import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { problemText } from '../../shell/problemText';
import { isBeingMade } from './reading';
import type { useInstruction } from './useInstruction';

/** Says why a text of a published procedure is still the original, and leads from the translation to the original and back. */
export function InstructionNotices({ instruction }: { instruction: ReturnType<typeof useInstruction> }) {
  const { t } = useTranslation();
  const { items, retry, hasApproved, isOriginal, setIsOriginal } = instruction;
  const failed = items.filter(({ state }) => state === 'Failed');
  const isAnyOpen = items.some(({ state }) => state === 'Waiting' || state === 'Machine' || state === 'Failed');
  const reasons = new Set(items.flatMap(({ state, code }) => (state === 'Original' && code ? [code] : [])));
  return (
    <>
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
      {hasApproved && (
        <HStack gap={2} wrap="wrap" vAlign="center">
          {!isOriginal && <Text type="supporting">{t('translations.reviewed')}</Text>}
          <Button
            label={t(isOriginal ? 'translations.showTranslation' : 'translations.showOriginal')} variant="ghost" size="sm"
            onClick={() => setIsOriginal(!isOriginal)}
          />
        </HStack>
      )}
    </>
  );
}
