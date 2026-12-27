/** Calendar days as text, `YYYY-MM-DD`. They are counted in UTC, so no time zone can move them. */

import type { FirstDay } from '../../shell/usePreferences';

const DAYS_OF_WEEK = 7;
/** The days on which a week can start, as `getUTCDay` counts them. */
const FIRST_DAYS: Record<FirstDay, number> = { Sunday: 0, Monday: 1, Saturday: 6 };
const at = (day: string) => new Date(`${day}T00:00Z`);
const textOf = (date: Date) => date.toISOString().slice(0, 'YYYY-MM-DD'.length);

export function addDays(day: string, count: number): string {
  const date = at(day);
  date.setUTCDate(date.getUTCDate() + count);
  return textOf(date);
}

export const firstOfMonth = (day: string) => `${day.slice(0, 'YYYY-MM'.length)}-01`;

/** The first day of another month. Counted from the first day, because a 31st would jump over a short month. */
export function addMonths(day: string, count: number): string {
  const date = at(firstOfMonth(day));
  date.setUTCMonth(date.getUTCMonth() + count);
  return textOf(date);
}

export const lastOfMonth = (day: string) => addDays(addMonths(day, 1), -1);

/** The first day of the week in which the day lies. */
export const firstOfWeek = (day: string, first: FirstDay) => addDays(day, -((at(day).getUTCDay() + DAYS_OF_WEEK - FIRST_DAYS[first]) % DAYS_OF_WEEK));

/** The seven days of the week that starts with this day. */
export const weekFrom = (start: string) => Array.from({ length: DAYS_OF_WEEK }, (_, index) => addDays(start, index));

/** The weeks that show a whole month, each with seven days. */
export function weeksOfMonth(day: string, first: FirstDay): string[][] {
  const weeks: string[][] = [];
  for (let start = firstOfWeek(firstOfMonth(day), first); start <= lastOfMonth(day); start = addDays(start, DAYS_OF_WEEK)) {
    weeks.push(weekFrom(start));
  }

  return weeks;
}
