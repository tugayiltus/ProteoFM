import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useOrgId } from '../assets/assets';
import { useRefreshWorkOrders, type WorkOrderDetails } from './workOrders';

/** Lets a technician take work out of a queue. The answer to a refusal stays when the button has gone. */
export function ClaimButton({ workOrder, isOffered }: { workOrder: WorkOrderDetails; isOffered: boolean }) {
  const { t } = useTranslation();
  const refresh = useRefreshWorkOrders();
  const path = { orgId: useOrgId(), id: workOrder.id };
  const { mutate, isPending, error } = useMutation({
    mutationFn: () => unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/claim', {
      params: { path }, body: { version: workOrder.version },
    })),
    onSettled: refresh,
  });
  const isTaken = error instanceof ApiError && error.code === 'work_order.wrong_status';
  return (
    <>
      {isTaken ? <Banner role="alert" status="warning" container="card" title={t('workOrders.taken')} /> : <ProblemBanner error={error} />}
      {isOffered && (
        <HStack><Button variant="primary" label={t('workOrders.claim')} isLoading={isPending} onClick={() => mutate()} /></HStack>
      )}
    </>
  );
}
