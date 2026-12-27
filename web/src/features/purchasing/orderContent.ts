import { PRICE_NUMBERS, PRICE_REQUIRED, priceOf, priceValues } from './price';
import type { OrderContent, OrderVersion } from './purchasing';

/** The choice of a price that stands in no offer. Any other choice is the id of a line of an offer. */
export const OWN_PRICE = 'own';

type Values = Record<string, string>;

/** What a new order starts with, for example from the comparison of the prices or from a request. */
export interface OrderStart {
  partId: string; quantity: string; quoteLineId: string; requestId: string; currency: string;
}

export const startValues = (start: OrderStart): Values => ({
  currency: start.currency, deliveryAddress: '', invoiceAddress: '', note: '',
  'line0.partId': start.partId, 'line0.quantity': start.quantity, 'line0.source': start.quoteLineId, 'line0.requestId': start.requestId,
  ...priceValues('line0'),
});

export const editedValues = (version: OrderVersion): Values => Object.assign(
  {
    currency: version.totals?.currency ?? '', deliveryAddress: version.deliveryAddress, invoiceAddress: version.invoiceAddress, note: version.note ?? '',
  },
  ...version.lines.map(({ partId, quantity, quoteLineId, requestId, price }, index) => ({
    [`line${index}.partId`]: partId,
    [`line${index}.quantity`]: quantity.toString(),
    [`line${index}.source`]: quoteLineId ?? OWN_PRICE,
    [`line${index}.requestId`]: requestId ?? '',
    ...priceValues(`line${index}`, quoteLineId === null && price ? price : undefined),
  })),
) as Values;

const isOwn = (values: Values, line: string) => values[`${line}.source`] === OWN_PRICE;

export const requiredOf = (values: Values, lines: readonly string[]) => [
  'currency', 'deliveryAddress', 'invoiceAddress',
  ...lines.flatMap((line) => ['partId', 'quantity', 'source', ...(isOwn(values, line) ? PRICE_REQUIRED : [])].map((name) => `${line}.${name}`)),
];

/** The fields whose text must be a number before anything is sent. */
export const numbersOf = (values: Values, lines: readonly string[]) => (
  lines.flatMap((line) => ['quantity', ...(isOwn(values, line) ? PRICE_NUMBERS : [])].map((name) => `${line}.${name}`))
);

export const contentOf = (values: Values, lines: readonly string[]): OrderContent => ({
  currency: values.currency?.trim().toUpperCase() ?? '',
  deliveryAddress: values.deliveryAddress?.trim() ?? '',
  invoiceAddress: values.invoiceAddress?.trim() ?? '',
  note: values.note?.trim() || null,
  lines: lines.map((line) => ({
    partId: values[`${line}.partId`] ?? '',
    quantity: Number(values[`${line}.quantity`]),
    requestId: values[`${line}.requestId`] || null,
    ...(isOwn(values, line)
      ? { quoteLineId: null, price: priceOf(values, line) }
      : { quoteLineId: values[`${line}.source`] || null, price: null }),
  })),
});
