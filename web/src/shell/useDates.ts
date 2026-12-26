import { useTranslation } from 'react-i18next';
import { useSignedIn } from './useSignedIn';

/** Writes a calendar day such as a due date, `YYYY-MM-DD`. It is the same day in every time zone, so this needs no session. */
export function useDay() {
  const { i18n } = useTranslation();
  return (isoDay: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(isoDay));
}

/** Dates and times in the language and the time zone of the signed-in person. */
export function useDates() {
  const { i18n } = useTranslation();
  const { user, organization } = useSignedIn();
  const day = useDay();
  const timeZone = user.timeZone ?? organization.timeZone;
  const write = (options: Intl.DateTimeFormatOptions, zone = timeZone) => (instant: string) =>
    new Intl.DateTimeFormat(i18n.language, { ...options, timeZone: zone }).format(new Date(instant));
  return {
    /** The time zone of the person. */
    timeZone,
    day,
    date: write({ dateStyle: 'medium' }),
    dateTime: write({ dateStyle: 'medium', timeStyle: 'short' }),
    /** A time as the clocks of another time zone show it, such as the one of a site. */
    dateTimeIn: (zone: string, instant: string) => write({ dateStyle: 'medium', timeStyle: 'short' }, zone)(instant),
  };
}
