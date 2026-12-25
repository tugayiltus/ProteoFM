import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useSignedIn } from '../../shell/useSignedIn';

export type CalendarItem = components['schemas']['CalendarItem'];
export type WorkingHours = components['schemas']['WorkingHours'];
export type Weekday = components['schemas']['DayOfWeek'];

export const WEEKDAYS = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'] as const satisfies readonly Weekday[];

const MINUTES_OF_HOUR = 60;
const MINUTES_OF_DAY = 24 * MINUTES_OF_HOUR;
const PERIOD = /^(\d{1,2}):([0-5]\d)\s*[-–]\s*(\d{1,2}):([0-5]\d)$/;
const DAY = /^\d{4}-\d{2}-\d{2}$/;
/** 1 January 2024 was a Monday. */
const SOME_MONDAY = Date.UTC(2024, 0, 1);
const DAY_IN_MILLISECONDS = 86_400_000;

const calendars = (orgId: string) => ['orgs', orgId, 'calendars'] as const;

/** Every version of every calendar, the newest version of a calendar first. */
export function useCalendars() {
  const orgId = useSignedIn().organization.id;
  return useQuery({
    queryKey: calendars(orgId),
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/sla/calendars', { params: { path: { orgId }, query }, signal }))
    )),
  });
}

export function useRefreshCalendars() {
  const orgId = useSignedIn().organization.id;
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: calendars(orgId) });
}

export const weekdayName = (day: Weekday, language: string) =>
  new Intl.DateTimeFormat(language, { weekday: 'long', timeZone: 'UTC' })
    .format(new Date(SOME_MONDAY + WEEKDAYS.indexOf(day) * DAY_IN_MILLISECONDS));

const clock = (minute: number) =>
  `${String(Math.floor(minute / MINUTES_OF_HOUR)).padStart(2, '0')}:${String(minute % MINUTES_OF_HOUR).padStart(2, '0')}`;

/** The hours of one day as a person writes them, such as `08:00-12:00, 13:00-17:00`. */
export const writeHours = (hours: readonly WorkingHours[], day: Weekday) => hours
  .filter((row) => row.day === day)
  .map((row) => `${clock(row.fromMinute)}-${clock(row.toMinute)}`)
  .join(', ');

/** Reads what a person wrote, or gives null when it is no list of periods without overlaps. */
export function readHours(text: string, day: Weekday): WorkingHours[] | null {
  if (text.trim() === '') {
    return [];
  }

  const rows: WorkingHours[] = [];
  for (const part of text.split(',')) {
    const [, fromHour, fromMinute, toHour, toMinute] = PERIOD.exec(part.trim()) ?? [];
    const from = Number(fromHour) * MINUTES_OF_HOUR + Number(fromMinute);
    const to = Number(toHour) * MINUTES_OF_HOUR + Number(toMinute);
    // Without a match both are NaN, and every comparison with NaN is false.
    if (!(from < to && to <= MINUTES_OF_DAY)) {
      return null;
    }

    rows.push({ day, fromMinute: from, toMinute: to });
  }

  rows.sort((left, right) => left.fromMinute - right.fromMinute);
  return rows.some((row, index) => row.fromMinute < (rows[index - 1]?.toMinute ?? 0)) ? null : rows;
}

/** Reads one day such as `2026-12-25` per line, or gives null when a line is no day of the calendar. */
export function readDays(text: string): string[] | null {
  const days = text.split('\n').map((line) => line.trim()).filter((line) => line !== '');
  const isDay = (day: string) => {
    const date = new Date(`${day}T00:00:00Z`);
    return DAY.test(day) && !Number.isNaN(date.getTime()) && date.toISOString().startsWith(day);
  };
  return days.every(isDay) ? days : null;
}
