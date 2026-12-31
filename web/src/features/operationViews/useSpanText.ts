import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';

interface Span { from: string | null; fromTime: string | null; to: string | null; toTime: string | null }

/** Says from which moment to which moment a view counts. The hours belong to no time zone, because each site has its own. */
export function useSpanText() {
  const { t, i18n } = useTranslation();
  const { day } = useDates();
  const moment = (on: string, time: string | null) => {
    const clock = time && new Intl.DateTimeFormat(i18n.language, { timeStyle: 'short', timeZone: 'UTC' }).format(new Date(`${on}T${time}Z`));
    return clock ? `${day(on)} ${clock}` : day(on);
  };
  return ({ from, fromTime, to, toTime }: Span): string | null => {
    if (from && to) {
      return from === to && !fromTime && !toTime ? day(from) : t('period.span', { from: moment(from, fromTime), to: moment(to, toTime) });
    }

    if (from) {
      return t('period.since', { day: moment(from, fromTime) });
    }

    return to && t('period.upTo', { day: moment(to, toTime) });
  };
}
