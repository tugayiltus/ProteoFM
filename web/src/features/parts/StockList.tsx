import { Link } from '@astryxdesign/core/Link';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { ExportButtons } from './ExportButtons';
import { PartName } from './PartName';
import { EntryDialog, TransferDialog } from './StockDialogs';
import { binLabel, freeOf, useStock, warehouseAddress, type StockItem } from './parts';
import { useAmounts } from './useAmounts';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const AMOUNT_WIDTH = 120;
const ACTIONS_WIDTH = 90;

type Line = StockItem & { id: string } & Record<string, unknown>;
const lineId = ({ partId, binId }: StockItem) => `${partId} ${binId}`;

/** What lies in the bins of one store, or where one part lies. */
export function StockList({ about, id }: { about: 'part' | 'warehouse'; id: string }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { amount, cost } = useAmounts();
  const address = useAddressFilter();
  const place = about === 'part' ? { partId: id } : { warehouseId: id };
  const { data, error } = useStock(place, address.page);
  const [open, setOpen] = useState<{ what: 'count' | 'transfer'; line: StockItem } | null>(null);
  const close = () => setOpen(null);
  useFocusAfter(open !== null);
  const lines: Line[] = (data?.items ?? []).map((item) => ({ ...item, id: lineId(item) }));
  // The quantities behind an open dialog can change. It shows what the server said last.
  const line = open && (lines.find((item) => item.id === lineId(open.line)) ?? open.line);
  const actionsFor = (item: StockItem) => [
    ...(isAllowedIn(account, 'TransferStock', item.facilityId) ? [{ label: t('stock.transfer'), onClick: () => setOpen({ what: 'transfer', line: item }) }] : []),
    ...(isAllowedIn(account, 'CountStock', item.facilityId) ? [{ label: t('stock.count'), onClick: () => setOpen({ what: 'count', line: item }) }] : []),
  ];
  const hasActions = lines.some((item) => actionsFor(item).length > 0);
  const hasCosts = lines.some((item) => cost(item) !== null);
  return (
    <VStack gap={4}>
      <ListFrame address={address} none={t('stock.none')} error={error} data={data}>
        <RecordTable<Line>
          aria-label={t('stock.title')}
          data={lines}
          idKey="id"
          columns={[
            about === 'part' ? {
              key: 'warehouseName',
              header: t('warehouses.warehouse'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ warehouseId, warehouseName }) => <Link href={warehouseAddress(warehouseId)}>{warehouseName}</Link>,
            } : {
              key: 'partName',
              header: t('parts.part'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ partId, sku, partName }) => <PartName id={partId} sku={sku} name={partName} />,
            },
            { key: 'binCode', header: t('warehouses.bin'), width: proportional(1, { minWidth: AMOUNT_WIDTH }) },
            {
              key: 'onHand',
              header: t('stock.onHand'),
              width: proportional(1, { minWidth: AMOUNT_WIDTH }),
              renderCell: ({ onHand, unit }) => <Text>{amount(onHand, unit)}</Text>,
            },
            {
              key: 'reserved',
              header: t('stock.reserved'),
              width: proportional(1, { minWidth: AMOUNT_WIDTH }),
              renderCell: ({ reserved, unit }) => <Text>{amount(reserved, unit)}</Text>,
            },
            {
              key: 'free',
              header: t('stock.available'),
              width: proportional(1, { minWidth: AMOUNT_WIDTH }),
              renderCell: (item) => <Text>{amount(freeOf(item), item.unit)}</Text>,
            },
            ...(hasCosts ? [{
              key: 'unitCost',
              header: t('parts.unitCost'),
              width: proportional(1, { minWidth: AMOUNT_WIDTH }),
              renderCell: (item: Line) => <Text>{cost(item) ?? '–'}</Text>,
            }] : []),
            ...(hasActions ? [{
              key: 'actions',
              header: t('members.actions'),
              width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item: Line) => {
                const items = actionsFor(item);
                return items.length > 0 && (
                  <MoreMenu label={t('people.actionsFor', { name: about === 'part' ? binLabel(item) : `${item.sku}, ${item.binCode}` })} items={items} />
                );
              },
            }] : []),
          ]}
        />
      </ListFrame>
      {lines.length > 0 && <ExportButtons what="stock" place={place} />}
      {open?.what === 'count' && line && <EntryDialog what="count" line={line} onClose={close} />}
      {open?.what === 'transfer' && line && <TransferDialog line={line} onClose={close} />}
    </VStack>
  );
}
