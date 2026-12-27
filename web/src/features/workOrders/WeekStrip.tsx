import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFirstDay } from '../../shell/usePreferences';
import { dayOf } from '../../shell/zonedTime';
import { todayIn } from '../maintenance/maintenance';
import { dayAddress, startOfStrip, useWorkWeek, weeksAway, type WorkDay } from './week';
import type { WorkFilter } from './workFilter';

/** The narrowest card of a day, in pixels. On a phone two of them stand beside each other. */
const DAY_WIDTH = 120;

function Day({ day: { date, due, completed }, filter, isToday }: { day: WorkDay; filter: WorkFilter; isToday: boolean }) {
  const { t, i18n } = useTranslation();
  const { day: write } = useDates();
  const weekday = new Intl.DateTimeFormat(i18n.language, { weekday: 'long', timeZone: 'UTC' }).format(new Date(date));
  const name = `${weekday}, ${write(date)}`;
  return (
    <Card padding={3} role="group" aria-label={name}>
      <VStack gap={1}>
        <HStack gap={1} wrap="wrap" vAlign="center">
          <Text weight="semibold">{weekday}</Text>
          {isToday && <Badge variant="info" label={t('period.today')} />}
        </HStack>
        <Text type="supporting" color="secondary">{write(date)}</Text>
        <Link href={dayAddress(filter, date, 'Due')}>{t('workWeek.due', { count: due })}</Link>
        <Link href={dayAddress(filter, date, 'Completed')}>{t('workWeek.completed', { count: completed })}</Link>
      </VStack>
    </Card>
  );
}

/** Seven days with what is due and what was completed on each. Every number opens its work. */
export function WeekStrip({ address, filter }: { address: ReturnType<typeof useAddressFilter>; filter: WorkFilter }) {
  const { t } = useTranslation();
  const { timeZone } = useDates();
  const [today] = useState(() => todayIn(timeZone));
  const start = startOfStrip(dayOf(address.text('week')), today, useFirstDay());
  const { data, error } = useWorkWeek(start, filter);
  return (
    <VStack gap={3} role="region" aria-label={t('workWeek.title')}>
      <HStack gap={2} wrap="wrap" vAlign="center">
        <Heading level={2}>{t('workWeek.title')}</Heading>
        <Button label={t('workWeek.before')} size="sm" onClick={() => address.change('week', weeksAway(start, -1))} />
        <Button label={t('workWeek.current')} size="sm" onClick={() => address.change('week', null)} />
        <Button label={t('workWeek.next')} size="sm" onClick={() => address.change('week', weeksAway(start, 1))} />
      </HStack>
      <Text type="supporting" color="secondary">{t('workWeek.help')}</Text>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <Grid columns={{ minWidth: DAY_WIDTH }} gap={2}>
          {data.map((day) => <Day key={day.date} day={day} filter={filter} isToday={day.date === today} />)}
        </Grid>
      )}
    </VStack>
  );
}
