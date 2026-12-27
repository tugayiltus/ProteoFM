import { useTranslation } from 'react-i18next';
import { useAmounts } from '../meters/useAmounts';
import type { MeasurementLimit } from './measurements';

/** Says when a value is outside, for example "Below 18 °C or above 24 °C". */
export function useLimitText() {
  const { t } = useTranslation();
  const amount = useAmounts();
  return ({ operator, lower, upper }: Pick<MeasurementLimit, 'operator' | 'lower' | 'upper'>, unit: string) => (
    t(`measurements.outside.${operator}`, {
      lower: lower === null ? '' : amount(lower, unit),
      upper: upper === null ? '' : amount(upper, unit),
    })
  );
}
