import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { ExportButtons } from './ExportButtons';
import { PartName, WorkName } from './PartName';
import { ReturnDialog } from './StockDialogs';
import { binLabel, MOVEMENT_KINDS, outstandingOf, useMovements, type MovementItem } from './parts';
import { useAmounts } from './useAmounts';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const TEXT_WIDTH = 150;
const KIND_WIDTH = 215;
const AMOUNT_WIDTH = 120;

type Row = MovementItem & Record<string, unknown>;

/** The ledger: every change of the stock with its reason. No line of it ever changes. */
export function MovementList({ about, id }: { about: 'part' | 'warehouse'; id: string }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { dateTime } = useDates();
  const { amount, change } = useAmounts();
  const address = useAddressFilter();
  const kind = oneOf(MOVEMENT_KINDS, address.text('kind'));
  const place = { ...(about === 'part' ? { partId: id } : { warehouseId: id }), ...(kind && { kind }) };
  const { data, error } = useMovements(place, address.page);
  const [returned, setReturned] = useState<MovementItem | null>(null);
  useFocusAfter(returned !== null);
  const mayReturn = (item: MovementItem) => item.kind === 'Issue' && outstandingOf(item) > 0 && isAllowedIn(account, 'IssueStock', item.facilityId);
  return (
    <VStack gap={4}>
      <ListFrame
        address={address}
        filters={(
          <Selector
            label={t('stock.kind')}
            value={kind}
            placeholder={t('stock.anyKind')}
            options={MOVEMENT_KINDS.map((value) => ({ value, label: t(`stock.kinds.${value}`) }))}
            onChange={(value) => address.change('kind', value)}
            hasClear
          />
        )}
        none={t('stock.noMovements')}
        isNoneForFilters
        error={error}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('stock.movements')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'movedAt',
              header: t('stock.when'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ movedAt }) => <Text>{dateTime(movedAt)}</Text>,
            },
            {
              key: 'kind',
              header: t('stock.kind'),
              width: proportional(1, { minWidth: KIND_WIDTH }),
              renderCell: (item) => (
                <VStack gap={1}>
                  <HStack><Badge label={t(`stock.kinds.${item.kind}`)} /></HStack>
                  {mayReturn(item) && (
                    <HStack><Button label={t('stock.returnOf', { sku: item.sku })} variant="ghost" onClick={() => setReturned(item)}>{t('rowActions.takeBack')}</Button></HStack>
                  )}
                </VStack>
              ),
            },
            {
              key: 'partName',
              header: t(about === 'part' ? 'warehouses.warehouse' : 'parts.part'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: (item) => (about === 'part'
                ? <Text>{binLabel(item)}</Text>
                : <VStack gap={0}><PartName id={item.partId} sku={item.sku} name={item.partName} /><Text color="secondary">{item.binCode}</Text></VStack>),
            },
            {
              key: 'quantity',
              header: t('stock.quantity'),
              width: proportional(1, { minWidth: AMOUNT_WIDTH }),
              renderCell: ({ quantity, unit }) => <Text>{change(quantity, unit)}</Text>,
            },
            {
              key: 'onHandAfter',
              header: t('stock.after'),
              width: proportional(1, { minWidth: AMOUNT_WIDTH }),
              renderCell: ({ onHandAfter, unit }) => <Text>{amount(onHandAfter, unit)}</Text>,
            },
            {
              key: 'reason',
              header: t('approvals.reason'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ reason }) => <Text>{reason ?? '–'}</Text>,
            },
            {
              key: 'workOrderNumber',
              header: t('stock.work'),
              width: proportional(1, { minWidth: AMOUNT_WIDTH }),
              renderCell: ({ workOrderId, workOrderNumber }) => <WorkName id={workOrderId} number={workOrderNumber} />,
            },
            {
              key: 'movedBy',
              header: t('stock.who'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ movedBy }) => <Text>{movedBy ?? '–'}</Text>,
            },
          ]}
        />
      </ListFrame>
      {data && data.items.length > 0 && <ExportButtons what="movements" place={place} />}
      {returned && <ReturnDialog issue={returned} onClose={() => setReturned(null)} />}
    </VStack>
  );
}
