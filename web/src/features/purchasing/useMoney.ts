import { useTranslation } from 'react-i18next';

/** A price for one unit can be a part of a cent, for example one screw out of a pack. */
const UNIT_PRICE_DIGITS = 4;

const HUNDRED = 100;

/** Money as the language of the person writes it. The server has counted it; nothing is added up here. */
export function useMoney() {
  const { i18n } = useTranslation();
  const write = (value: number, currency: string, more: Intl.NumberFormatOptions = {}) => (
    new Intl.NumberFormat(i18n.language, { style: 'currency', currency, ...more }).format(value)
  );
  return {
    money: (value: number, currency: string) => write(value, currency),
    unitPrice: (value: number, currency: string) => write(value, currency, { maximumFractionDigits: UNIT_PRICE_DIGITS }),
    percent: (value: number) => new Intl.NumberFormat(i18n.language, { style: 'percent', maximumFractionDigits: 2 }).format(value / HUNDRED),
  };
}
