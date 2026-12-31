import { useTranslation } from 'react-i18next';

/** Writes a full hour of the day as the clock of the site shows it. It is an hour of every day, so it belongs to no time zone. */
export function useHourText() {
  const { i18n } = useTranslation();
  const clock = new Intl.DateTimeFormat(i18n.language, { hour: 'numeric', minute: '2-digit', timeZone: 'UTC' });
  return (hour: number) => clock.format(Date.UTC(2000, 0, 1, hour));
}
