import { Heading } from '@astryxdesign/core/Heading';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { oneOf } from '../assets/assets';
import type { OperationView } from './operationViews';

/** What tells the figures of a view apart that look alike. */
const LINES = {
  V01: ['openingHour', 'labourHours', 'shiftLabour'],
  V03: ['repeated', 'planned', 'reopened'],
  V04: ['firstDue', 'dueNow', 'nobody'],
  V05: ['unknownTime'],
  V06: ['sharesLate', 'fewBefore'],
  V07: ['noBatch', 'noJudgement'],
  V08: ['signatures'],
  A13: ['pauseAge', 'waitingInAll'],
  A21: ['useByHour', 'noHours', 'middleInterval', 'noBatch', 'noJudgement'],
} as const;
const VIEWS = Object.keys(LINES) as (keyof typeof LINES)[];

/** How to read a view whose columns are easy to mix up. Without it, two of them read like the same number. */
export function ViewHelp({ view: { id, repeatDays } }: { view: OperationView }) {
  const { t } = useTranslation();
  const known = oneOf(VIEWS, id);
  return known && (
    <VStack gap={1}>
      <Heading level={3} accessibilityLevel={2}>{t('operationViews.explain.title')}</Heading>
      {LINES[known].map((line) => <Text key={line}>{t(`operationViews.explain.${line}`)}</Text>)}
      {repeatDays && <Text>{t('operationViews.repeatWindow', { count: repeatDays })}</Text>}
    </VStack>
  );
}
