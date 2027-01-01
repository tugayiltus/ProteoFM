import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn, type Permission } from '../../api/session';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetAddress } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { useMoney } from '../purchasing/useMoney';
import { workOrderAddress } from '../workOrders/workOrders';
import { ReverseCostDialog } from './ReverseCostDialog';
import { isReversible, type CostItem } from './costs';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 220;
const TEXT_WIDTH = 180;
const AMOUNT_WIDTH = 140;

/** How the amount came about: time by its rate, or a quantity by its price. */
function Origin({ cost: { minutes, quantity, unitPrice, currency } }: { cost: CostItem }) {
  const { t, i18n } = useTranslation();
  const { unitPrice: price } = useMoney();
  const number = new Intl.NumberFormat(i18n.language);
  if (minutes !== null) {
    const time = number.format(minutes);
    return <Text>{unitPrice === null ? t('costs.minutes', { minutes: time }) : t('costs.time', { minutes: time, price: price(unitPrice, currency) })}</Text>;
  }

  if (quantity !== null && unitPrice !== null) {
    return <Text>{t('costs.quantity', { quantity: number.format(quantity), price: price(unitPrice, currency) })}</Text>;
  }

  return null;
}

/** What the cost was for. A place that the person may not open stays a plain name. */
function Purpose({ cost, hasPlace }: { cost: CostItem; hasPlace: boolean }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data: tree } = useLocationTree();
  const { facilityId, workOrderId, workOrderNumber, assetId, assetName, departmentName, partName, vendorName, description } = cost;
  const place = (name: string | null, address: string | null, permission: Permission) => name && (
    address && isAllowedIn(account, permission, facilityId) ? <Link href={address}>{name}</Link> : <Text>{name}</Text>
  );
  return (
    <VStack gap={1}>
      {description && <Text>{description}</Text>}
      {partName && <Text>{partName}</Text>}
      {vendorName && <Text>{t('costs.vendor', { name: vendorName })}</Text>}
      {hasPlace && place(workOrderNumber, workOrderId && workOrderAddress(workOrderId), 'ViewWorkOrders')}
      {hasPlace && place(assetName, assetId && assetAddress(assetId), 'ViewAssets')}
      <Text color="secondary">{[tree?.find(({ id }) => id === facilityId)?.name, departmentName].filter(Boolean).join(' · ')}</Text>
    </VStack>
  );
}

/** Lines of cost. A line that a person entered can be taken back, and the others follow their time or their stock. */
export function CostTable({ label, costs, hasPlace = true }: {
  label: string; costs: readonly CostItem[];
  /** Whether each line says its work order and its asset. A page about one of them does not repeat it. */
  hasPlace?: boolean;
}) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { day } = useDates();
  const { money } = useMoney();
  const [taken, setTaken] = useState<CostItem | null>(null);
  const canReverse = (cost: CostItem) => isReversible(cost) && isAllowedIn(account, 'ManageCosts', cost.facilityId);
  return (
    <>
      <RecordTable<CostItem & Record<string, unknown>>
        aria-label={label}
        data={[...costs]}
        idKey="id"
        columns={[
          {
            key: 'kind',
            header: t('costs.line'),
            width: proportional(1, { minWidth: TEXT_WIDTH }),
            renderCell: ({ kind, costOn, reversesId, isReversed }) => (
              <VStack gap={1}>
                <Text>{t(`costs.kinds.${kind}`)}</Text>
                <Text color="secondary">{day(costOn)}</Text>
                {isReversed && <HStack><Badge variant="neutral" label={t('costs.reversed')} /></HStack>}
                {reversesId !== null && <Text color="secondary">{t('costs.reversal')}</Text>}
              </VStack>
            ),
          },
          {
            key: 'purpose',
            header: t('costs.purpose'),
            width: proportional(2, { minWidth: NAME_WIDTH }),
            renderCell: (cost) => <Purpose cost={cost} hasPlace={hasPlace} />,
          },
          { key: 'origin', header: t('costs.origin'), width: proportional(1, { minWidth: TEXT_WIDTH }), renderCell: (cost) => <Origin cost={cost} /> },
          {
            key: 'amount',
            header: t('costs.amount'),
            width: proportional(1, { minWidth: AMOUNT_WIDTH }),
            renderCell: ({ amount, currency }) => <Text>{money(amount, currency)}</Text>,
          },
          ...(costs.some(canReverse) ? [{
            key: 'actions',
            header: t('members.actions'),
            width: proportional(1, { minWidth: AMOUNT_WIDTH }),
            renderCell: (cost: CostItem) => canReverse(cost) && (
              <Button label={t('costs.reverseOne', { amount: money(cost.amount, cost.currency) })} size="sm" onClick={() => setTaken(cost)}>{t('rowActions.reverse')}</Button>
            ),
          }] : []),
        ]}
      />
      {taken && <ReverseCostDialog cost={taken} onClose={() => setTaken(null)} />}
    </>
  );
}
