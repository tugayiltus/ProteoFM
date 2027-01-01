import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { startOfDay } from '../../shell/zonedTime';
import { useMeasures } from '../fieldService/useMeasures';
import { timeAt } from '../maintenance/maintenance';
import { FreeTime } from './LoadChange';
import { overlaps, type PersonCapacity } from './schedule';

/** The shifts of a person on a day with their load, and when the person is away. */
export function DayLoad({ person: { shifts, absences }, day, timeZone }: { person: PersonCapacity; day: string; timeZone: string }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { workTime } = useMeasures();
  const own = shifts.filter(({ on }) => on === day);
  const whole = { startsAt: startOfDay(day, timeZone), endsAt: startOfDay(day, timeZone, 1) };
  const away = absences.filter((absence) => overlaps(absence, whole) || own.some((shift) => overlaps(absence, shift)));
  return (
    <VStack gap={1}>
      {own.length === 0 && <Text color="secondary">{t('schedule.noShift')}</Text>}
      {own.map((load) => (
        <VStack key={`${load.shiftId} ${load.on}`} gap={0}>
          <Text weight="semibold">{load.shiftName}</Text>
          <Text>{t('workforce.fromTo', { from: timeAt(load.startsAt, timeZone), to: timeAt(load.endsAt, timeZone) })}</Text>
          <Text>{t('schedule.load', { booked: workTime(load.bookedMinutes), whole: workTime(load.minutes) })}</Text>
          <FreeTime load={load} />
        </VStack>
      ))}
      {away.map(({ id, startsAt, endsAt, isOutside }) => (
        <Text key={id} weight="semibold">
          {t(isOutside ? 'schedule.awayOutside' : 'schedule.away', { from: dateTimeIn(timeZone, startsAt), to: dateTimeIn(timeZone, endsAt) })}
        </Text>
      ))}
    </VStack>
  );
}
