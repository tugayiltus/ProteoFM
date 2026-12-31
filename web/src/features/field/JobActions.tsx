import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState, type RefObject } from 'react';
import { useTranslation } from 'react-i18next';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { MissingParts } from '../parts/MissingParts';
import { StepAnswer } from '../workOrders/StepAnswer';
import { useStep, useTimeEntries, type Step } from '../workOrders/fulfilment';
import type { WorkOrderDetails, WorkOrderStatus } from '../workOrders/workOrders';
import { HoldDialog } from './HoldDialog';
import { SubmitDialog } from './SubmitDialog';

/** Why there is nothing to press. */
const EXPLANATIONS: Partial<Record<WorkOrderStatus, 'fieldWork.waits' | 'fieldWork.postponed' | 'fieldWork.ended'>> = {
  PendingReview: 'fieldWork.waits', Postponed: 'fieldWork.postponed', Closed: 'fieldWork.ended', Cancelled: 'fieldWork.ended',
};

/** Only what is possible now. The buttons are large, because they are pressed with one hand. */
export function JobActions({ workOrder, isCurrent, focusTarget }: {
  workOrder: WorkOrderDetails;
  isCurrent: boolean;
  /** What gets the focus after a step, where it is not the title of the page. */
  focusTarget?: RefObject<HTMLElement | null>;
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState<'hold' | 'submit' | null>(null);
  const step = useStep(workOrder);
  const { data: times, error: timesError } = useTimeEntries(workOrder.id);
  useFocusAfter(open !== null || step.pending !== null, focusTarget);
  const { canWork, status } = workOrder;
  const isWorking = status === 'InProgress';
  // Without the list of times nobody knows, and the server refuses a second timer.
  // Returned work is in progress without a timer. The person starts it again when the work goes on.
  const isStopped = isWorking && (times ? times.every(({ endedAt }) => endedAt !== null) : timesError !== null);
  const explanation = EXPLANATIONS[status];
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
      <StepAnswer step={step} isCurrent={isCurrent} />
      <MissingParts workOrderId={workOrder.id} error={step.error} />
      {canWork && explanation && <Text>{t(explanation)}</Text>}
      {canWork && (
        <HStack gap={3} wrap="wrap">
          {(status === 'Assigned' || status === 'Viewed') && stepButton('start', true)}
          {status === 'Assigned' && stepButton('view', false)}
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
          {/* It comes last, so that no button moves under the finger when the list of times arrives. */}
          {(status === 'OnHold' || isStopped) && stepButton('resume', true)}
        </HStack>
      )}
      {open === 'hold' && <HoldDialog workOrder={workOrder} onClose={() => setOpen(null)} />}
      {open === 'submit' && <SubmitDialog workOrder={workOrder} onClose={() => setOpen(null)} />}
    </>
  );
}
