import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { useTranslation } from 'react-i18next';
import { useWorkOrderPermits } from '../permits/permits';
import { useSupportRequests } from './support';
import { stageOf, type WorkOrderDetails } from './workOrders';

/** What keeps the work from going on, above everything else. The parts themselves show their errors, so this stays silent about them. */
export function WorkBlockers({ workOrder: { id, status }, onShowPermits, onShowSupport }: {
  workOrder: WorkOrderDetails;
  onShowPermits: () => void;
  onShowSupport: () => void;
}) {
  const { t } = useTranslation();
  const { data: permits } = useWorkOrderPermits(id);
  const { data: requests } = useSupportRequests(id);
  const stage = stageOf(status);
  if (!stage || stage === 'Completed') {
    return null;
  }

  return (
    <>
      {permits?.needs.some(({ gap }) => gap !== null) && (
        <Banner
          status="warning"
          title={t('workOrders.permitMissing')}
          endContent={<Button label={t('permits.title')} onClick={onShowPermits} />}
        />
      )}
      {requests?.some(({ state }) => state === 'Waiting') && (
        <Banner
          status="info"
          title={t('workOrders.supportWaits')}
          endContent={<Button label={t('support.title')} onClick={onShowSupport} />}
        />
      )}
    </>
  );
}
