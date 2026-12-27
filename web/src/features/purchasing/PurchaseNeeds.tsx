import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { PartName } from '../parts/PartName';
import { useAmounts } from '../parts/useAmounts';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import { WorkRequestDialog } from './RequestDialog';
import { requestsOfWorkAddress, usePurchaseNeeds, type PurchaseNeed } from './purchasing';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 180;
const AMOUNT_WIDTH = 110;
const STATE_WIDTH = 200;

type Row = PurchaseNeed & Record<string, unknown>;

function Shortage({ need, canAsk, onAsk }: { need: PurchaseNeed; canAsk: boolean; onAsk: () => void }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const { missing, requested, unit, sku, proposedVendor } = need;
  if (missing === 0) {
    return <Text>{requested > 0 ? t('purchases.alreadyBought', { amount: amount(requested, unit) }) : t('purchases.nothingMissing')}</Text>;
  }

  return (
    <VStack gap={2}>
      <Text weight="semibold">{amount(missing, unit)}</Text>
      {proposedVendor && <Text color="secondary">{t('purchases.proposedVendor', { name: proposedVendor.name })}</Text>}
      {canAsk && <HStack><Button label={t('purchases.askFor', { sku })} onClick={onAsk} /></HStack>}
    </VStack>
  );
}

function Needs({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const { data, error } = usePurchaseNeeds(workOrder.id);
  const [asked, setAsked] = useState<PurchaseNeed | null>(null);
  useFocusAfter(asked !== null);
  const canAsk = !['Closed', 'Cancelled'].includes(workOrder.status);
  if (!error && !data?.length) {
    return null;
  }

  const column = (key: 'needed' | 'covered' | 'requested') => ({
    key,
    header: t(`purchases.${key}`),
    width: proportional(1, { minWidth: AMOUNT_WIDTH }),
    renderCell: (need: Row) => <Text>{amount(need[key], need.unit)}</Text>,
  });
  return (
    <SettingsGroup title={t('purchases.needs')} help={t('purchases.needsHelp')}>
      <ProblemBanner error={error} />
      {data && (
        <Table<Row>
          aria-label={t('purchases.needs')}
          data={data}
          idKey="partId"
          columns={[
            {
              key: 'partName',
              header: t('parts.part'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ partId, sku, partName }) => <PartName id={partId} sku={sku} name={partName} />,
            },
            column('needed'),
            column('covered'),
            column('requested'),
            {
              key: 'missing',
              header: t('purchases.missing'),
              width: proportional(2, { minWidth: STATE_WIDTH }),
              renderCell: (need) => <Shortage need={need} canAsk={canAsk} onAsk={() => setAsked(need)} />,
            },
          ]}
        />
      )}
      <HStack><Link href={requestsOfWorkAddress(workOrder.id)}>{t('purchases.ofWork')}</Link></HStack>
      {asked && <WorkRequestDialog workOrder={workOrder} need={asked} onClose={() => setAsked(null)} />}
    </SettingsGroup>
  );
}

/** What the work still lacks and what is already being bought for it. It is there only for whoever may ask for parts. */
export function PurchaseNeeds({ workOrder }: { workOrder: WorkOrderDetails }) {
  return isAllowedIn(useSignedIn(), 'RequestPurchases', workOrder.facilityId) ? <Needs workOrder={workOrder} /> : null;
}
