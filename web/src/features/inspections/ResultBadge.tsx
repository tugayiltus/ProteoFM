import { Badge } from '@astryxdesign/core/Badge';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { InspectionItem } from './inspections';

const WHOLE = 100;
/** The server gives the score with two places. */
const SCORE_PLACES = 2;

/** Whether something failed in an inspection, in words, and its score in percent. A form without points has no score. */
export function ResultBadge({ isNonconforming, score }: Pick<InspectionItem, 'isNonconforming' | 'score'>) {
  const { t, i18n } = useTranslation();
  const percent = new Intl.NumberFormat(i18n.language, { style: 'percent', maximumFractionDigits: SCORE_PLACES });
  return (
    <HStack gap={2} wrap="wrap">
      <Badge variant={isNonconforming ? 'error' : 'success'} label={t(isNonconforming ? 'inspections.failed' : 'inspections.passed')} />
      {score !== null && <Text>{percent.format(score / WHOLE)}</Text>}
    </HStack>
  );
}
