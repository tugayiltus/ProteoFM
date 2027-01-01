import { useTranslation } from 'react-i18next';
import type { PartUnit } from './parts';

/** The server counts so many digits after the point. */
export const DECIMALS = 3;

/** The price of one unit can be a part of a cent, for example one screw out of a pack. */
const UNIT_COST_DIGITS = 4;

/** Quantities with their unit and prices with their currency, written as the language of the person wants it. */
export function useAmounts() {
  const { t, i18n } = useTranslation();
  const write = (value: number, unit: PartUnit, signDisplay: 'auto' | 'exceptZero') => (
    `${new Intl.NumberFormat(i18n.language, { maximumFractionDigits: DECIMALS, signDisplay }).format(value)} ${t(`parts.unitShort.${unit}`)}`
  );
  return {
    amount: (value: number, unit: PartUnit) => write(value, unit, 'auto'),
    /** With a plus or a minus, for what came in or went out. */
    change: (value: number, unit: PartUnit) => write(value, unit, 'exceptZero'),
    /** Nothing where the server names no price, which it also does for whoever may not see it. */
    cost: ({ unitCost, currency }: { unitCost: number | null; currency: string | null }) => (
      unitCost === null || currency === null ? null : new Intl.NumberFormat(i18n.language, {
        style: 'currency', currency, maximumFractionDigits: UNIT_COST_DIGITS,
      }).format(unitCost)
    ),
  };
}
