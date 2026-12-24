import { useTranslation } from 'react-i18next';
import { useSignedIn } from './useSignedIn';

/** Dates and times in the language and the time zone of the signed-in person. */
export function useDates() {
  const { i18n } = useTranslation();
  const { user, organization } = useSignedIn();
  const timeZone = user.timeZone ?? organization.timeZone;
  const write = (options: Intl.DateTimeFormatOptions) => (instant: string) =>
    new Intl.DateTimeFormat(i18n.language, { ...options, timeZone }).format(new Date(instant));
  return {
    /** A calendar day such as a due date, `YYYY-MM-DD`. It is the same day in every time zone. */
    day: (isoDay: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(isoDay)),
    date: write({ dateStyle: 'medium' }),
    dateTime: write({ dateStyle: 'medium', timeStyle: 'short' }),
  };
}
