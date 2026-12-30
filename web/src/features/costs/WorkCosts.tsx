import { Link } from '@astryxdesign/core/Link';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useSignedIn } from '../../shell/useSignedIn';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import { CostTable } from './CostTable';
import { CostTotals } from './CostTotals';
import { COSTS_ADDRESS, useCosts } from './costs';

function Costs({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data, error } = useCosts({ workOrderId: id }, 1);
  return (
    <SettingsGroup title={t('costs.title')} help={t('costs.ofWorkHelp')}>
      <ProblemBanner error={error} />
      {data?.total === 0 && <Text color="secondary">{t('costs.noneOfWork')}</Text>}
      {data && data.items.length > 0 && <CostTable label={t('costs.title')} costs={data.items} hasPlace={false} />}
      <CostTotals filter={{ workOrderId: id }} />
      <HStack><Link href={`${COSTS_ADDRESS}?work=${id}`}>{t('costs.allOfWork')}</Link></HStack>
    </SettingsGroup>
  );
}

/** What the work has cost: its time, its parts and its extra costs, each as a line of its own. */
export function WorkCosts({ workOrder: { id, facilityId } }: { workOrder: WorkOrderDetails }) {
  return isAllowedIn(useSignedIn(), 'ViewStockCosts', facilityId) ? <Costs id={id} /> : null;
}
