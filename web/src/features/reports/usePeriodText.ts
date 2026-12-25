import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import type { Period } from './period';

/** Says a period in words. Without days there is nothing to say. */
export function usePeriodText() {
  const { t } = useTranslation();
  const { day } = useDates();
  return ({ today, from, to }: Period): string | null => {
    if (today) {
      return t('period.today');
    }

    if (from && to) {
      return from === to ? day(from) : t('period.span', { from: day(from), to: day(to) });
    }

    if (from) {
      return t('period.since', { day: day(from) });
    }

    return to && t('period.upTo', { day: day(to) });
  };
}
