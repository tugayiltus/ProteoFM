import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { RecordTable } from '../../shell/RecordTable';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { PartName, WorkName } from './PartName';
import { IssueDialog } from './StockDialogs';
import { binLabel, useStockChanges, type ReservationItem } from './parts';
import { useAmounts } from './useAmounts';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const AMOUNT_WIDTH = 130;

type Row = ReservationItem & Record<string, unknown>;

/** What is held for work, with handing it out. Work that the server does not name stays without a name. */
export function ReservationTable({ items, hasWork = false, canRelease }: {
  items: ReservationItem[]; hasWork?: boolean; canRelease: boolean;
}) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { amount } = useAmounts();
  const { release } = useStockChanges();
  const [issued, setIssued] = useState<ReservationItem | null>(null);
  useFocusAfter(issued !== null);
  const mayIssue = ({ facilityId }: ReservationItem) => isAllowedIn(account, 'IssueStock', facilityId);
  const hasActions = canRelease || items.some(mayIssue);
  return (
    <>
      <RecordTable<Row>
        aria-label={t('stock.reservations')}
        data={items}
        idKey="id"
        columns={[
          {
            key: 'partName',
            header: t('parts.part'),
            width: proportional(2, { minWidth: NAME_WIDTH }),
            renderCell: ({ partId, sku, partName }) => <PartName id={partId} sku={sku} name={partName} />,
          },
          {
            key: 'binCode',
            header: t('warehouses.bin'),
            width: proportional(1, { minWidth: AMOUNT_WIDTH }),
            renderCell: (item) => <Text>{hasWork ? item.binCode : binLabel(item)}</Text>,
          },
          {
            key: 'remaining',
            header: t('stock.reserved'),
            width: proportional(1, { minWidth: AMOUNT_WIDTH }),
            renderCell: ({ remaining, unit }) => <Text>{amount(remaining, unit)}</Text>,
          },
          ...(hasWork ? [{
            key: 'workOrderNumber',
            header: t('stock.work'),
            width: proportional(1, { minWidth: AMOUNT_WIDTH }),
            renderCell: ({ workOrderId, workOrderNumber }: Row) => <WorkName id={workOrderId} number={workOrderNumber} />,
          }] : []),
          ...(hasActions ? [{
            key: 'actions',
            header: t('members.actions'),
            width: proportional(2, { minWidth: NAME_WIDTH }),
            renderCell: (item: Row) => (
              <HStack gap={2} wrap="wrap">
                {mayIssue(item) && <Button label={t('stock.issueOf', { sku: item.sku })} onClick={() => setIssued(item)} />}
                {canRelease && (
                  <ConfirmButton
                    label={t('stock.releaseOf', { sku: item.sku })}
                    question={t('stock.releaseHelp', { part: item.partName, amount: amount(item.remaining, item.unit) })}
                    onConfirm={() => release(item.id)}
                    isRepeatable
                  />
                )}
              </HStack>
            ),
          }] : []),
        ]}
      />
      {issued && <IssueDialog reservation={items.find(({ id }) => id === issued.id) ?? issued} onClose={() => setIssued(null)} />}
    </>
  );
}
