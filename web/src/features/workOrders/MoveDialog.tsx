import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Dialog, DialogHeader } from '@astryxdesign/core/Dialog';
import { Layout, LayoutContent, LayoutFooter } from '@astryxdesign/core/Layout';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useEffect, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { JobActions } from '../field/JobActions';
import { ClaimButton } from './ClaimButton';
import { ReviewActions } from './ReviewActions';
import { useStatusName } from './useStatusName';
import { STATUS_COLORS, useWorkOrder, workOrderAddress, type WorkOrderItem } from './workOrders';

const DIALOG_WIDTH = 560;

/**
 * Moves work to another column of the board. It offers the same steps as the page of the work and sends them the same way,
 * so the board can do nothing that the server would not allow there.
 */
export function MoveDialog({ item: { id, title, number }, onClose }: { item: WorkOrderItem; onClose: () => void }) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const { data, error } = useWorkOrder(id);
  const state = useRef<HTMLSpanElement>(null);
  const status = data?.status;
  const lastStatus = useRef(status);
  // The button of a step goes with the step. The new state takes the focus, so that a keyboard stays in the dialog.
  useEffect(() => {
    if (lastStatus.current !== undefined && lastStatus.current !== status && document.activeElement === document.body) {
      state.current?.focus();
    }
    lastStatus.current = status;
  }, [status]);
  const isIdle = data && !data.canWork && !data.canReview && !data.canClaim;
  return (
    <Dialog isOpen onOpenChange={onClose} width={DIALOG_WIDTH}>
      <Layout
        header={<DialogHeader title={t('workBoard.moveTitle')} subtitle={`${number} · ${title}`} onOpenChange={onClose} />}
        content={(
          <LayoutContent>
            <VStack gap={4}>
              <ProblemBanner error={error} />
              {!data && !error && <Spinner label={t('common.loading')} />}
              {data && (
                <HStack gap={2} vAlign="center" wrap="wrap">
                  <Text ref={state} tabIndex={-1} role="status">{t('workBoard.state')}</Text>
                  <Badge variant={STATUS_COLORS[data.status]} label={statusName(data.status)} />
                </HStack>
              )}
              {data && <ClaimButton workOrder={data} isOffered={data.canClaim && !error} />}
              {data && <JobActions workOrder={data} isCurrent={!error} focusTarget={state} />}
              {data && <ReviewActions workOrder={data} isCurrent={!error} focusTarget={state} />}
              {isIdle && <Text>{t('workBoard.nothing')}</Text>}
            </VStack>
          </LayoutContent>
        )}
        footer={(
          <LayoutFooter hasDivider>
            <HStack gap={3} hAlign="end" vAlign="center" wrap="wrap">
              <Link href={workOrderAddress(id)}>{t('workBoard.open')}</Link>
              <Button label={t('common.close')} onClick={onClose} />
            </HStack>
          </LayoutFooter>
        )}
      />
    </Dialog>
  );
}
