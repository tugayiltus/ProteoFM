import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useFirstDay } from '../../shell/usePreferences';
import { useMeasures } from '../fieldService/useMeasures';
import { weekFrom, weeksOfMonth } from '../maintenance/days';
import { timeAt } from '../maintenance/maintenance';
import { useDayNames } from '../maintenance/useDayNames';
import { useStatusName } from '../workOrders/useStatusName';
import { WORK_STATUSES } from '../workOrders/workOrders';
import { BookingCard } from './BookingCard';
import { DayLoad } from './DayLoad';
import { DropZone } from './DropZone';
import { WorkedCard } from './WorkedCard';
import { hoursOf, partIn, startsIn, stateIn, workedOn, type CapacityBooking, type PersonCapacity } from './schedule';
import type { ScheduleActions } from './scheduleActions';

/** The narrowest columns, in pixels. On a phone the board scrolls inside its own frame. */
const HEAD_WIDTH = 110;
const PERSON_WIDTH = 220;
const DAY_WIDTH = 170;

interface Props { people: PersonCapacity[]; day: string; timeZone: string; actions: ScheduleActions }

const byStart = (one: CapacityBooking, other: CapacityBooking) => Date.parse(one.startsAt) - Date.parse(other.startsAt);
const onDay = (person: PersonCapacity, day: string) => person.bookings.filter(({ shiftOn }) => shiftOn === day).sort(byStart);

interface Row extends Record<string, unknown> { key: string }

/** A column for each person. */
function PeopleTable({ label, head, people, rows, headOf, renderPerson }: {
  label: string; head: string; people: PersonCapacity[]; rows: Row[]; headOf: (key: string) => string; renderPerson: (key: string, person: PersonCapacity) => ReactNode;
}) {
  return (
    <Table<Row>
      aria-label={label}
      idKey="key"
      data={rows}
      dividers="grid"
      verticalAlign="top"
      columns={[
        { key: 'key', header: head, width: proportional(1, { minWidth: HEAD_WIDTH }), renderCell: ({ key }) => <Text weight="semibold">{headOf(key)}</Text> },
        ...people.map((person) => ({
          key: person.id, header: person.name, width: proportional(2, { minWidth: PERSON_WIDTH }),
          renderCell: ({ key }: Row) => renderPerson(key, person),
        })),
      ]}
    />
  );
}

const LOAD_ROW = 'load';

/** The hours of a day. A night shift goes on below midnight. */
export function DayBoard({ people, day, timeZone, actions }: Props) {
  const { t } = useTranslation();
  const hours = hoursOf(people, day, timeZone);
  return (
    <PeopleTable
      label={t('schedule.dayBoard')}
      head={t('schedule.time')}
      people={people}
      rows={[LOAD_ROW, ...hours].map((key) => ({ key }))}
      headOf={(key) => (key === LOAD_ROW ? t('workforce.shift') : timeAt(key, timeZone))}
      renderPerson={(hour, person) => {
        if (hour === LOAD_ROW) {
          return <DayLoad person={person} day={day} timeZone={timeZone} />;
        }

        const bookings = onDay(person, day);
        const starting = bookings.filter((booking) => partIn(hour, booking) === 'start');
        const began = workedOn(person, day, timeZone).filter((time) => startsIn(hour, time));
        const going = bookings.filter((booking) => partIn(hour, booking) === 'rest');
        return (
          <DropZone onDrop={() => actions.drop({ day, membershipId: person.id, instant: hour })}>
            {going.map(({ id, work }) => (
              <Text key={id} color="secondary">{t('schedule.goesOn', { work: work?.title ?? t('schedule.otherWork') })}</Text>
            ))}
            {starting.map((booking) => <BookingCard key={booking.id} booking={booking} person={person} timeZone={timeZone} actions={actions} />)}
            {began.map((time) => <WorkedCard key={time.id} time={time} timeZone={timeZone} />)}
            {starting.length + going.length + began.length === 0 && <Text color="secondary">{t(`schedule.${stateIn(hour, person)}Hour`)}</Text>}
          </DropZone>
        );
      }}
    />
  );
}

/** Seven days with the shifts, their load and the work of each person. */
export function WeekBoard({ people, day: monday, timeZone, actions }: Props) {
  const { t } = useTranslation();
  const { dated } = useDayNames();
  return (
    <PeopleTable
      label={t('schedule.weekBoard')}
      head={t('schedule.day')}
      people={people}
      rows={weekFrom(monday).map((key) => ({ key }))}
      headOf={dated}
      renderPerson={(day, person) => (
        <DropZone onDrop={() => actions.drop({ day, membershipId: person.id })}>
          <DayLoad person={person} day={day} timeZone={timeZone} />
          {onDay(person, day).map((booking) => <BookingCard key={booking.id} booking={booking} person={person} timeZone={timeZone} actions={actions} />)}
          {workedOn(person, day, timeZone).map((time) => <WorkedCard key={time.id} time={time} timeZone={timeZone} />)}
        </DropZone>
      )}
    />
  );
}

function MonthDay({ people, day, timeZone, actions, dayLink }: Props & { dayLink: (day: string) => string }) {
  const { t } = useTranslation();
  const { workTime } = useMeasures();
  const { short } = useDayNames();
  const shifts = people.flatMap((person) => person.shifts.filter(({ on }) => on === day));
  const sum = (read: (shift: (typeof shifts)[number]) => number) => shifts.reduce((total, shift) => total + read(shift), 0);
  return (
    <DropZone onDrop={() => actions.drop({ day })}>
      <Link href={dayLink(day)}>{short(day)}</Link>
      <Text color="secondary">
        {shifts.length > 0
          ? t('schedule.load', { booked: workTime(sum((shift) => shift.bookedMinutes)), whole: workTime(sum((shift) => shift.minutes)) })
          : t('schedule.noShift')}
      </Text>
      {people.flatMap((person) => onDay(person, day).map((booking) => ({ booking, person })))
        .sort((one, other) => byStart(one.booking, other.booking))
        .map(({ booking, person }) => <BookingCard key={booking.id} booking={booking} person={person} timeZone={timeZone} actions={actions} hasPerson />)}
      {people.flatMap((person) => workedOn(person, day, timeZone).map((time) => (
        <WorkedCard key={time.id} time={time} person={person.name} timeZone={timeZone} />
      )))}
    </DropZone>
  );
}

/** The weeks of a month with the load of all people of the page together. */
export function MonthBoard({ day: from, dayLink, ...props }: Props & { dayLink: (day: string) => string }) {
  const { t } = useTranslation();
  const { weekday } = useDayNames();
  const weeks = weeksOfMonth(from, useFirstDay()).map((days) => ({ key: days[0] ?? '', days }));
  return (
    <Table<(typeof weeks)[number] & Record<string, unknown>>
      aria-label={t('schedule.monthBoard')}
      idKey="key"
      data={weeks}
      dividers="grid"
      verticalAlign="top"
      columns={weekFrom(weeks[0]?.key ?? from).map((name, index) => ({
        key: name, header: weekday(name), width: proportional(1, { minWidth: DAY_WIDTH }),
        renderCell: ({ days }: (typeof weeks)[number]) => <MonthDay {...props} day={days[index] ?? from} dayLink={dayLink} />,
      }))}
    />
  );
}

/** The same work by its state. Its menu moves it to another person or time; no move changes the state. */
export function StatusBoard({ people, timeZone, actions }: Omit<Props, 'day'>) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const all = people.flatMap((person) => person.bookings.map((booking) => ({ booking, person })))
    .sort((one, other) => byStart(one.booking, other.booking));
  const states = WORK_STATUSES.filter((status) => all.some(({ booking }) => booking.work?.status === status));
  if (states.length === 0) {
    return <Text color="secondary">{t('schedule.noWork')}</Text>;
  }

  return (
    <Table<Row>
      aria-label={t('schedule.statusBoard')}
      idKey="key"
      data={[{ key: LOAD_ROW }]}
      dividers="grid"
      verticalAlign="top"
      columns={states.map((status) => ({
        key: status, header: statusName(status), width: proportional(1, { minWidth: PERSON_WIDTH }),
        renderCell: () => (
          <VStack gap={2}>
            {all.filter(({ booking }) => booking.work?.status === status).map(({ booking, person }) => (
              <BookingCard key={booking.id} booking={booking} person={person} timeZone={timeZone} actions={actions} hasPerson hasDay />
            ))}
          </VStack>
        ),
      }))}
    />
  );
}
