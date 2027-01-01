import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { READABLE_WIDTH } from '../../shell/groupForm';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { NumberField, PartPicker } from '../parts/StockFields';
import { partEntry, usePart, type PartEntry, type PartUnit } from '../parts/parts';
import { useAmounts } from '../parts/useAmounts';
import { useNumbers } from '../parts/useNumbers';
import { PurchasingTabs } from './PurchasingTabs';
import { SiteSelector } from './SiteSelector';
import { NEW_ORDER_ADDRESS, useComparison, type ComparedOffer } from './purchasing';
import { useMoney } from './useMoney';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const AMOUNT_WIDTH = 150;

type Row = ComparedOffer & Record<string, unknown>;
interface Question { facilityId: string | null; partId: string | null; quantity: number | null }

/** Asks for whom and how much. The answer stands in the address, so that a colleague can open the same comparison. */
function QuestionForm({ first, part: firstPart }: { first: Question; part: PartEntry | null }) {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const numbers = useNumbers();
  const [part, setPart] = useState(firstPart);
  const form = useForm({
    initial: { facilityId: first.facilityId ?? '', partId: firstPart?.id ?? '', quantity: first.quantity?.toString() ?? '' },
    required: ['facilityId', 'partId', 'quantity'],
    submit: ({ facilityId, partId, quantity }) => {
      numbers.check(['quantity']);
      // A request belongs to its part and its site.
      const isSame = facilityId === first.facilityId && partId === first.partId;
      address.changeAll({ site: facilityId, part: partId, quantity, ...(!isSame && { request: null }) });
      return Promise.resolve();
    },
  });
  return (
    <form {...form.formProps}>
      <VStack gap={4} width="100%" maxWidth={READABLE_WIDTH}>
        <SiteSelector permissions={['ManagePurchases', 'ApprovePurchases']} field={form.field('facilityId')} />
        <PartPicker
          value={part}
          onChange={(next) => {
            setPart(next);
            form.set('partId', next?.id ?? '');
          }}
          status={form.field('partId').status}
        />
        <NumberField
          label={t('stock.quantity')}
          field={form.field('quantity')}
          numbers={numbers}
          units={part ? t(`parts.unitShort.${part.unit}`) : undefined}
        />
        <HStack><Button type="submit" variant="primary" label={t('purchases.compare')} /></HStack>
      </VStack>
    </form>
  );
}

function OfferedBy({ offer, orderAt }: { offer: ComparedOffer; orderAt: string | null }) {
  const { t } = useTranslation();
  const { day } = useDates();
  const { vendor, vendorCode, reference, rank, obstacle, validFrom, validUntil } = offer;
  return (
    <VStack gap={1}>
      <Text weight="semibold">{vendor.name}</Text>
      <Text color="secondary">{[vendorCode, reference].filter(Boolean).join(' · ')}</Text>
      <HStack gap={2} wrap="wrap">
        {rank !== null && <Badge variant={rank === 1 ? 'success' : 'neutral'} label={t('purchases.rank', { rank })} />}
        {obstacle && <Badge variant="warning" label={t(`purchases.obstacles.${obstacle}`)} />}
      </HStack>
      <Text color="secondary">{t('purchases.validity', { from: day(validFrom), until: day(validUntil) })}</Text>
      {orderAt && <Link href={orderAt}>{t('purchases.orderFrom', { name: vendor.name })}</Link>}
    </VStack>
  );
}

function Offers({ offers, unit, orderAt }: { offers: ComparedOffer[]; unit: PartUnit; orderAt: (offer: ComparedOffer) => string | null }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const { money, unitPrice, percent } = useMoney();
  return (
    <Table<Row>
      aria-label={t('purchases.offers')}
      data={offers}
      idKey="quoteLineId"
      columns={[
        {
          key: 'vendor',
          header: t('vendors.vendor'),
          width: proportional(2, { minWidth: NAME_WIDTH }),
          renderCell: (offer) => <OfferedBy offer={offer} orderAt={orderAt(offer)} />,
        },
        {
          key: 'unitPrice',
          header: t('purchases.unitPrice'),
          width: proportional(1, { minWidth: AMOUNT_WIDTH }),
          renderCell: ({ unitPrice: price, currency }) => <Text weight="semibold">{unitPrice(price, currency)}</Text>,
        },
        {
          key: 'packs',
          header: t('purchases.packs'),
          width: proportional(1, { minWidth: AMOUNT_WIDTH }),
          renderCell: ({ packs, packSize, packPrice, currency, orderedQuantity }) => (
            <VStack gap={1}>
              <Text>{t('purchases.packsOf', { packs, size: amount(packSize, unit) })}</Text>
              <Text color="secondary">{t('purchases.packCosts', { price: money(packPrice, currency) })}</Text>
              <Text color="secondary">{t('purchases.together', { amount: amount(orderedQuantity, unit) })}</Text>
            </VStack>
          ),
        },
        {
          key: 'gross',
          header: t('purchases.total'),
          width: proportional(1, { minWidth: AMOUNT_WIDTH }),
          renderCell: ({ net, tax, gross, taxPercent, discountPercent, carriage, currency }) => (
            <VStack gap={1}>
              <Text weight="semibold">{t('purchases.withTax', { amount: money(gross, currency) })}</Text>
              <Text>{t('purchases.withoutTax', { amount: money(net, currency) })}</Text>
              <Text color="secondary">{t('purchases.taxOf', { amount: money(tax, currency), rate: percent(taxPercent) })}</Text>
              {discountPercent > 0 && <Text color="secondary">{t('purchases.discountOf', { rate: percent(discountPercent) })}</Text>}
              {carriage > 0 && <Text color="secondary">{t('purchases.carriageOf', { amount: money(carriage, currency) })}</Text>}
            </VStack>
          ),
        },
        {
          key: 'deliveryDays',
          header: t('purchases.delivery'),
          width: proportional(1, { minWidth: AMOUNT_WIDTH }),
          renderCell: ({ deliveryDays }) => <Text>{deliveryDays === null ? t('purchases.unknown') : t('purchases.inDays', { count: deliveryDays })}</Text>,
        },
      ]}
    />
  );
}

function Comparison({ first, part }: { first: Question; part: PartEntry | null }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const { facilityId, partId, quantity } = first;
  const question = facilityId && partId && quantity !== null ? { facilityId, partId, quantity } : null;
  const { data, error } = useComparison(question);
  // Nobody can order from an offer that is not valid today.
  const orderAt = ({ quoteLineId, vendor, currency, orderedQuantity, obstacle }: ComparedOffer) => (
    obstacle === null && facilityId && partId && isAllowedIn(account, 'ManagePurchases', facilityId)
      ? `${NEW_ORDER_ADDRESS}?${new URLSearchParams({
        site: facilityId, part: partId, vendor: vendor.id, quantity: String(orderedQuantity), offer: quoteLineId, currency,
        ...(address.id('request') && { request: address.id('request') ?? '' }),
      })}`
      : null
  );
  return (
    <>
      <QuestionForm first={first} part={part} />
      <ProblemBanner error={error} />
      {question && !data && !error && <Spinner label={t('common.loading')} />}
      {data?.offers.length === 0 && <EmptyState title={t('purchases.noOffers')} description={t('purchases.noOffersHelp')} headingLevel={2} />}
      {data && part && data.offers.length > 0 && (
        <VStack gap={4}>
          {!data.isRanked && <Banner status="info" title={t('purchases.notRanked')} description={t('purchases.notRankedHelp')} />}
          <Text color="secondary">{t('purchases.unitPriceHelp')}</Text>
          <Offers offers={data.offers} unit={part.unit} orderAt={orderAt} />
        </VStack>
      )}
    </>
  );
}

function WithPart({ first, partId }: { first: Question; partId: string }) {
  const { t } = useTranslation();
  const { data, error } = usePart(partId);
  if (data) {
    return <Comparison key={partId} first={first} part={partEntry(data.part)} />;
  }

  return error
    ? <><ProblemBanner error={error} /><Comparison first={{ ...first, partId: null }} part={null} /></>
    : <Spinner label={t('common.loading')} />;
}

/** The offers for one part, by the price of one unit. Whoever buys sees at once what a pack really costs. */
export default function ComparePage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const quantity = Number(address.text('quantity'));
  const partId = address.id('part');
  const first = { facilityId: address.id('site'), partId, quantity: quantity > 0 && Number.isFinite(quantity) ? quantity : null };
  return (
    <Page title={t('purchases.comparison')}>
      <PurchasingTabs />
      <Text color="secondary">{t('purchases.comparisonHelp')}</Text>
      {partId ? <WithPart first={first} partId={partId} /> : <Comparison first={first} part={null} />}
    </Page>
  );
}
