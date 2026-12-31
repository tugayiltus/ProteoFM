import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';

type Side = Pick<components['schemas']['IntervalSide'], 'unit' | 'every'>;

/** The distance between two periods of a plan in words, such as "4 weeks". */
export function useIntervalText() {
  const { t } = useTranslation();
  return ({ unit, every }: Side) => t(`workPage.distance${unit}`, { count: every });
}
