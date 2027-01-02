import { Banner } from '@astryxdesign/core/Banner';
import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { problemText } from '../../shell/problemText';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { LoadChange } from './LoadChange';
import { useBookingPreview, type BookingQuestion } from './schedule';

/** Tells what a booking would do, before anybody saves it: why it cannot be, and the load of the shifts before and after. */
export function LoadPreview({ question, timeZone }: { question: BookingQuestion | null; timeZone: string }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  // Each render makes a new object, so its text shows whether the question is another one.
  const asked = useDebounced(JSON.stringify(question));
  const { data, error } = useBookingPreview(JSON.parse(asked) as BookingQuestion | null);
  if (!question) {
    return <Text color="secondary">{t('schedule.previewHelp')}</Text>;
  }

  const isStartRefused = error instanceof ApiError && error.fields.startsAt !== undefined;
  return (
    <VStack gap={2} aria-live="polite">
      <ProblemBanner error={error} {...(isStartRefused && { texts: { 'validation.failed': t('fieldError.booking_time') } })} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.refusal && <Banner status="warning" container="card" title={problemText(t, data.refusal)} />}
      {data && (
        <>
          <Text>{t('workforce.fromTo', { from: dateTimeIn(timeZone, data.startsAt), to: dateTimeIn(timeZone, data.endsAt) })}</Text>
          <List aria-label={t('schedule.loadChange')} density="compact">
            {data.source && (
              <ListItem label={t('schedule.source')} description={<LoadChange before={data.source} after={data.sourceAfter} />} />
            )}
            <ListItem
              label={t('schedule.target')}
              description={data.target ? <LoadChange before={data.target} after={data.targetAfter} /> : t('schedule.noShift')}
            />
          </List>
        </>
      )}
    </VStack>
  );
}
