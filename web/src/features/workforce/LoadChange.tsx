import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import type { ShiftLoad } from './schedule';

/** How much time of a shift is free. A shift can also hold more than it has. */
export function FreeTime({ load: { leftMinutes } }: { load: ShiftLoad }) {
  const { t } = useTranslation();
  return leftMinutes < 0
    ? <Text weight="semibold">{t('schedule.over', { minutes: -leftMinutes })}</Text>
    : <Text color="secondary">{t('schedule.left', { minutes: leftMinutes })}</Text>;
}

/** The load of one shift before and after a change. */
export function LoadChange({ before, after }: { before: ShiftLoad; after: ShiftLoad | null }) {
  const { t } = useTranslation();
  const { day } = useDates();
  const { shiftName, on, bookedMinutes, minutes } = before;
  return (
    <VStack gap={0}>
      <Text weight="semibold">{t('schedule.shiftOn', { shift: shiftName, day: day(on) })}</Text>
      <Text>{t('schedule.before', { booked: bookedMinutes, minutes })}</Text>
      {after && <Text>{t('schedule.after', { booked: after.bookedMinutes, minutes: after.minutes })}</Text>}
      {after && <FreeTime load={after} />}
    </VStack>
  );
}
