import { useTranslation } from 'react-i18next';
import { writeDay } from './dateText';
import { DEFAULT_PREFERENCES, usePreferences } from './usePreferences';
import { useSignedIn } from './useSignedIn';
import { clockTime } from './zonedTime';

const DAY_LENGTH = 'YYYY-MM-DD'.length;

/**
 * Writes a calendar day such as a due date, `YYYY-MM-DD`, in the format of the language. It is the same day in every time zone, so this needs
 * no session.
 */
export function useDay() {
  const { i18n } = useTranslation();
  return (isoDay: string) => writeDay(isoDay, DEFAULT_PREFERENCES.dateFormat, i18n.language);
}

/** Dates and times in the language, the date format and the time zone of the signed-in person. */
export function useDates() {
  const { i18n } = useTranslation();
  const { user, organization } = useSignedIn();
  const { dateFormat } = usePreferences().data ?? DEFAULT_PREFERENCES;
  const timeZone = user.timeZone ?? organization.timeZone;
  const write = (options: Intl.DateTimeFormatOptions, zone: string, instant: string) =>
    new Intl.DateTimeFormat(i18n.language, { ...options, timeZone: zone }).format(new Date(instant));
  const day = (isoDay: string) => writeDay(isoDay.slice(0, DAY_LENGTH), dateFormat, i18n.language);
  const dateTimeIn = (zone: string, instant: string) => (
    dateFormat === 'Language'
      ? write({ dateStyle: 'medium', timeStyle: 'short' }, zone, instant)
      : `${day(clockTime(instant, zone))} ${write({ timeStyle: 'short' }, zone, instant)}`
  );
  return {
    /** The time zone of the person. */
    timeZone,
    /** A calendar day such as a due date, `YYYY-MM-DD`. It is the same day in every time zone. */
    day,
    date: (instant: string) => day(clockTime(instant, timeZone)),
    dateTime: (instant: string) => dateTimeIn(timeZone, instant),
    /** A time as the clocks of another time zone show it, such as the one of a site. */
    dateTimeIn,
  };
}
