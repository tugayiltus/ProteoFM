import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetAddress } from '../assets/assets';
import { AssetChoice } from '../procedures/AssetChoice';
import { askForPartAddress, NEW_ORDER_ADDRESS } from '../purchasing/purchasing';
import { PartName } from './PartName';
import { useAllWarehouses, useQuickParts } from './parts';
import { useAmounts } from './useAmounts';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const TEXT_WIDTH = 180;
const SHORT_WIDTH = 140;

/** A long number without a space must not make the page wider. */
const WRITTEN = { overflowWrap: 'anywhere' } as const;

type QuickPartItem = components['schemas']['QuickPartItem'];
type Row = QuickPartItem & Record<string, unknown>;

/** What the outside system said about its stock, always with the time, and never as something that is sure to be there. */
function StockThere({ item: { stockState, stockQuantity, stockAt, unit } }: { item: QuickPartItem }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { amount } = useAmounts();
  return stockState === 'Unknown' || stockQuantity === null || stockAt === null
    ? <Text color="secondary">{t('quickParts.Unknown')}</Text>
    : <Text>{t(`quickParts.${stockState}`, { amount: amount(stockQuantity, unit), time: dateTime(stockAt) })}</Text>;
}

/** The names come only for whoever may see them. The page of the asset asks for a right of its own. */
function FittingAssets({ item: { assets, facilityId } }: { item: QuickPartItem }) {
  const canOpen = isAllowedIn(useSignedIn(), 'ViewAssets', facilityId);
  return assets.length === 0 ? <Text>–</Text> : (
    <VStack gap={1}>
      {assets.map(({ id, code, name }) => (canOpen
        ? <Link key={id} href={assetAddress(id)}>{`${code} · ${name}`}</Link>
        : <Text key={id}>{`${code} · ${name}`}</Text>))}
    </VStack>
  );
}

/** Whoever orders starts the order, whoever only asks starts the request. Nothing is sent before the person says so. */
function WayToOrder({ item: { partId, facilityId, sku } }: { item: QuickPartItem }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  if (isAllowedIn(account, 'ManagePurchases', facilityId)) {
    return <Link href={`${NEW_ORDER_ADDRESS}?${new URLSearchParams({ site: facilityId, part: partId })}`}>{t('quickParts.order', { sku })}</Link>;
  }

  return isAllowedIn(account, 'RequestPurchases', facilityId)
    ? <Link href={askForPartAddress({ partId, facilityId, quantity: 1 })}>{t('purchases.askFor', { sku })}</Link>
    : <Text>–</Text>;
}

/** The parts that outside systems offer for each store, to find the right one quickly. The filter stands in the address. */
export default function QuickPartsPage() {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const address = useAddressFilter();
  const canFindAssets = isAllowedSomewhere(useSignedIn(), 'ViewAssets');
  const { data: warehouses, error: warehousesError } = useAllWarehouses();
  const warehouseId = address.id('warehouse');
  // Without the choice nobody could see or remove the filter.
  const assetId = canFindAssets ? address.id('asset') : null;
  const { data, error } = useQuickParts({ warehouseId, assetId, search: address.search }, address.page);
  return (
    <Page title={t('nav.quickParts')}>
      <Text color="secondary">{t('quickParts.help')}</Text>
      <ListFrame
        address={address}
        searchLabel={t('quickParts.search')}
        filters={(
          <>
            <Selector
              label={t('warehouses.warehouse')}
              placeholder={t('warehouses.any')}
              options={warehouses?.map(({ id, code, name }) => ({ value: id, label: `${code} · ${name}` })) ?? []}
              value={warehouseId}
              onChange={(value) => address.change('warehouse', value)}
              hasClear
              hasSearch
            />
            {canFindAssets && (
              <AssetChoice value={assetId} onChange={(id) => address.choose('asset', id)} placeholder={t('quickParts.anyAsset')} />
            )}
          </>
        )}
        none={t('quickParts.none')}
        error={error ?? warehousesError}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('nav.quickParts')}
          idKey="id"
          data={data?.items.map((item) => ({ ...item })) ?? []}
          columns={[
            {
              key: 'partName',
              header: t('parts.part'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ partId, sku, partName }) => <PartName id={partId} sku={sku} name={partName} />,
            },
            {
              key: 'outsideCode',
              header: t('quickParts.outsideCode'),
              width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ outsideCode }) => <Text style={WRITTEN}>{outsideCode}</Text>,
            },
            {
              key: 'makerCode',
              header: t('quickParts.makerCode'),
              width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ makerCode }) => <Text style={WRITTEN}>{makerCode ?? '–'}</Text>,
            },
            {
              key: 'variant',
              header: t('quickParts.variant'),
              width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ variant }) => <Text style={WRITTEN}>{variant ?? '–'}</Text>,
            },
            {
              key: 'stock',
              header: t('quickParts.stock'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: (item) => <StockThere item={item} />,
            },
            {
              key: 'assets',
              header: t('quickParts.assets'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: (item) => <FittingAssets item={item} />,
            },
            { key: 'warehouseName', header: t('warehouses.warehouse'), width: proportional(1, { minWidth: SHORT_WIDTH }) },
            {
              key: 'sourceSystem',
              header: t('quickParts.source'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ sourceSystem, catalogAt }) => (
                <VStack gap={0}>
                  <Text style={WRITTEN}>{sourceSystem}</Text>
                  <Text type="supporting">{t('quickParts.listed', { time: dateTime(catalogAt) })}</Text>
                </VStack>
              ),
            },
            {
              key: 'order',
              header: t('quickParts.actions'),
              width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: (item) => <WayToOrder item={item} />,
            },
          ]}
        />
      </ListFrame>
    </Page>
  );
}
