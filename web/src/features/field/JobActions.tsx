import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { StepAnswer } from '../workOrders/StepAnswer';
import { useStep, useTimeEntries, type Step } from '../workOrders/fulfilment';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import { HoldDialog } from './HoldDialog';
import { SubmitDialog } from './SubmitDialog';

/** Only what is possible now. The buttons are large, because they are pressed with one hand. */
export function JobActions({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const [open, setOpen] = useState<'hold' | 'submit' | null>(null);
  const step = useStep(workOrder);
  const { data: times } = useTimeEntries(workOrder.id);
  const { status } = workOrder;
  const isWorking = status === 'InProgress';
  // Returned work is in progress without a timer. The person starts it again when the work goes on.
  const isStopped = isWorking && times?.every(({ endedAt }) => endedAt !== null) === true;
  const stepButton = (name: Step, isMain: boolean) => (
    <Button
      size="lg"
      variant={isMain ? 'primary' : 'secondary'}
      label={t(`fieldWork.${name}`)}
      isLoading={step.pending === name}
      isDisabled={step.pending !== null && step.pending !== name}
      onClick={() => step.send(name)}
    />
  );
  return (
    <>
      <StepAnswer step={step} />
      {status === 'PendingReview' && <Text>{t('fieldWork.waits')}</Text>}
      <HStack gap={3} wrap="wrap">
        {(status === 'Assigned' || status === 'Viewed') && stepButton('start', true)}
        {status === 'Assigned' && stepButton('view', false)}
        {(status === 'OnHold' || isStopped) && stepButton('resume', true)}
        {isWorking && (
          <>
            <Button
              size="lg"
              variant={isStopped ? 'secondary' : 'primary'}
              label={t('fieldWork.submit')}
              isDisabled={step.pending !== null}
              onClick={() => setOpen('submit')}
            />
            <Button size="lg" label={t('fieldWork.hold')} isDisabled={step.pending !== null} onClick={() => setOpen('hold')} />
          </>
        )}
      </HStack>
      {open === 'hold' && <HoldDialog workOrder={workOrder} onClose={() => setOpen(null)} />}
      {open === 'submit' && <SubmitDialog workOrder={workOrder} onClose={() => setOpen(null)} />}
    </>
  );
}
