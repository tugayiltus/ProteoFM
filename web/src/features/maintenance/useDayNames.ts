import { useTranslation } from 'react-i18next';

/** The names of days for the head of a board, in the language of the person. */
export function useDayNames() {
  const { i18n } = useTranslation();
  const write = (options: Intl.DateTimeFormatOptions) => (day: string) => (
    new Intl.DateTimeFormat(i18n.language, { ...options, timeZone: 'UTC' }).format(new Date(day))
  );
  return { dated: write({ weekday: 'short', day: 'numeric', month: 'short' }), weekday: write({ weekday: 'long' }), short: write({ day: 'numeric', month: 'short' }) };
}
