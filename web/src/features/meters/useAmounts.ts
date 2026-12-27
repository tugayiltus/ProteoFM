import { useTranslation } from 'react-i18next';

/** The server keeps so many digits after the point. */
const DECIMALS = 4;

/** Values with their unit, written as the language of the person wants it. The unit is never translated or converted. */
export function useAmounts() {
  const { i18n } = useTranslation();
  const number = new Intl.NumberFormat(i18n.language, { maximumFractionDigits: DECIMALS });
  return (value: number, unit: string) => `${number.format(value)} ${unit}`;
}
