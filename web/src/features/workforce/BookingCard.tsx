import { Badge } from '@astryxdesign/core/Badge';
import { Card } from '@astryxdesign/core/Card';
import { Link } from '@astryxdesign/core/Link';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { timeAt } from '../maintenance/maintenance';
import { useStatusName } from '../workOrders/useStatusName';
import { STATUS_COLORS, workOrderAddress } from '../workOrders/workOrders';
import { isOpen } from './booking';
import type { CapacityBooking, PersonCapacity } from './schedule';
import type { ScheduleActions } from './scheduleActions';

/** One booked time. The mouse can drag it, and its menu does the same for the keyboard. */
export function BookingCard({ booking, person, timeZone, actions, hasPerson = false, hasDay = false }: {
  booking: CapacityBooking; person: PersonCapacity; timeZone: string; actions: ScheduleActions; hasPerson?: boolean; hasDay?: boolean;
}) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const { startsAt, endsAt, isAutomatic } = booking;
  const { dateTimeIn } = useDates();
  const time = t('workforce.fromTo', { from: hasDay ? dateTimeIn(timeZone, startsAt) : timeAt(startsAt, timeZone), to: timeAt(endsAt, timeZone) });
  if (!isOpen(booking)) {
    return (
      <Card padding={2}>
        <VStack gap={1}>
          <Text type="supporting" weight="semibold">{t('schedule.planned')}</Text>
          <Text>{time}</Text>
          {hasPerson && <Text>{person.name}</Text>}
          <Text color="secondary">{t('schedule.otherWork')}</Text>
        </VStack>
      </Card>
    );
  }

  const { work } = booking;
  const item = (what: 'move' | 'handover' | 'release') => (
    { label: t(`schedule.${what}`), onClick: () => actions.change(what, booking, person.id) }
  );
  return (
    <Card
      padding={2}
      draggable
      onDragStart={(event) => {
        // Firefox starts no drag without data.
        event.dataTransfer.setData('text/plain', work.number);
        actions.hold({ booking, membershipId: person.id });
      }}
      onDragEnd={() => actions.hold(null)}
    >
      <VStack gap={1}>
        <Text type="supporting" weight="semibold">{t('schedule.planned')}</Text>
        <HStack gap={1} hAlign="between" vAlign="start">
          <Text>{time}</Text>
          <MoreMenu label={t('people.actionsFor', { name: work.title })} items={[item('move'), item('handover'), item('release')]} />
        </HStack>
        <Link href={workOrderAddress(work.id)}>{work.title}</Link>
        {hasPerson && <Text>{person.name}</Text>}
        <HStack gap={1} wrap="wrap">
          <Badge variant={STATUS_COLORS[work.status]} label={statusName(work.status)} />
          {isAutomatic && <Badge label={t('schedule.automatic')} />}
        </HStack>
      </VStack>
    </Card>
  );
}
