import { Card } from '@astryxdesign/core/Card';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { timeAt } from '../maintenance/maintenance';
import { workOrderAddress } from '../workOrders/workOrders';
import type { WorkedTime } from './schedule';

/** A time that somebody really worked. It says so in words, and nobody can move it. */
export function WorkedCard({ time: { startedAt, endedAt, work }, person, timeZone }: { time: WorkedTime; person?: string; timeZone: string }) {
  const { t } = useTranslation();
  const from = timeAt(startedAt, timeZone);
  return (
    <Card padding={2} variant="muted">
      <VStack gap={1}>
        <Text type="supporting" weight="semibold">{t('schedule.actual')}</Text>
        <Text>{endedAt ? t('workforce.fromTo', { from, to: timeAt(endedAt, timeZone) }) : t('schedule.since', { from })}</Text>
        {person && <Text>{person}</Text>}
        {work ? <Link href={workOrderAddress(work.id)}>{work.title}</Link> : <Text color="secondary">{t('schedule.otherWork')}</Text>}
      </VStack>
    </Card>
  );
}
