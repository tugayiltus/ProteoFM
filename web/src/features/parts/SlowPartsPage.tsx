import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isPassing } from '../../api/queries';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { namedOption } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { oneOf } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { PartName } from './PartName';
import { useAllWarehouses, useSlowParts, WAREHOUSES_ADDRESS, type StockItem } from './parts';
import { useAmounts } from './useAmounts';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 220;
const TEXT_WIDTH = 140;

const DAYS = ['30', '90', '180', '365', '730'] as const;
const USUAL_DAYS = '180';

type Row = NonNullable<ReturnType<typeof useSlowParts>['data']>['items'][number] & { id: string } & Record<string, unknown>;
const rowId = ({ partId, warehouseId }: Pick<StockItem, 'partId' | 'warehouseId'>) => `${partId} ${warehouseId}`;

/** Parts that lie in a store and that nobody has taken for a long time. */
export default function SlowPartsPage() {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { amount, cost } = useAmounts();
  const address = useAddressFilter();
  const days = oneOf(DAYS, address.text('days')) ?? USUAL_DAYS;
  const facilityId = address.id('site');
  const warehouseId = address.id('warehouse');
  const { data: tree, error: treeError } = useLocationTree();
  const { data: warehouses, error: warehousesError } = useAllWarehouses();
  const { data, error } = useSlowParts(Number(days), { facilityId, warehouseId }, address.page);
  const rows: Row[] = (data?.items ?? []).map((item) => ({ ...item, id: rowId(item) }));
  return (
    <Page title={t('slow.title')} actions={<Link href={WAREHOUSES_ADDRESS}>{t('warehouses.all')}</Link>}>
      <Text color="secondary">{t('slow.help')}</Text>
      <ListFrame
        address={address}
        filters={(
          <>
            <Selector
              label={t('slow.days')}
              value={days}
              options={DAYS.map((value) => ({ value, label: t('slow.moreDays', { count: Number(value) }) }))}
              onChange={(value) => address.change('days', value)}
            />
            <Selector
              label={t('members.site')}
              value={facilityId}
              placeholder={t('members.anySite')}
              options={(tree ?? []).filter(({ kind }) => kind === 'Facility').map((item) => namedOption(t, item))}
              onChange={(value) => address.changeAll({ site: value, warehouse: null })}
              hasClear
              hasSearch
            />
            <Selector
              label={t('warehouses.warehouse')}
              value={warehouseId}
              placeholder={t('warehouses.any')}
              options={(warehouses ?? []).filter((item) => !facilityId || item.facilityId === facilityId)
                .map(({ id, code, name }) => ({ value: id, label: `${code} · ${name}` }))}
              onChange={(value) => address.change('warehouse', value)}
              hasClear
              hasSearch
            />
          </>
        )}
        none={t('slow.none')}
        error={error ?? warehousesError ?? (isPassing(treeError) ? treeError : null)}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('slow.title')}
          data={rows}
          idKey="id"
          columns={[
            {
              key: 'partName',
              header: t('parts.part'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ partId, sku, partName }) => <PartName id={partId} sku={sku} name={partName} />,
            },
            { key: 'warehouseName', header: t('warehouses.warehouse'), width: proportional(1, { minWidth: TEXT_WIDTH }) },
            {
              key: 'onHand',
              header: t('stock.onHand'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ onHand, unit }) => <Text>{amount(onHand, unit)}</Text>,
            },
            {
              key: 'lastIssuedAt',
              header: t('slow.lastIssued'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ lastIssuedAt }) => <Text>{lastIssuedAt ? dateTime(lastIssuedAt) : t('common.never')}</Text>,
            },
            ...(rows.some((row) => cost(row) !== null) ? [{
              key: 'unitCost',
              header: t('parts.unitCost'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: (row: Row) => <Text>{cost(row) ?? '–'}</Text>,
            }] : []),
          ]}
        />
      </ListFrame>
    </Page>
  );
}
