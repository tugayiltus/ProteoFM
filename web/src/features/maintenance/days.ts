/** Calendar days as text, `YYYY-MM-DD`. They are counted in UTC, so no time zone can move them. */

const DAYS_OF_WEEK = 7;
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

/** The Monday of the week in which the day lies. */
export const mondayOf = (day: string) => addDays(day, -((at(day).getUTCDay() + DAYS_OF_WEEK - 1) % DAYS_OF_WEEK));

/** The seven days of the week that starts with this day. */
export const weekFrom = (monday: string) => Array.from({ length: DAYS_OF_WEEK }, (_, index) => addDays(monday, index));

/** The weeks that show a whole month, each with seven days. */
export function weeksOfMonth(day: string): string[][] {
  const weeks: string[][] = [];
  for (let monday = mondayOf(firstOfMonth(day)); monday <= lastOfMonth(day); monday = addDays(monday, DAYS_OF_WEEK)) {
    weeks.push(weekFrom(monday));
  }

  return weeks;
}
