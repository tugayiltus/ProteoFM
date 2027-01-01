import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { startOfDay } from '../../shell/zonedTime';
import { DayInput } from '../assets/DayInput';
import { useLocationTree } from '../locations/locations';
import { addDays } from '../maintenance/days';
import { AssetChoice } from '../procedures/AssetChoice';
import { askForPartAddress } from '../purchasing/purchasing';
import { SiteFilter } from '../reports/SiteFilter';
import { possibleDay, withDay } from '../reports/period';
import { todayIn } from '../vendors/vendors';
import { PartName, WorkName } from './PartName';
import { useWindowNeeds, WAREHOUSES_ADDRESS, type WindowNeed } from './parts';
import { useAmounts } from './useAmounts';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const TEXT_WIDTH = 170;
const AMOUNT_WIDTH = 110;

/** Two weeks from today, when the address names no days. */
const USUAL_DAYS = 13;

type Row = WindowNeed & Record<string, unknown>;
type Store = WindowNeed['stores'][number];

/** What the work of some days needs together, and what is missing for it. The filter stands in the address. */
export default function WindowNeedsPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { day } = useDates();
  const { amount } = useAmounts();
  const address = useAddressFilter();
  const { data: tree, error: treeError } = useLocationTree();
  const facilityId = address.id('site');
  const assetId = address.id('asset');
  // A day starts at another moment in each time zone. The days are those of the site.
  const zone = tree?.find(({ id }) => id === facilityId)?.timeZone ?? account.organization.timeZone;
  const from = possibleDay(address.text('from')) ?? todayIn(zone);
  const chosenEnd = possibleDay(address.text('to'));
  const to = chosenEnd && chosenEnd >= from ? chosenEnd : addDays(from, USUAL_DAYS);
  const { data, error } = useWindowNeeds(facilityId && tree ? {
    facilityId, assetId, from: startOfDay(from, zone), until: startOfDay(to, zone, 1),
  } : null);
  const isTooLong = error instanceof ApiError && 'until' in error.fields;
  const canAsk = facilityId !== null && isAllowedIn(account, 'RequestPurchases', facilityId);
  const dayField = (name: 'from' | 'to', value: string) => ({
    value,
    onChange: (next: string) => {
      const { from: first, to: last } = withDay({ today: false, from, to }, name, next || null);
      address.changeAll({ from: first, to: last });
    },
    isRequired: false,
    status: name === 'to' && isTooLong ? { type: 'error' as const, message: t('windowNeeds.tooLong') } : undefined,
  });
  const quantity = (key: 'needed' | 'reserved' | 'used' | 'available', header: string) => ({
    key,
    header,
    width: proportional(1, { minWidth: AMOUNT_WIDTH }),
    renderCell: (need: Row) => <Text>{amount(need[key], need.unit)}</Text>,
  });
  /** One line for each store that a delivery goes to. */
  const deliveries = (stores: readonly Store[], line: (store: Store) => ReactNode) => (
    stores.length === 0 ? <Text>–</Text> : (
      <VStack gap={1}>{stores.map((store) => <Text key={store.warehouseId}>{store.name}: {line(store)}</Text>)}</VStack>
    )
  );
  const items = facilityId === null ? [] : data;
  return (
    <Page title={t('windowNeeds.title')} actions={<Link href={WAREHOUSES_ADDRESS}>{t('warehouses.all')}</Link>}>
      <Text color="secondary">{t('windowNeeds.help')}</Text>
      <ListFrame
        address={address}
        filters={(
          <>
            {(tree || !treeError) && <SiteFilter address={address} rights={['ViewStock']} />}
            <DayInput label={t('period.from')} input={dayField('from', from)} />
            <DayInput label={t('period.to')} input={dayField('to', to)} />
            {facilityId && (
              <AssetChoice
                key={facilityId}
                site={facilityId}
                value={assetId}
                onChange={(id) => address.choose('asset', id)}
                placeholder={t('windowNeeds.anyAsset')}
              />
            )}
          </>
        )}
        none={t(facilityId === null ? 'windowNeeds.chooseSite' : 'windowNeeds.none')}
        error={isTooLong ? null : error ?? (tree ? null : treeError)}
        data={items && { items, total: items.length }}
      >
        <RecordTable<Row>
          aria-label={t('windowNeeds.title')}
          data={items ?? []}
          idKey="partId"
          columns={[
            {
              key: 'name',
              header: t('parts.part'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ partId, sku, name }) => <PartName id={partId} sku={sku} name={name} />,
            },
            {
              key: 'works',
              header: t('windowNeeds.works'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ works, unit }) => (
                <VStack gap={1}>
                  {works.map(({ id, number, needed }) => (
                    <VStack key={id} gap={0}>
                      <WorkName id={id} number={number} />
                      <Text type="supporting" color="secondary">{t('windowNeeds.workNeeds', { amount: amount(needed, unit) })}</Text>
                    </VStack>
                  ))}
                </VStack>
              ),
            },
            quantity('needed', t('workParts.needed')),
            quantity('reserved', t('stock.reserved')),
            quantity('used', t('workParts.used')),
            quantity('available', t('stock.available')),
            {
              key: 'onOrder',
              header: t('windowNeeds.onOrder'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ stores, unit }) => (
                deliveries(stores.filter(({ onOrder }) => onOrder > 0), ({ onOrder }) => amount(onOrder, unit))
              ),
            },
            {
              key: 'expected',
              header: t('windowNeeds.expected'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ stores }) => deliveries(
                stores.filter(({ onOrder }) => onOrder > 0),
                ({ expectedOn }) => (expectedOn ? day(expectedOn) : t('windowNeeds.noDay')),
              ),
            },
            {
              key: 'overdue',
              header: t('windowNeeds.overdue'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ stores, unit }) => deliveries(
                stores.filter(({ overdue }) => overdue > 0),
                ({ overdue }) => t('windowNeeds.late', { amount: amount(overdue, unit) }),
              ),
            },
            {
              key: 'missing',
              header: t('workMaterials.missing'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ partId, sku, unit, missing }) => (
                <VStack gap={1}>
                  <Text weight={missing > 0 ? 'semibold' : 'normal'}>{amount(missing, unit)}</Text>
                  {missing > 0 && canAsk && (
                    <Link href={askForPartAddress({ partId, facilityId, quantity: missing })}>{t('purchases.askFor', { sku })}</Link>
                  )}
                </VStack>
              ),
            },
          ]}
        />
      </ListFrame>
    </Page>
  );
}
