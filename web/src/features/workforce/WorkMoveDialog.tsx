import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { HoldDialog } from '../field/HoldDialog';
import { SubmitDialog } from '../field/SubmitDialog';
import { CancelDialog } from '../workOrders/CancelDialog';
import { ReviewDialog } from '../workOrders/ReviewDialog';
import { useStep, type Step } from '../workOrders/fulfilment';
import { useStatusName } from '../workOrders/useStatusName';
import {
  STATUS_COLORS, useRefreshWorkOrders, useWorkOrder, workOrderAddress, type WorkColumn, type WorkOrderDetails, type WorkOrderItem,
} from '../workOrders/workOrders';
import { movesOf, type Move } from './moves';

type Question = Exclude<Move['step'], Step>;
const isDirect = (step: Move['step']): step is Step => ['view', 'start', 'resume', 'close'].includes(step);

/** What a step asks for before it is sent. */
function StepDialog({ step, workOrder, onClose }: { step: Question; workOrder: WorkOrderDetails; onClose: () => void }) {
  switch (step) {
    case 'hold': return <HoldDialog workOrder={workOrder} onClose={onClose} />;
    case 'submit': return <SubmitDialog workOrder={workOrder} onClose={onClose} />;
    case 'cancel': return <CancelDialog workOrder={workOrder} onClose={onClose} />;
    default: return <ReviewDialog workOrder={workOrder} step={step} onClose={onClose} />;
  }
}

/**
 * Takes work to another column. A card that was dragged and the button of a card open the same dialog. Each step is sent with
 * the version of the card, so the server refuses it when somebody has changed the work since the card was drawn.
 */
export function WorkMoveDialog({ item, target, onClose }: {
  item: WorkOrderItem;
  /** The column on which the card was dropped. */
  target: WorkColumn | null;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const { data, error } = useWorkOrder(item.id);
  const refresh = useRefreshWorkOrders();
  const step = useStep(item);
  const [asked, ask] = useState<Question | null>(null);
  const shown = data && { ...data, status: item.status, version: item.version };
  const moves = shown ? movesOf(shown) : [];
  const wanted = moves.find(({ to }) => to === target);
  const question = asked ?? (wanted && !isDirect(wanted.step) ? wanted.step : null);
  if (shown && question) {
    return <StepDialog step={question} workOrder={shown} onClose={onClose} />;
  }

  // A card that was dropped has chosen its column already. Where that is not possible, the others are offered.
  const offered = wanted ? [wanted] : moves;
  return (
    <EditDialog
      title={t('workBoard.moveTitle')}
      subtitle={`${item.number} · ${item.title}`}
      error={step.error}
      isUnsaved={false}
      isSaving={step.pending !== null}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={step.error} />
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <HStack gap={2} vAlign="center">
          <Text>{t('workBoard.state')}</Text>
          <Badge variant={STATUS_COLORS[item.status]} label={statusName(item.status)} />
        </HStack>
      )}
      {data && target && !wanted && moves.length > 0 && <Text>{t('workforce.notThere', { column: t(`workColumn.${target}`) })}</Text>}
      {data && moves.length === 0 && <Text>{t('workBoard.nothing')}</Text>}
      {offered.length > 0 && (
        <VStack gap={2}>
          {offered.map(({ to, step: name }) => (
            <Button
              key={to}
              variant={wanted ? 'primary' : 'secondary'}
              label={t('workforce.moveStep', { column: t(`workColumn.${to}`), step: name === 'cancel' ? t('workOrders.cancel') : t(`fieldWork.${name}`) })}
              isLoading={step.pending === name}
              isDisabled={step.pending !== null && step.pending !== name}
              onClick={() => {
                if (isDirect(name)) {
                  step.send(name, onClose);
                } else {
                  ask(name);
                }
              }}
            />
          ))}
        </VStack>
      )}
      <Link href={workOrderAddress(item.id)}>{t('workBoard.open')}</Link>
    </EditDialog>
  );
}
