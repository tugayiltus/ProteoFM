import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { useAmounts } from '../meters/useAmounts';
import type { SeriesPart } from './channels';
import { useSpans } from './spans';

/** What one hour or day says, in words. The chart and the table use the same ones. */
export function usePartWords(timeZone: string, unit: string) {
  const { t } = useTranslation();
  const amount = useAmounts();
  const span = useSpans();
  const { dateTimeIn } = useDates();
  const time = ({ startAt }: SeriesPart) => dateTimeIn(timeZone, startAt);
  const value = (number: number | null) => (number === null ? t('series.noValue') : amount(number, unit));
  /** What limits the trust in the value. An empty list says that nothing does. */
  const notes = ({ gapSeconds, isEstimated, uncertain, bad, lower }: SeriesPart) => [
    ...(gapSeconds > 0 ? [t('series.gap', { time: span(gapSeconds) })] : []),
    ...(isEstimated ? [t('series.estimated')] : []),
    ...(uncertain > 0 ? [t('series.uncertain', { count: uncertain })] : []),
    ...(bad > 0 ? [t('series.bad', { count: bad })] : []),
    ...(lower > 0 ? [t('series.lower', { count: lower })] : []),
  ];
  const whole = (part: SeriesPart) => {
    const amounts = part.average === null
      ? [value(part.use)]
      : [value(part.average), t('series.between', { lowest: value(part.lowest), highest: value(part.highest) })];
    return [time(part), ...amounts, ...notes(part)].join(', ');
  };
  return { time, value, notes, whole };
}
