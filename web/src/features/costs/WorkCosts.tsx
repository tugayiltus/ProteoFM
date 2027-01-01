import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useWorkVendorJobs } from '../vendors/vendors';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import { CostTable } from './CostTable';
import { CostTotals } from './CostTotals';
import { SendToLedger } from './SendToLedger';
import { ServiceDialog } from './ServiceDialog';
import { COSTS_ADDRESS, useCosts } from './costs';
import { ledgerOfWork } from './ledger';

/**
 * Only a job of a vendor has hours from outside, so without one there is nothing to add here. The part of the vendors on the
 * same page says when the jobs cannot be read.
 */
function AddService({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const { data } = useWorkVendorJobs(workOrder.id);
  const [isAdding, setIsAdding] = useState(false);
  useFocusAfter(isAdding);
  return data && data.length > 0 ? (
    <>
      <HStack><Button label={t('costs.addService')} onClick={() => setIsAdding(true)} /></HStack>
      {isAdding && <ServiceDialog workOrder={workOrder} jobs={data} onClose={() => setIsAdding(false)} />}
    </>
  ) : null;
}

function Costs({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { id, facilityId } = workOrder;
  const { data, error } = useCosts({ workOrderId: id }, 1);
  return (
    <SettingsGroup title={t('costs.title')} help={t('costs.ofWorkHelp')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <Text color="secondary">{t('costs.noneOfWork')}</Text>}
      {data && data.items.length > 0 && <CostTable label={t('costs.title')} costs={data.items} hasPlace={false} />}
      <CostTotals filter={{ workOrderId: id }} />
      {isAllowedIn(account, 'ManageCosts', facilityId) && isAllowedSomewhere(account, 'ViewVendors') && <AddService workOrder={workOrder} />}
      {isAllowedIn(account, 'ManageCosts', facilityId) && !workOrder.isSample && data && data.items.length > 0 && <SendToLedger workOrder={workOrder} />}
      <HStack gap={4} wrap="wrap">
        <Link href={`${COSTS_ADDRESS}?work=${id}`}>{t('costs.allOfWork')}</Link>
        <Link href={ledgerOfWork(id)}>{t('ledger.ofWork')}</Link>
      </HStack>
    </SettingsGroup>
  );
}

/** What the work has cost: its time, its parts and its extra costs, each as a line of its own. */
export function WorkCosts({ workOrder }: { workOrder: WorkOrderDetails }) {
  return isAllowedIn(useSignedIn(), 'ViewStockCosts', workOrder.facilityId) ? <Costs workOrder={workOrder} /> : null;
}
