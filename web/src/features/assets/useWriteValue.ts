import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { useDates } from '../../shell/useDates';
import { swapSeparators } from './numbers';

type Value = Pick<components['schemas']['AssetAttributeItem'], 'type' | 'value' | 'unit'>;

/** Writes a stored value of an asset the way the person reads it. */
export function useWriteValue() {
  const { t, i18n } = useTranslation();
  const { day } = useDates();
  return ({ type, value, unit }: Value) => {
    const texts = {
      Text: () => value,
      Choice: () => value,
      Number: () => swapSeparators(value, i18n.language),
      Boolean: () => t(value === 'true' ? 'common.yes' : 'common.no'),
      Date: () => day(value),
    };
    return [texts[type](), unit].filter(Boolean).join(' ');
  };
}
