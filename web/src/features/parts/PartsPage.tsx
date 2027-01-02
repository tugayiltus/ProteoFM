import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { ClickableCard } from '@astryxdesign/core/ClickableCard';
import { Grid } from '@astryxdesign/core/Grid';
import { Link } from '@astryxdesign/core/Link';
import { SegmentedControl, SegmentedControlItem } from '@astryxdesign/core/SegmentedControl';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowed } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { FindPartDialog } from './FindPartDialog';
import { PartName, PartPhoto } from './PartName';
import {
  freeOf, GROUPINGS, isLow, NEW_PART_ADDRESS, partAddress, partLabel, useAllWarehouses, usePartGroups, useParts, type PartItem,
} from './parts';
import { useAmounts } from './useAmounts';

/** The narrowest columns and cards, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 220;
const TEXT_WIDTH = 150;
const AMOUNT_WIDTH = 120;
const CARD_WIDTH = 260;
const LIST_PHOTO = 40;
const CARD_PHOTO = 96;

const VIEWS = ['list', 'cards', 'groups'] as const;
/** The filter in the address to which each group leads. */
const FILTERS = { Category: 'category', Supplier: 'supplier', Warehouse: 'warehouse', Bin: 'bin' } as const;

type Row = PartItem & Record<string, unknown>;

function PartCard({ part }: { part: PartItem }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  return (
    <ClickableCard label={partLabel(part)} href={partAddress(part.id)}>
      <VStack gap={2}>
        <PartPhoto photoId={part.photoId} size={CARD_PHOTO} />
        <PartName id={part.id} sku={part.sku} name={part.name} isLinked={false} />
        {part.supplierCode && <Text>{`${t('parts.supplierCode')}: ${part.supplierCode}`}</Text>}
        <Text>{`${t('stock.available')}: ${amount(freeOf(part), part.unit)}`}</Text>
        {isLow(part) && <HStack><Badge variant="warning" label={t('parts.low')} /></HStack>}
        {!part.isActive && <HStack><Badge label={t('assets.inactive')} /></HStack>}
      </VStack>
    </ClickableCard>
  );
}

function PartTable({ parts }: { parts: PartItem[] }) {
  const { t } = useTranslation();
  const { amount, cost } = useAmounts();
  const hasCosts = parts.some((part) => cost(part) !== null);
  const column = (key: string, header: string, minWidth: number, text: (part: Row) => string) => ({
    key, header, width: proportional(1, { minWidth }), renderCell: (part: Row) => <Text>{text(part)}</Text>,
  });
  return (
    <RecordTable<Row>
      aria-label={t('parts.title')}
      data={parts}
      idKey="id"
      columns={[
        {
          key: 'name',
          header: t('parts.part'),
          width: proportional(2, { minWidth: NAME_WIDTH }),
          renderCell: ({ id, sku, name, photoId, isActive, onHand, reserved, reorderPoint }) => (
            <HStack gap={2} vAlign="center">
              <PartPhoto photoId={photoId} size={LIST_PHOTO} />
              <VStack gap={1}>
                <PartName id={id} sku={sku} name={name} />
                {isLow({ isActive, onHand, reserved, reorderPoint }) && <HStack><Badge variant="warning" label={t('parts.low')} /></HStack>}
                {!isActive && <HStack><Badge label={t('assets.inactive')} /></HStack>}
              </VStack>
            </HStack>
          ),
        },
        column('category', t('parts.category'), TEXT_WIDTH, ({ category }) => category ?? '–'),
        {
          key: 'supplierName',
          header: t('parts.supplier'),
          width: proportional(1, { minWidth: TEXT_WIDTH }),
          renderCell: ({ supplierName, supplierCode }) => (
            <VStack gap={0}>
              <Text>{supplierName ?? '–'}</Text>
              {supplierCode && <Text color="secondary">{supplierCode}</Text>}
            </VStack>
          ),
        },
        column('onHand', t('stock.onHand'), AMOUNT_WIDTH, ({ onHand, unit }) => amount(onHand, unit)),
        column('reserved', t('stock.reserved'), AMOUNT_WIDTH, ({ reserved, unit }) => amount(reserved, unit)),
        column('free', t('stock.available'), AMOUNT_WIDTH, (part) => amount(freeOf(part), part.unit)),
        ...(hasCosts ? [column('unitCost', t('parts.unitCost'), AMOUNT_WIDTH, (part) => cost(part) ?? '–')] : []),
      ]}
    />
  );
}

/** The catalog: every part with what the person's sites have of it. */
export default function PartsPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const [isFinding, setIsFinding] = useState(false);
  const view = oneOf(VIEWS, address.text('view')) ?? 'list';
  const by = oneOf(GROUPINGS, address.text('by')) ?? 'Category';
  const { data: warehouses, error: warehousesError } = useAllWarehouses();
  const filter = {
    search: useDebounced(address.search),
    category: address.text('category'),
    supplier: address.text('supplier'),
    warehouseId: address.id('warehouse'),
    binId: address.id('bin'),
    assetId: address.id('asset'),
    isActive: address.state && address.state === 'active',
  };
  const parts = useParts(filter, address.page, view !== 'groups');
  const groups = usePartGroups(by, filter, address.page, view === 'groups');
  // What a group or another page has chosen has no input of its own, so it is named here and can be taken away.
  const chosen = [
    ...(filter.category ? [`${t('parts.category')}: ${filter.category}`] : []),
    ...(filter.supplier ? [`${t('parts.supplier')}: ${filter.supplier}`] : []),
    ...(filter.binId ? [t('parts.oneBin')] : []),
    ...(filter.assetId ? [t('parts.oneAsset')] : []),
  ];
  return (
    <Page
      title={t('parts.title')}
      actions={(
        <HStack gap={2} wrap="wrap">
          {isAllowed(account, 'ManageParts') && <Button label={t('parts.add')} variant="primary" href={NEW_PART_ADDRESS} />}
          <Button label={t('parts.findByCode')} onClick={() => setIsFinding(true)} />
        </HStack>
      )}
    >
      <SegmentedControl label={t('parts.view')} value={view} onChange={(value) => address.change('view', value)}>
        {VIEWS.map((value) => <SegmentedControlItem key={value} value={value} label={t(`parts.views.${value}`)} />)}
      </SegmentedControl>
      <ListFrame
        address={address}
        searchLabel={t('parts.search')}
        state={{ label: t('locations.state'), any: t('members.anyState'), names: { active: t('assets.active'), inactive: t('assets.inactive') } }}
        filters={(
          <>
            <Selector
              label={t('warehouses.warehouse')}
              value={filter.warehouseId}
              placeholder={t('warehouses.any')}
              options={(warehouses ?? []).map(({ id, code, name }) => ({ value: id, label: `${code} · ${name}` }))}
              onChange={(value) => address.changeAll({ warehouse: value, bin: null })}
              hasClear
              hasSearch
            />
            {view === 'groups' && (
              <Selector
                label={t('parts.groupBy')}
                value={by}
                options={GROUPINGS.map((value) => ({ value, label: t(`parts.groupings.${value}`) }))}
                onChange={(value) => address.change('by', value)}
              />
            )}
            {chosen.length > 0 && (
              <HStack gap={2} vAlign="center" wrap="wrap">
                {chosen.map((text) => <Text key={text}>{text}</Text>)}
                <Button
                  label={t('parts.clear')}
                  variant="ghost"
                  onClick={() => address.changeAll({ category: null, supplier: null, bin: null, asset: null })}
                />
              </HStack>
            )}
          </>
        )}
        none={t('parts.none')}
        isNoneForFilters
        error={(view === 'groups' ? groups.error : parts.error) ?? warehousesError}
        data={view === 'groups' ? groups.data : parts.data}
      >
        {view === 'list' && <PartTable parts={parts.data?.items ?? []} />}
        {view === 'cards' && (
          <Grid columns={{ minWidth: CARD_WIDTH }} gap={4}>
            {parts.data?.items.map((part) => <PartCard key={part.id} part={part} />)}
          </Grid>
        )}
        {view === 'groups' && (
          <RecordTable<{ id: string; name: string | null; value: string | null; parts: number } & Record<string, unknown>>
            aria-label={t(`parts.groupings.${by}`)}
            data={(groups.data?.items ?? []).map(({ id, name, parts: count }) => ({ id: id ?? name ?? '', name, value: id ?? name, parts: count }))}
            idKey="id"
            columns={[
              {
                key: 'name',
                header: t(`parts.groupings.${by}`),
                width: proportional(2, { minWidth: NAME_WIDTH }),
                // Parts without a category or a supplier have nothing that a filter could name.
                renderCell: ({ name, value }) => (value === null
                  ? <Text color="secondary">{t('parts.withoutGroup')}</Text>
                  : <Link href={address.linkWith({ [FILTERS[by]]: value, view: 'list', by: null })}>{name ?? value}</Link>),
              },
              { key: 'parts', header: t('parts.title'), width: proportional(1, { minWidth: AMOUNT_WIDTH }) },
            ]}
          />
        )}
      </ListFrame>
      {isFinding && <FindPartDialog onClose={() => setIsFinding(false)} />}
    </Page>
  );
}
