import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDates } from '../../shell/useDates';
import type { Form } from '../../shell/useForm';
import { NumberField, PartPicker } from '../parts/StockFields';
import type { PartEntry } from '../parts/parts';
import { useAmounts } from '../parts/useAmounts';
import type { Numbers } from '../parts/useNumbers';
import { PriceFields } from './PriceFields';
import { OWN_PRICE } from './orderContent';
import { useComparison, usePurchaseRequests, type ComparedOffer, type OrderLine } from './purchasing';
import { useMoney } from './useMoney';

/** Which offers there are does not depend on the quantity, so the list stays the same while somebody types. */
const ANY_QUANTITY = 1;

type LineForm = Pick<Form<string>, 'field' | 'set' | 'values'>;

/** Where the price comes from: an offer of the vendor that is valid today, or a price that the purchaser knows. */
function PriceSource({ form, line, part, facilityId, vendorId, before }: {
  form: LineForm; line: string; part: PartEntry | null; facilityId: string; vendorId: string; before: OrderLine | undefined;
}) {
  const { t } = useTranslation();
  const { day } = useDates();
  const { amount } = useAmounts();
  const { money } = useMoney();
  const [asked, setAsked] = useState<ComparedOffer | null>(null);
  const { data, error } = useComparison(part && facilityId && vendorId ? { facilityId, partId: part.id, quantity: ANY_QUANTITY } : null);
  const offers = (data?.offers ?? []).filter(({ vendor, obstacle }) => vendor.id === vendorId && obstacle === null);
  // The order keeps its price, also when the offer has ended since.
  const kept = before?.quoteLineId && before.partId === part?.id && !offers.some(({ quoteLineId }) => quoteLineId === before.quoteLineId)
    ? [{ value: before.quoteLineId, label: t('purchases.keptPrice') }]
    : [];
  const field = form.field(`${line}.source`);
  // All lines of an order share its currency.
  const currency = form.values.currency;
  const take = (offer: ComparedOffer) => {
    field.onChange(offer.quoteLineId);
    form.set('currency', offer.currency);
  };
  const chosen = offers.find(({ quoteLineId }) => quoteLineId === field.value);
  return (
    <>
      <ProblemBanner error={error} />
      <Selector
        {...field}
        onChange={(source) => {
          const offer = offers.find(({ quoteLineId }) => quoteLineId === source);
          if (!offer) {
            field.onChange(source);
          } else if (currency && offer.currency !== currency) {
            setAsked(offer);
          } else {
            take(offer);
          }
        }}
        label={t('purchases.priceFrom')}
        description={chosen && part
          ? t('purchases.wholePacks', { size: amount(chosen.packSize, part.unit) })
          : t('purchases.priceFromHelp')}
        placeholder={t('common.choose')}
        options={[
          ...offers.map((offer) => ({
            value: offer.quoteLineId,
            label: t('purchases.offerChoice', {
              code: offer.vendorCode, price: money(offer.packPrice, offer.currency), size: part ? amount(offer.packSize, part.unit) : '',
              day: day(offer.validUntil),
            }),
          })),
          ...kept,
          { value: OWN_PRICE, label: t('purchases.ownPrice') },
        ]}
      />
      <AlertDialog
        isOpen={asked !== null}
        onOpenChange={() => setAsked(null)}
        title={t('purchases.otherCurrency')}
        description={t('purchases.otherCurrencyQuestion', { before: currency, after: asked?.currency })}
        actionLabel={t('purchases.takeCurrency')}
        cancelLabel={t('common.back')}
        onAction={() => {
          if (asked) {
            take(asked);
            setAsked(null);
          }
        }}
      />
    </>
  );
}

/** The open requests for this part, so that the same shortage is not bought twice. */
function RequestChoice({ form, line, part, facilityId, before }: {
  form: LineForm; line: string; part: PartEntry; facilityId: string; before: OrderLine | undefined;
}) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const { data, error } = usePurchaseRequests({ state: 'Open', facilityId, partId: part.id, queueId: null, workOrderId: null }, 1);
  const field = form.field(`${line}.requestId`);
  const kept = before?.requestId && before.partId === part.id ? [{ value: before.requestId, label: t('purchases.keptRequest') }] : [];
  const open = data?.items ?? [];
  return (
    <>
      <ProblemBanner error={error} />
      {open.length + kept.length > 0 && (
        <Selector
          label={t('purchases.forRequest')}
          description={t('purchases.forRequestHelp')}
          placeholder={t('purchases.noRequest')}
          value={field.value || null}
          {...(field.status && { status: field.status })}
          onChange={(value) => {
            field.onChange(value ?? '');
            const request = open.find(({ id }) => id === value);
            if (request && !form.values[`${line}.quantity`]) {
              form.set(`${line}.quantity`, String(request.quantity));
            }
          }}
          options={[
            ...kept,
            ...open.map(({ id, quantity, unit, workOrderNumber, isFromStock, requestedBy }) => ({
              value: id,
              label: [amount(quantity, unit), workOrderNumber ?? (isFromStock ? t('purchases.fromStock') : null), requestedBy].filter(Boolean).join(' · '),
            })),
          ]}
          hasClear
        />
      )}
    </>
  );
}

/** One line of an order: what, how much and at which price. */
export function OrderLineFields({ form, line, number, numbers, facilityId, vendorId, first, before, children }: {
  form: LineForm; line: string; number: number; numbers: Numbers; facilityId: string; vendorId: string;
  /** The part that the line starts with. */
  first: PartEntry | null; before: OrderLine | undefined; children?: ReactNode;
}) {
  const { t } = useTranslation();
  const [part, setPart] = useState(first);
  const name = t('purchases.line', { number });
  const units = part ? t(`parts.unitShort.${part.unit}`) : undefined;
  return (
    <VStack gap={4} role="group" aria-label={name}>
      <Text weight="semibold">{name}</Text>
      <PartPicker
        value={part}
        onChange={(next) => {
          setPart(next);
          form.set(`${line}.partId`, next?.id ?? '');
          // An offer and a request belong to one part.
          form.set(`${line}.source`, '');
          form.set(`${line}.requestId`, '');
        }}
        status={form.field(`${line}.partId`).status}
      />
      {part && facilityId && <RequestChoice form={form} line={line} part={part} facilityId={facilityId} before={before} />}
      <NumberField label={t('stock.quantity')} field={form.field(`${line}.quantity`)} numbers={numbers} units={units} />
      <PriceSource form={form} line={line} part={part} facilityId={facilityId} vendorId={vendorId} before={before} />
      {form.values[`${line}.source`] === OWN_PRICE && <PriceFields form={form} line={line} numbers={numbers} units={units} />}
      {children}
    </VStack>
  );
}
