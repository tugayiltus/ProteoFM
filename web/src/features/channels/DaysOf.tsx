import { HStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { DayInput } from '../assets/DayInput';
import type { useDaysOf } from './useDaysOf';

/** The first and the last day of what a page shows. */
export function DaysOf({ days: { from, to, change } }: { days: ReturnType<typeof useDaysOf> }) {
  const { t } = useTranslation();
  return (
    <HStack gap={3} wrap="wrap">
      <DayInput label={t('series.from')} input={{ value: from, onChange: (day) => change('from', day || null), isRequired: false }} />
      <DayInput label={t('series.to')} input={{ value: to, onChange: (day) => change('to', day || null), isRequired: false }} />
    </HStack>
  );
}
