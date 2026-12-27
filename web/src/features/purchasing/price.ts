import type { PurchasePrice } from './purchasing';

/** The fields of a price that hold a number. */
export const PRICE_NUMBERS = ['packSize', 'packPrice', 'discountPercent', 'taxPercent', 'carriage', 'deliveryDays'] as const;
/** What a price must say. Nobody guesses a tax or how much is in a pack. */
export const PRICE_REQUIRED = ['packSize', 'packPrice', 'taxPercent'] as const;

type Values = Record<string, string>;

const textOf = (values: Values, name: string) => values[name]?.trim() ?? '';
const numberOf = (values: Values, name: string) => Number(textOf(values, name));

/** The price that one line of a form says. No discount and no carriage are none. */
export const priceOf = (values: Values, line: string): PurchasePrice => {
  const days = textOf(values, `${line}.deliveryDays`);
  return {
    packSize: numberOf(values, `${line}.packSize`),
    packPrice: numberOf(values, `${line}.packPrice`),
    discountPercent: numberOf(values, `${line}.discountPercent`),
    taxPercent: numberOf(values, `${line}.taxPercent`),
    carriage: numberOf(values, `${line}.carriage`),
    deliveryDays: days === '' ? null : Number(days),
    vendorCode: textOf(values, `${line}.vendorCode`) || null,
  };
};

/** The start of the fields of one line. */
export const priceValues = (line: string, price?: PurchasePrice): Values => ({
  [`${line}.packSize`]: price?.packSize.toString() ?? '',
  [`${line}.packPrice`]: price?.packPrice.toString() ?? '',
  [`${line}.discountPercent`]: price?.discountPercent.toString() ?? '',
  [`${line}.taxPercent`]: price?.taxPercent.toString() ?? '',
  [`${line}.carriage`]: price?.carriage.toString() ?? '',
  [`${line}.deliveryDays`]: price?.deliveryDays?.toString() ?? '',
  [`${line}.vendorCode`]: price?.vendorCode ?? '',
});
