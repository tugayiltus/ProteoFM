import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { useState, type RefObject } from 'react';
import { useTranslation } from 'react-i18next';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { ReviewDialog } from './ReviewDialog';
import { StepAnswer } from './StepAnswer';
import { useStep } from './fulfilment';
import type { WorkOrderDetails } from './workOrders';

/** What the reviewer can do with finished work. The server never offers it to the person who did the work. */
export function ReviewActions({ workOrder, isCurrent, focusTarget }: {
  workOrder: WorkOrderDetails;
  isCurrent: boolean;
  /** What gets the focus after a step, where it is not the title of the page. */
  focusTarget?: RefObject<HTMLElement | null>;
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState<'return' | 'reopen' | null>(null);
  const step = useStep(workOrder);
  useFocusAfter(open !== null || step.pending !== null, focusTarget);
  const { canReview, status } = workOrder;
  return (
    <>
      <StepAnswer step={step} isCurrent={isCurrent} />
      {canReview && status === 'PendingReview' && (
        <HStack gap={2} wrap="wrap">
          <Button variant="primary" label={t('fieldWork.close')} isLoading={step.pending === 'close'} onClick={() => step.send('close')} />
          <Button label={t('fieldWork.return')} isDisabled={step.pending !== null} onClick={() => setOpen('return')} />
        </HStack>
      )}
      {canReview && status === 'Closed' && <HStack><Button label={t('fieldWork.reopen')} onClick={() => setOpen('reopen')} /></HStack>}
      {open && <ReviewDialog workOrder={workOrder} step={open} onClose={() => setOpen(null)} />}
    </>
  );
}
