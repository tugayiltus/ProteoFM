import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { Done } from '../../shell/Done';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { ReassignDialog } from '../fieldService/ReassignDialog';
import { useContinue } from '../fieldService/useContinue';
import { AssignDialog } from '../workOrders/AssignDialog';
import { CancelDialog } from '../workOrders/CancelDialog';
import { PostponeDialog } from '../workOrders/PostponeDialog';
import { useStep } from '../workOrders/fulfilment';
import { useRefreshWorkOrders, useWorkOrder } from '../workOrders/workOrders';

type OperationActions = components['schemas']['OperationActions'];

/** The names of the steps, as the page of a work writes them. Work of a call is given away with a reason, so it has a dialog of its own. */
const STEP_NAMES = {
  assign: 'workOrders.assign', reassign: 'fieldService.reassign', goOn: 'fieldWork.resume', postpone: 'workOrders.postpone', cancel: 'workOrders.cancel',
} as const;
type RowStep = keyof typeof STEP_NAMES;

/** One work of a row, with the steps that the server allows and the version that the row showed. */
interface StepWork { id: string; number: string; actions: OperationActions }
export type ChooseStep = (work: StepWork, step: RowStep) => void;

function stepsOf({ isCall, canAssign, canResume, canContinue, canPostpone, canCancel }: OperationActions): RowStep[] {
  const allowed: Record<RowStep, boolean> = {
    assign: canAssign && !isCall, reassign: canAssign && isCall, goOn: canResume || canContinue, postpone: canPostpone, cancel: canCancel,
  };
  return (Object.keys(allowed) as RowStep[]).filter((step) => allowed[step]);
}

/** The steps of one row. What the server does not allow is not offered. */
export function StepMenu({ work, onStep }: { work: StepWork; onStep: ChooseStep }) {
  const { t } = useTranslation();
  const steps = stepsOf(work.actions);
  return steps.length > 0 && (
    <MoreMenu
      label={t('people.actionsFor', { name: work.number })}
      items={steps.map((step) => ({ label: t(STEP_NAMES[step]), onClick: () => onStep(work, step) }))}
    />
  );
}

interface StepProps { work: StepWork; onDone: () => void; onClose: () => void }

/** Lets paused work go on. Whoever does the work resumes it, and a planner lets the work of a call continue. */
function GoOnDialog({ work: { id, number, actions: { version, canResume } }, onDone, onClose }: StepProps) {
  const { t } = useTranslation();
  const refresh = useRefreshWorkOrders();
  const saved = () => {
    onDone();
    onClose();
  };
  const own = useStep({ id, version });
  const call = useContinue({ id, version }, saved);
  const error = canResume ? own.error : call.error;
  return (
    <EditDialog
      title={t('fieldWork.resume')}
      subtitle={number}
      error={error}
      isUnsaved={false}
      isSaving={own.pending !== null || call.isPending}
      saveLabel={t('fieldWork.resume')}
      onSave={() => {
        if (canResume) {
          own.send('resume', saved);
        } else {
          call.mutate();
        }
      }}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={error} />
      <Text>{t('operationViews.goOnHelp')}</Text>
    </EditDialog>
  );
}

/** The dialog that the page of the work has for this step. It is sent with the version of the row, so nobody overwrites what they did not see. */
function DetailStep({ step, work: { id, number, actions: { version } }, onDone, onClose }: StepProps & { step: Exclude<RowStep, 'goOn'> }) {
  const { t } = useTranslation();
  const refresh = useRefreshWorkOrders();
  const { data, error } = useWorkOrder(id);
  // What was kept from an earlier look can be older than the row. The entries of a dialog must not start from it.
  if (!data || data.version < version) {
    return (
      <EditDialog title={t(STEP_NAMES[step])} subtitle={number} error={error} isUnsaved={false} isSaving={false} onReload={() => void refresh()} onClose={onClose}>
        {!error && <Spinner label={t('common.loading')} />}
      </EditDialog>
    );
  }

  const shown = { workOrder: { ...data, version }, onDone, onClose };
  switch (step) {
    case 'assign': return <AssignDialog {...shown} />;
    case 'reassign': return <ReassignDialog {...shown} />;
    case 'postpone': return <PostponeDialog {...shown} />;
    case 'cancel': return <CancelDialog {...shown} />;
  }
}

/**
 * Holds the open step outside of the table, because a work can leave the list while its step is being answered. The filter and the
 * page stay in the address, and the rows are read again after each step.
 */
export function WorkSteps({ children }: { children: (choose: ChooseStep) => ReactNode }) {
  const { t } = useTranslation();
  const [chosen, setChosen] = useState<{ work: StepWork; step: RowStep } | null>(null);
  const [saved, setSaved] = useState<string | null>(null);
  useFocusAfter(chosen !== null);
  const choose: ChooseStep = (work, step) => {
    setSaved(null);
    setChosen({ work, step });
  };
  const shown = chosen && { work: chosen.work, onDone: () => setSaved(chosen.work.number), onClose: () => setChosen(null) };
  return (
    <VStack gap={3}>
      {saved && <Done text={t('operationViews.stepSaved', { number: saved })} />}
      {children(choose)}
      {shown && (chosen.step === 'goOn' ? <GoOnDialog {...shown} /> : <DetailStep step={chosen.step} {...shown} />)}
    </VStack>
  );
}
