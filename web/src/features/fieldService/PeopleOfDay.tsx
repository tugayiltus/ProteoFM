import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import type { FieldPerson } from './fieldService';
import { useMeasures } from './useMeasures';

/** Where somebody was when they gave their place. It says when that was, because it is not where they are. */
function LastPlace({ position, timeZone }: { position: FieldPerson['lastPosition']; timeZone: string }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { span, point, meters } = useMeasures();
  if (!position?.step) {
    return <Text color="secondary">{t('fieldService.noPosition')}</Text>;
  }

  const { point: place, accuracyMeters, step, measuredAt, ageMinutes } = position;
  return (
    <VStack gap={0}>
      <Text color="secondary">{t(`fieldService.lastPosition.${step}`, { time: dateTimeIn(timeZone, measuredAt), age: span(ageMinutes) })}</Text>
      <Text color="secondary">
        {accuracyMeters === null ? point(place) : t('fieldService.accuracy', { point: point(place), distance: meters(accuracyMeters) })}
      </Text>
    </VStack>
  );
}

/** Who is there on the day, what they work on, and the last place that they gave. */
export function PeopleOfDay({ people, timeZone }: { people: readonly FieldPerson[]; timeZone: string }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const at = (instant: string) => dateTimeIn(timeZone, instant);
  return (
    <List hasDividers aria-label={t('fieldService.people')}>
      {people.map(({ id, name, shifts, absences, isWorking, workingOn, workingSince, lastPosition }) => (
        <ListItem
          key={id}
          label={name}
          description={(
            <VStack gap={1}>
              {shifts.length === 0 && <Text color="secondary">{t('schedule.noShift')}</Text>}
              {shifts.map(({ shiftId, shiftName, startsAt, endsAt }) => (
                <Text key={`${shiftId} ${startsAt}`} color="secondary">
                  {`${shiftName}: ${t('workforce.fromTo', { from: at(startsAt), to: at(endsAt) })}`}
                </Text>
              ))}
              {absences.map(({ id: absence, startsAt, endsAt, isOutside }) => (
                <Text key={absence} color="secondary">
                  {t(isOutside ? 'schedule.awayOutside' : 'schedule.away', { from: at(startsAt), to: at(endsAt) })}
                </Text>
              ))}
              <Text weight={isWorking ? 'semibold' : 'normal'}>
                {!isWorking && t('fieldService.notWorking')}
                {isWorking && (workingOn && workingSince
                  ? t('fieldService.workingOn', { work: workingOn.title, time: at(workingSince) })
                  : t('fieldService.working'))}
              </Text>
              <LastPlace position={lastPosition} timeZone={timeZone} />
            </VStack>
          )}
        />
      ))}
    </List>
  );
}
