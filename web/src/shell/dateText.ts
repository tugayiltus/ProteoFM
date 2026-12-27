import type { DateFormat } from './usePreferences';

/** A calendar day, `YYYY-MM-DD`, in the order that a person has chosen. The language decides when there is no choice. */
export function writeDay(isoDay: string, format: DateFormat, language: string): string {
  const [year, month, day] = isoDay.split('-');
  switch (format) {
    case 'DayMonthYear': return `${day}/${month}/${year}`;
    case 'MonthDayYear': return `${month}/${day}/${year}`;
    case 'YearMonthDay': return isoDay;
    case 'Language': return new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(isoDay));
  }
}
