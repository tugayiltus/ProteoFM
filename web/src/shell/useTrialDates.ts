import { useTranslation } from 'react-i18next';

/** The dates of a trial in the time zone of the organization, so that they are the same for everybody in it. */
export function useTrialDates(timeZone: string) {
  const { t, i18n } = useTranslation();
  const write = (options: Intl.DateTimeFormatOptions, moment: number) =>
    new Intl.DateTimeFormat(i18n.language, { ...options, timeZone }).format(moment);
  const moment = (instant: string) => write({ dateStyle: 'medium', timeStyle: 'short' }, Date.parse(instant));
  // The end itself no longer belongs to the period. A trial that ends at midnight has the day before as its last one.
  return {
    date: (instant: string) => write({ dateStyle: 'medium' }, Date.parse(instant)),
    lastDay: (end: string) => write({ dateStyle: 'medium' }, Date.parse(end) - 1),
    /** With the zone, because a person can be in another one. */
    exact: (instant: string) => t('trial.timeIn', { time: moment(instant), zone: timeZone }),
  };
}
