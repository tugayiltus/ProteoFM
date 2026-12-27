import { Badge } from '@astryxdesign/core/Badge';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import type { Entry } from '../assets/assets';
import { PartPicker } from '../parts/StockFields';
import type { PartEntry } from '../parts/parts';
import { useAmounts } from '../parts/useAmounts';
import { PurchasingLinks } from './PurchasingLinks';
import { VendorPicker } from './VendorPicker';
import { NEW_OFFER_ADDRESS, usePurchaseChanges, useSupplierOffers, type SupplierOffer } from './purchasing';
import { useMoney } from './useMoney';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const PRICE_WIDTH = 260;
const STEP_WIDTH = 170;

function OfferHead({ offer }: { offer: SupplierOffer }) {
  const { t } = useTranslation();
  const { day, date } = useDates();
  const { vendor, catalogNumber, reference, obstacle, withdrawnAt, validFrom, validUntil } = offer;
  return (
    <VStack gap={1}>
      <Text weight="semibold">{vendor.name}</Text>
      {(reference ?? catalogNumber) && <Text color="secondary">{[reference, catalogNumber].filter(Boolean).join(' · ')}</Text>}
      <Text>{t('purchases.validity', { from: day(validFrom), until: day(validUntil) })}</Text>
      <HStack>
        {withdrawnAt
          ? <Badge variant="neutral" label={t('purchases.withdrawnOn', { day: date(withdrawnAt) })} />
          : obstacle && <Badge variant="warning" label={t(`purchases.obstacles.${obstacle}`)} />}
      </HStack>
    </VStack>
  );
}

function Prices({ offer: { lines, currency } }: { offer: SupplierOffer }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const { money } = useMoney();
  return (
    <VStack gap={2}>
      {lines.map(({ id, sku, partName, unit, price }) => (
        <VStack key={id} gap={0}>
          <Text>{`${sku} · ${partName}`}</Text>
          <Text color="secondary">{t('purchases.priceForPack', { price: money(price.packPrice, currency), size: amount(price.packSize, unit) })}</Text>
        </VStack>
      ))}
    </VStack>
  );
}

/** What the vendors ask for the parts. An offer is never changed: a new one takes its place, and old orders keep what they were made from. */
export default function OffersPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const { withdrawOffer } = usePurchaseChanges();
  const [vendor, setVendor] = useState<Entry | null>(null);
  const [part, setPart] = useState<PartEntry | null>(null);
  const isWithdrawn = address.text('withdrawn') === 'true';
  const { data, error } = useSupplierOffers({ vendorId: address.id('vendor'), partId: address.id('part'), isWithdrawn }, address.page);
  // A withdrawn offer leaves the list, and its button with it. Only after that the question gives the focus back.
  const [isLeaving, setLeaving] = useState(false);
  useFocusAfter(isLeaving);
  return (
    <Page title={t('purchases.offers')} actions={<PurchasingLinks />}>
      <Text color="secondary">{t('purchases.offersHelp')}</Text>
      <HStack gap={4} wrap="wrap">
        <Link href={NEW_OFFER_ADDRESS}>{t('purchases.addOffer')}</Link>
        {isAllowedSomewhere(account, 'ImportData') && <Link href="/admin/imports">{t('purchases.importOffers')}</Link>}
      </HStack>
      <ListFrame
        address={address}
        filters={(
          <>
            <VendorPicker
              value={vendor}
              onChange={(next) => {
                setVendor(next);
                address.change('vendor', next?.id ?? null);
              }}
            />
            <PartPicker
              value={part}
              onChange={(next) => {
                setPart(next);
                address.change('part', next?.id ?? null);
              }}
              status={undefined}
              isRequired={false}
            />
            <CheckboxInput
              label={t('purchases.onlyWithdrawn')}
              value={isWithdrawn}
              onChange={(next) => address.change('withdrawn', next ? 'true' : null)}
            />
          </>
        )}
        none={t('purchases.noOffers')}
        error={error}
        data={data}
      >
        <Table<SupplierOffer & Record<string, unknown>>
          aria-label={t('purchases.offers')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'vendor',
              header: t('vendors.vendor'),
              width: proportional(1, { minWidth: NAME_WIDTH }),
              renderCell: (offer) => <OfferHead offer={offer} />,
            },
            {
              key: 'lines',
              header: t('purchases.prices'),
              width: proportional(2, { minWidth: PRICE_WIDTH }),
              renderCell: (offer) => <Prices offer={offer} />,
            },
            {
              key: 'version',
              header: t('purchases.steps'),
              width: proportional(1, { minWidth: STEP_WIDTH }),
              renderCell: ({ id, version, vendor: { name }, withdrawnAt }) => (withdrawnAt ? null : (
                <HStack>
                  <ConfirmButton
                    label={t('purchases.withdrawOne', { name })}
                    question={t('purchases.withdrawHelp')}
                    onConfirm={() => {
                      setLeaving(true);
                      return withdrawOffer(id, version).finally(() => setLeaving(false));
                    }}
                    isRepeatable
                  />
                </HStack>
              )),
            },
          ]}
        />
      </ListFrame>
    </Page>
  );
}
