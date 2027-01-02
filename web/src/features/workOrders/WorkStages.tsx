import { Step, Stepper } from '@astryxdesign/core/Stepper';
import { useTranslation } from 'react-i18next';
import { stageOf, STAGES, type WorkOrderStatus } from './workOrders';

/** How far the work is, as a line of steps. Work that waits for approval, or that was refused or cancelled, stands in no step. */
export function WorkStages({ status }: { status: WorkOrderStatus }) {
  const { t } = useTranslation();
  const stage = stageOf(status);
  return stage && (
    // Finished work has every step behind it.
    <Stepper
      label={t('workStage.title')}
      activeStep={stage === 'Completed' ? STAGES.length : STAGES.indexOf(stage)}
      orientation="vertical"
      density="compact"
    >
      {STAGES.map((name, index) => <Step key={name} step={index} label={t(`workStage.${name}`)} />)}
    </Stepper>
  );
}
